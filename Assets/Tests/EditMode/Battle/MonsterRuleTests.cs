using System;
using System.Collections.Generic;
using System.Linq;
using DungeonGO2.Battle;
using DungeonGO2.Battle.Monsters;
using NUnit.Framework;
using static DungeonGO2.Tests.EditMode.Battle.BattleTestKit;

namespace DungeonGO2.Tests.EditMode.Battle
{
    /// <summary>기획서 12 의 규칙 1(등급), 2(구성 뽑기), 3(배율), 5(면역), 7(엘리트 특성)과, 실제 데이터로 낸 규칙 4(패턴).</summary>
    public sealed class MonsterRuleTests
    {
        private const string Table = "enc_chapter_1";

        private static MonsterBook Book => MonsterRelicData.Book;

        private static readonly EnergySetup Charging = new EnergySetup(3, 0, 0, 1);

        private static MonsterDef Monster(UnitType grade, EnergySetup energy, PatternDef pattern, params SkillDef[] skills)
        {
            return new MonsterDef("mon", "몬스터", grade, Stats(300, 40, 8, energy), energy?.Initial, skills, pattern, new StatusCategory[0], "sprite");
        }

        private static PatternDef PatternOf(params string[] actions) => new PatternDef("pattern", new[] { new PatternPhase(100, actions) });

        private static void Rejects(Func<MonsterDef> make, string message)
        {
            var error = Assert.Throws<ArgumentException>(() => make());
            StringAssert.Contains(message, error.Message);
        }

        private static SkillDef Poke => Passive("poke", SkillTrigger.OnAfterAction, TargetType.ActionTarget, new DamageEffect(10));

        // 규칙 1 등급

        [Test]
        public void Normal_HasNoActiveAndAtMostOnePassive()
        {
            Assert.DoesNotThrow(() => Monster(UnitType.Normal, null, null, Poke));
            Rejects(() => Monster(UnitType.Normal, Charging, null, Skill(2, id: "slam")), "a Normal monster has no active skill");
            Rejects(() => Monster(UnitType.Normal, null, null, Poke, Passive("other", SkillTrigger.OnBattleStart, TargetType.Self, new EnergyEffect(1))),
                "a Normal monster has at most one passive");
        }

        [Test]
        public void Elite_HasAtMostOneActive()
        {
            Assert.DoesNotThrow(() => Monster(UnitType.Elite, Charging, PatternOf("basic", "slam"), Skill(2, id: "slam"), Poke));
            Rejects(() => Monster(UnitType.Elite, Charging, null, Skill(2, id: "slam"), Skill(1, id: "roar")), "an Elite monster has at most one active skill");
        }

        [Test]
        public void Boss_HasOneToThreeActivesAndAPattern()
        {
            var four = Enumerable.Range(0, 4).Select(i => Skill(1, id: "s" + i)).ToArray();
            Assert.DoesNotThrow(() => Monster(UnitType.Boss, Charging, PatternOf("s0", "s1", "s2"), four.Take(3).ToArray()));
            Rejects(() => Monster(UnitType.Boss, Charging, PatternOf("basic"), Poke), "a Boss monster has 1 to 3 active skills");
            Rejects(() => Monster(UnitType.Boss, Charging, PatternOf("s0"), four), "a Boss monster has 1 to 3 active skills");
            Rejects(() => Monster(UnitType.Boss, Charging, null, Skill(2, id: "slam")), "a Boss monster needs a pattern");
        }

        [Test]
        public void Energy_IsOnlyForMonstersWithActives()
        {
            Rejects(() => new MonsterDef("mon", "몬스터", UnitType.Normal, Stats(300, 40, 8, Charging), null, new SkillDef[0], null, new StatusCategory[0], "sprite"),
                "monster mon: EnergyMax must be 0 for Normal without active skills");
            Rejects(() => Monster(UnitType.Normal, Charging, null), "monster mon: initialEnergy is not allowed for Normal without active skills");
            Rejects(() => Monster(UnitType.Boss, new EnergySetup(3, 4, 0, 1), PatternOf("slam"), Skill(2, id: "slam")), "initialEnergy is greater than EnergyMax");
            Rejects(() => new MonsterDef("mon", "몬스터", UnitType.Elite, Stats(300, 40, 8, Charging), null, new[] { Skill(2, id: "slam") }, null,
                new StatusCategory[0], "sprite"), "monster mon: initialEnergy is required for Elite");
        }

        [Test]
        public void PatternItCannotFollow_IsRejected()
        {
            Rejects(() => Monster(UnitType.Boss, Charging, PatternOf("roar"), Skill(2, id: "slam")), "names roar, not one of its active skills");
            Rejects(() => Monster(UnitType.Boss, Charging, PatternOf("slam"), Skill(4, id: "slam")), "can never pay for slam");
            Rejects(() => Monster(UnitType.Boss, new EnergySetup(3, 1, 0, 0), PatternOf("slam"), Skill(2, id: "slam")), "can never pay for slam");
            // 충전이 없으면 처음 한 번은 내도 그 뒤로는 못 낸다.
            Rejects(() => Monster(UnitType.Boss, new EnergySetup(3, 2, 0, 0), PatternOf("slam"), Skill(2, id: "slam")), "can never pay for slam");
            Rejects(() => Monster(UnitType.Normal, null, PatternOf("basic"), Poke), "a pattern needs energy");
        }

        [Test]
        public void Immunity_OnlyForStatusCategoriesOnce()
        {
            StatusCategory[] immune = null;
            MonsterDef Make() => new MonsterDef("mon", "몬스터", UnitType.Normal, Stats(300, 40, 8), null, new SkillDef[0], null, immune, "sprite");
            immune = new[] { StatusCategory.Shield };
            Rejects(Make, "immuneCategories can only have Dot, Control and StatMod");
            immune = new[] { StatusCategory.Dot, StatusCategory.Dot };
            Rejects(Make, "immuneCategories has a duplicate");
            immune = new[] { StatusCategory.Dot, StatusCategory.Control, StatusCategory.StatMod };
            Assert.DoesNotThrow(() => Make());
        }

        // 규칙 3 배율

        private static string HpAtk(StatBlock stats) => stats[StatType.Hp] + "/" + stats[StatType.Atk];

        /// <summary>공식은 게임 데이터의 배율이 아니라 여기서 정한 배율(진행도 HP 6%, Atk 4%, 챕터 160%)로 본다. 데이터의 배율을 바꿔도 공식의 시험은 그대로다.</summary>
        private static readonly MonsterScaling Rule = new MonsterScaling(6, 4, 160);

        [Test]
        public void Scaling_GrowsByDepthAndChapter()
        {
            var stats = Stats(hp: 900, atk: 50);
            Assert.AreEqual("900/50", HpAtk(Rule.Apply(stats, 0, 1)));
            Assert.AreEqual("1656/78", HpAtk(Rule.Apply(stats, 14, 1)));
            Assert.AreEqual("2649.6/124.8", HpAtk(Rule.Apply(stats, 14, 2)));
        }

        [Test]
        public void Scaling_RoundsDownInTenthsAndLeavesOtherStats()
        {
            var stats = Stats(hp: 220, atk: 30);
            var scaled = Rule.Apply(stats, 1, 3);

            // 220 × 1.06 × 1.6² = 596.992
            Assert.AreEqual(StatNumber.FromTenths(5969), scaled[StatType.Hp]);
            foreach (var stat in new[] { StatType.Def, StatType.Spd, StatType.CritDmg, StatType.Accuracy }) Assert.AreEqual(stats[stat], scaled[stat], stat.ToString());
        }

        [Test]
        public void Scaling_RejectsWrongInput()
        {
            Assert.Throws<ArgumentException>(() => Book.Scaling.Apply(Book.Monsters[0].BaseStats, -1, 1));
            Assert.Throws<ArgumentException>(() => Book.Scaling.Apply(Book.Monsters[0].BaseStats, 0, 0));
        }

        [Test]
        public void AssembledUnits_AreScaledAndInSlotOrder()
        {
            var encounter = Book.Encounter("enc_slime_king");
            var party = EncounterAssembler.Assemble(Book, encounter, 14, 1);

            Assert.AreEqual("mon_slime_king", encounter.MonsterIds[0]);
            CollectionAssert.AreEqual(encounter.MonsterIds, party.Foes.Select(foe => foe.Setup.SourceId));
            CollectionAssert.AreEqual(Enumerable.Range(0, encounter.MonsterIds.Count), party.Foes.Select(foe => foe.Setup.SlotIndex));
            Assert.AreEqual(HpAtk(Book.Scaling.Apply(Book.Monster("mon_slime_king").BaseStats, 14, 1)), HpAtk(party.Foes[0].Setup.BaseStats));
            Assert.AreEqual(UnitType.Boss, party.Foes[0].Setup.UnitType);
            Assert.AreSame(Book.Monster("mon_slime_king").Pattern, party.Foes[0].Setup.Pattern);
            Assert.IsTrue(party.Foes.SelectMany(foe => foe.Setup.Skills).All(skill => skill.Source == SkillSource.Monster));
        }

        [Test]
        public void Assemble_RejectsADepthOutsideTheEncounter()
        {
            Assert.Throws<ArgumentException>(() => EncounterAssembler.Assemble(Book, Book.Encounter("enc_slime_king"), 13, 1));
        }

        // 규칙 2 구성 뽑기

        private static EncounterDef Draw(EncounterNode node, int depth, string previous, IReadOnlyCollection<string> taken, int seed) =>
            EncounterDraw.Encounter(Book, Table, node, depth, previous, taken, new BattleRandom(seed));

        [Test]
        public void Draw_GivesOnlyEncountersOfTheNodeAndDepth()
        {
            for (var seed = 0; seed < 200; seed++)
            {
                var drawn = Draw(EncounterNode.Battle, 0, null, null, seed);
                CollectionAssert.Contains(new[] { "enc_slime_pair", "enc_goblin_pair", "enc_slime_goblin" }, drawn.Id);
            }
        }

        [Test]
        public void Draw_DoesNotRepeatThePreviousEncounter()
        {
            var seen = Enumerable.Range(0, 300).Select(seed => Draw(EncounterNode.Battle, 0, "enc_slime_pair", null, seed).Id).Distinct().OrderBy(id => id);

            CollectionAssert.AreEqual(new[] { "enc_goblin_pair", "enc_slime_goblin" }, seen);
        }

        [Test]
        public void Draw_RepeatsWhenThereIsNothingElse()
        {
            Assert.AreEqual("enc_slime_king", Draw(EncounterNode.Boss, 14, "enc_slime_king", new[] { "enc_slime_king" }, 1).Id);
        }

        [Test]
        public void Draw_AvoidsOtherDoorsOnlyAfterThePrevious()
        {
            var taken = new[] { "enc_orc_warrior_goblin" };
            for (var seed = 0; seed < 100; seed++)
            {
                Assert.AreEqual("enc_orc_warrior_goblin", Draw(EncounterNode.Elite, 8, "enc_orc_warrior", taken, seed).Id);
                Assert.AreEqual("enc_orc_warrior", Draw(EncounterNode.Elite, 8, null, taken, seed).Id);
            }
        }

        [Test]
        public void Draw_FollowsTheWeights()
        {
            // 가중치를 모두 10 으로 고르게 한 뒤 진행도 0 의 첫 일반 전투만 30 으로 한다. 데이터의 가중치와 범위를 몰라도 된다.
            var first = Book.Candidates(Table, EncounterNode.Battle, 0)[0];
            var book = MonsterRelicData.ReadBook("encounters.json", text => System.Text.RegularExpressions.Regex.Replace(
                System.Text.RegularExpressions.Regex.Replace(text, "\"weight\": [0-9]+", "\"weight\": 10"),
                "(\"id\": \"" + first.Id + "\",[^}]*\"weight\": )10", "${1}30"));
            Assert.AreEqual(30, book.Encounter(first.Id).Weight);
            var others = book.Candidates(Table, EncounterNode.Battle, 0).Count - 1;
            var random = new BattleRandom(7);
            const int draws = 5000;
            var hits = Enumerable.Range(0, draws).Count(_ => EncounterDraw.Encounter(book, Table, EncounterNode.Battle, 0, null, null, random).Id == first.Id);

            var expected = 30.0 / (30 + 10 * others);
            Assert.That(hits / (double)draws, Is.InRange(expected - 0.04, expected + 0.04));
        }

        [Test]
        public void Draw_IsFixedByTheRandom()
        {
            string[] Run(int seed)
            {
                var random = new BattleRandom(seed);
                return Enumerable.Range(0, 30).Select(i => EncounterDraw.Encounter(Book, Table, EncounterNode.Battle, i % 14, null, null, random).Id).ToArray();
            }

            CollectionAssert.AreEqual(Run(42), Run(42));
            CollectionAssert.AreNotEqual(Run(42), Run(43));
        }

        [Test]
        public void Draw_RejectsADepthWithoutEncounters()
        {
            var error = Assert.Throws<ArgumentException>(() => Draw(EncounterNode.Elite, 3, null, null, 1));
            StringAssert.Contains("has no Elite encounter at depth 3", error.Message);
        }

        // 규칙 7 엘리트 특성

        [Test]
        public void Traits_GoOnTheFirstStageOnlyWhenAsked()
        {
            var traits = Book.Traits;
            Assert.IsFalse(traits.AppliesAt(0, false));
            Assert.IsTrue(traits.AppliesAt(0, true));
            Assert.IsTrue(traits.AppliesAt(1, false));
            Assert.IsTrue(traits.AppliesAt(2, true));
            Assert.Throws<ArgumentException>(() => traits.AppliesAt(-1, true));
        }

        // 도전 단계가 적에게 얹는 조정(11 규칙 9)

        [Test]
        public void Tuning_MultipliesHpAndAtkAfterTheDepthScalingAndRoundsDown()
        {
            var monster = Book.Monster("mon_goblin");
            var plain = EncounterAssembler.Assemble(Book, Book.Encounter("enc_goblin_pair"), 3, 1).Foes[0].Setup.BaseStats;
            // 시험이 정한 비율. 데이터의 도전 단계 수치와 상관없다.
            var tuned = EncounterAssembler.Assemble(Book, Book.Encounter("enc_goblin_pair"), 3, 1, null, new EnemyTuning(15, 10, false)).Foes[0].Setup.BaseStats;

            Assert.AreEqual(plain[StatType.Hp].Tenths * 115 / 100, tuned[StatType.Hp].Tenths);
            Assert.AreEqual(plain[StatType.Atk].Tenths * 110 / 100, tuned[StatType.Atk].Tenths);
            foreach (var stat in new[] { StatType.Def, StatType.Spd, StatType.CritRate, StatType.Dodge }) Assert.AreEqual(plain[stat], tuned[stat], stat.ToString());
            Assert.AreSame(monster.Pattern, EncounterAssembler.Assemble(Book, Book.Encounter("enc_goblin_pair"), 3, 1, null, new EnemyTuning(15, 10, true)).Foes[0].Setup.Pattern);
        }

        [Test]
        public void Tuning_RoundsDownInTenths()
        {
            var stats = new StatBlock(stat => stat == StatType.Hp ? StatNumber.FromTenths(3333) : stat == StatType.Atk ? StatNumber.FromTenths(77) : StatNumber.FromTenths(10));
            var tuned = new EnemyTuning(15, 10, false).Apply(stats);
            // 3333 × 1.15 = 3832.95, 77 × 1.1 = 84.7
            Assert.AreEqual(StatNumber.FromTenths(3832), tuned[StatType.Hp]);
            Assert.AreEqual(StatNumber.FromTenths(84), tuned[StatType.Atk]);
        }

        [Test]
        public void Tuning_NoneChangesNothing()
        {
            var plain = EncounterAssembler.Assemble(Book, Book.Encounter("enc_slime_king"), 14, 1);
            var none = EncounterAssembler.Assemble(Book, Book.Encounter("enc_slime_king"), 14, 1, null, EnemyTuning.None);
            Assert.IsTrue(EnemyTuning.None.ChangesNothing);
            Assert.AreEqual(HpAtk(plain.Foes[0].Setup.BaseStats), HpAtk(none.Foes[0].Setup.BaseStats));
            Assert.AreSame(plain.Foes[0].Setup.Pattern, none.Foes[0].Setup.Pattern);
            Assert.Throws<ArgumentException>(() => new EnemyTuning(-100, 0, false));
        }

        [Test]
        public void Tuning_StartsOnlyTheBossAtItsSecondPhase()
        {
            var king = Book.Monster("mon_slime_king");
            Assert.GreaterOrEqual(king.Pattern.Phases.Count, 2, "the boss of chapter 1 has a second phase");
            var party = EncounterAssembler.Assemble(Book, Book.Encounter("enc_slime_king"), 14, 1, null, new EnemyTuning(0, 0, true));
            var pattern = party.Foes[0].Setup.Pattern;

            Assert.AreEqual(king.Pattern.Phases.Count - 1, pattern.Phases.Count);
            Assert.AreEqual(100, pattern.Phases[0].HpBelowPercent);
            CollectionAssert.AreEqual(king.Pattern.Phases[1].Actions, pattern.Phases[0].Actions);
            Assert.AreEqual(HpAtk(EncounterAssembler.Assemble(Book, Book.Encounter("enc_slime_king"), 14, 1).Foes[0].Setup.BaseStats), HpAtk(party.Foes[0].Setup.BaseStats));
            foreach (var foe in party.Foes.Skip(1)) Assert.AreSame(foe.Monster.Pattern, foe.Setup.Pattern, foe.Monster.Id);
        }

        [Test]
        public void Pattern_StartingAtALaterPhaseDropsTheEarlierOnes()
        {
            var pattern = new PatternDef("p", new[] { new PatternPhase(100, new[] { "a" }), new PatternPhase(60, new[] { "b", "basic" }), new PatternPhase(30, new[] { "c" }) });

            Assert.AreSame(pattern, pattern.StartingAt(0));
            var second = pattern.StartingAt(1);
            Assert.AreEqual("p", second.Id);
            CollectionAssert.AreEqual(new[] { 100, 30 }, second.Phases.Select(phase => phase.HpBelowPercent));
            CollectionAssert.AreEqual(new[] { "b", "basic" }, second.Phases[0].Actions);
            CollectionAssert.AreEqual(new[] { "c" }, second.Phases[1].Actions);
            var last = pattern.StartingAt(5);
            CollectionAssert.AreEqual(new[] { 100 }, last.Phases.Select(phase => phase.HpBelowPercent));
            CollectionAssert.AreEqual(new[] { "c" }, last.Phases[0].Actions);
            var one = PatternOf("a");
            Assert.AreSame(one, one.StartingAt(1));
            Assert.Throws<ArgumentException>(() => pattern.StartingAt(-1));
        }

        [Test]
        public void TraitDraw_SkipsThePreviousTraitAndCoversTheRest()
        {
            var random = new BattleRandom(3);
            var seen = Enumerable.Range(0, 300).Select(_ => EncounterDraw.Trait(Book.Traits, "trait_tough", random).Id).Distinct().OrderBy(id => id);

            CollectionAssert.AreEqual(new[] { "trait_enraged", "trait_swift", "trait_venomous" }, seen);
        }

        [Test]
        public void Trait_GoesOnlyOnTheEliteAndNamesIt()
        {
            var party = EncounterAssembler.Assemble(Book, Book.Encounter("enc_orc_warrior_goblin"), 8, 1, Book.Traits["trait_swift"]);

            Assert.AreEqual("재빠른 오크 전사", party.Foes[0].Name);
            Assert.AreEqual("고블린", party.Foes[1].Name);
            Assert.IsNull(party.Foes[1].Trait);
            var scaled = Book.Scaling.Apply(Book.Monster("mon_orc_warrior").BaseStats, 8, 1);
            var swift = Book.Traits["trait_swift"].StatChanges;
            Assert.AreEqual(scaled[StatType.Spd].Tenths + swift[StatType.Spd].Tenths, party.Foes[0].Setup.BaseStats[StatType.Spd].Tenths);
            Assert.AreEqual(scaled[StatType.Dodge].Tenths + swift[StatType.Dodge].Tenths, party.Foes[0].Setup.BaseStats[StatType.Dodge].Tenths);
            Assert.AreEqual(Book.Monster("mon_goblin").BaseStats[StatType.Spd], party.Foes[1].Setup.BaseStats[StatType.Spd]);
        }

        [Test]
        public void Trait_IsRejectedWithoutAnElite()
        {
            Assert.Throws<ArgumentException>(() => EncounterAssembler.Assemble(Book, Book.Encounter("enc_goblin_pair"), 1, 1, Book.Traits["trait_tough"]));
        }

        private static BattleTestKit Fight(string encounter, int depth, EliteTraitDef trait = null, int playerHp = 100000, int playerAtk = 1, EnemyTuning tuning = null)
        {
            var party = EncounterAssembler.Assemble(Book, Book.Encounter(encounter), depth, 1, trait, tuning);
            return new BattleTestKit(party.ApplyTo(Setup(Player(hp: playerHp, atk: playerAtk))));
        }

        [Test]
        public void ToughTrait_RaisesDefInBattle()
        {
            var trait = Book.Traits["trait_tough"];
            var kit = Fight("enc_orc_warrior", 4, trait);

            Assert.Greater(trait.StatChanges[StatType.Def].Tenths, 0);
            Assert.AreEqual(Book.Monster("mon_orc_warrior").BaseStats[StatType.Def].Tenths + trait.StatChanges[StatType.Def].Tenths, kit.Unit(1).Stats[StatType.Def].Tenths);
        }

        [Test]
        public void EnragedTrait_RaisesAtkOnceBelowHalf()
        {
            var kit = Fight("enc_orc_warrior", 4, Book.Traits["trait_enraged"]);
            var orc = kit.Unit(1);
            var before = orc.Stats[StatType.Atk];
            var atk = new List<StatNumber>();
            // 발동 선(최대 HP 의 TriggerParam%)은 데이터에서 읽는다. 플레이어 턴이 끝날 때마다 선 바로 위, 선, 그 아래로 깎고 공격력을 적는다.
            var line = orc.MaxHp * Book.Traits["trait_enraged"].Passive.TriggerParam.Value / 100;
            kit.On(TriggerType.TurnEnd, 0, () =>
            {
                if (atk.Count >= 3) return;
                kit.DealPiercing(1, atk.Count == 0 ? orc.CurrentHp - line - 1 : atk.Count == 1 ? 1 : 10, 0);
                atk.Add(orc.Stats[StatType.Atk]);
            });
            while (atk.Count < 3) kit.Step();

            // 선 바로 위에서는 그대로, 선에서 한 번 오르고, 그 아래로 더 깎여도 다시 오르지 않는다.
            Assert.AreEqual(before.Tenths, atk[0].Tenths);
            Assert.Greater(atk[1].Tenths, before.Tenths);
            Assert.AreEqual(atk[1].Tenths, atk[2].Tenths);
            CollectionAssert.AreEqual(new[] { "1 passive_trait_enraged" }, kit.Fired());
        }

        [Test]
        public void VenomousTrait_PoisonsTheTargetSometimes()
        {
            var kit = Fight("enc_orc_warrior", 4, Book.Traits["trait_venomous"]);
            kit.Step(60);

            var fired = kit.Fired().Count(line => line == "1 passive_trait_venomous");
            var acted = kit.Choices(1).Length;
            Assert.Greater(fired, 0);
            Assert.Less(fired, acted);
        }

        [Test]
        public void MaskedOrc_PoisonsWithItsPassive()
        {
            var kit = Fight("enc_masked_orc_pair", 3);
            kit.Step(80);

            Assert.IsTrue(kit.Fired().Any(line => line.EndsWith(" passive_toxic_touch", StringComparison.Ordinal)));
        }

        // 규칙 5 면역

        [Test]
        public void Immunity_GoesIntoTheBattleUnit()
        {
            var book = MonsterRelicData.ReadBook("monsters.json", text => MonsterRelicData.Once(text, "\"immuneCategories\": []", "\"immuneCategories\": [\"Dot\"]"));
            var party = EncounterAssembler.Assemble(book, book.Encounter("enc_slime_goblin"), 0, 1);

            CollectionAssert.AreEqual(new[] { StatusCategory.Dot }, party.Foes[0].Setup.ImmuneCategories);
            var burn = Passive("burn_all", SkillTrigger.OnBattleStart, TargetType.AllEnemies, new ApplyStatusEffect(Burn));
            var kit = new BattleTestKit(party.ApplyTo(Setup(Player(hp: 100000, skills: burn))));
            kit.Step(3);

            Assert.AreEqual(0, kit.Unit(1).Statuses.Count);
            Assert.AreEqual(1, kit.Unit(2).Statuses.Count);
        }

        // 규칙 4 실제 보스 패턴

        [Test]
        public void SlimeKing_FollowsItsPatternAndTurnsAtHalf()
        {
            var kit = Fight("enc_slime_king", 14);
            var king = kit.Unit(1);
            // 세 번째 행동(slam) 뒤, 에너지가 0 일 때 HP 를 절반으로 만든다.
            kit.On(TriggerType.TurnEnd, 1, () =>
            {
                if (kit.Choices(1).Length == 3) kit.DealPiercing(1, king.CurrentHp - king.MaxHp / 2, 0);
            });
            while (kit.Choices(1).Length < 11) kit.Step();

            var actions = kit.Choices(1).Select(choice => choice.SkillInstanceId == null
                ? "basic"
                : king.Skills.Single(skill => skill.InstanceId == choice.SkillInstanceId).Def.Id.Replace("skill_king_", "")).ToArray();

            // 50% 단계는 roar 부터 시작하고, 에너지가 모자란 동안은 일반 공격하며 자리를 지킨다.
            CollectionAssert.AreEqual(new[] { "basic", "basic", "slam", "basic", "basic", "roar", "basic", "basic", "slam", "basic", "basic" }, actions);
            Assert.AreEqual(1, king.PatternPhase);
        }

        /// <summary>두 번째 단계로 시작한 보스는 첫 스킬부터 그 단계의 순서로 스킬을 쓰고, HP 가 줄어도 단계가 바뀌지 않는다.</summary>
        [Test]
        public void SlimeKingFromTheSecondPhase_UsesItsSkillsInThatOrder()
        {
            var kit = Fight("enc_slime_king", 14, tuning: new EnemyTuning(0, 0, true));
            var king = kit.Unit(1);
            kit.On(TriggerType.TurnEnd, 1, () =>
            {
                if (kit.Choices(1).Length == 3) kit.DealPiercing(1, king.CurrentHp - king.MaxHp / 3, 0);
            });
            while (kit.Choices(1).Length < 14) kit.Step();

            var skills = kit.Choices(1).Where(choice => choice.SkillInstanceId != null)
                .Select(choice => king.Skills.Single(skill => skill.InstanceId == choice.SkillInstanceId).Def.Id).ToList();
            var order = Book.Monster("mon_slime_king").Pattern.Phases[1].Actions.Where(action => action != PatternPhase.BasicAttack).ToList();
            Assert.IsNotEmpty(skills);
            CollectionAssert.AreEqual(Enumerable.Range(0, skills.Count).Select(i => order[i % order.Count]), skills);
            Assert.AreEqual(0, king.PatternPhase);
        }
    }
}
