using System;
using System.Collections.Generic;
using System.Linq;
using DungeonGO2.Battle;
using DungeonGO2.Battle.Monsters;
using DungeonGO2.Battle.Relics;
using NUnit.Framework;
using static DungeonGO2.Tests.EditMode.Battle.MonsterRelicData;
using static DungeonGO2.Tests.EditMode.Battle.BattleTestKit;

namespace DungeonGO2.Tests.EditMode.Battle
{
    /// <summary>기획서 12-1 규칙 1(얻기)과 2(효과). 유물 6개의 데이터와 전투 효과.</summary>
    public sealed class RelicTests
    {
        private static RelicBook Book => MonsterRelicData.Relics;

        private static readonly string[] All =
            { "relic_ember_jar", "relic_warm_heart", "relic_hourglass", "relic_thorn_armor", "relic_red_fang", "relic_glass_sword" };

        // 데이터

        [Test]
        public void Relics_AreTheSixOfTheDesign()
        {
            CollectionAssert.AreEqual(All, Book.Relics.Select(relic => relic.Id));
            CollectionAssert.AreEqual(new[] { "불씨 항아리", "데워진 심장", "모래시계", "가시 갑옷", "붉은 송곳니", "유리 검" }, Book.Relics.Select(relic => relic.Name));
            Assert.AreEqual(2, Book.OfferCount);
            Assert.IsTrue(Book.Relics.All(relic => relic.UnlockedByDefault));
            Assert.IsTrue(Book.Relics.All(relic => relic.IconKey == relic.Id.Replace("relic_", "icon_relic_")));
            CollectionAssert.AreEqual(new[] { "passive_relic_ember_jar" }, Book["relic_ember_jar"].Passives.Select(skill => skill.Id));
            var glass = Book["relic_glass_sword"];
            CollectionAssert.IsEmpty(glass.Passives);
            // 수치는 밸런스가 정한다. 공격력을 올리고 최대 HP 를 깎는 맞바꿈만 본다.
            CollectionAssert.AreEqual(new[] { "Atk Percent +", "Hp Percent -" }, glass.Modifiers.Select(change => change.Stat + " " + change.Kind + " " + (change.Value.Tenths > 0 ? "+" : "-")));
        }

        /// <summary>
        /// 설명에 적힌 숫자가 효과의 숫자와 같은 순서, 같은 부호다(발동 조건 값, 효과 값, 보정 값 순서).
        /// "4라운드마다 에너지 +2" 를 "2라운드마다 에너지 +4" 로, "최대 HP -15%" 를 "+15%" 로 바꾸면 실패한다.
        /// </summary>
        [Test]
        public void Descriptions_ShowTheNumbersOfTheEffects()
        {
            foreach (var relic in Book.Relics)
            {
                var written = System.Text.RegularExpressions.Regex.Matches(relic.Description, "[+-]?[0-9]+").Select(match => int.Parse(match.Value));
                CollectionAssert.AreEqual(EffectNumbers(relic), written, relic.Id + ": " + relic.Description);
            }
        }

        private static IEnumerable<int> EffectNumbers(RelicDef relic)
        {
            foreach (var skill in relic.Passives)
            {
                if (skill.TriggerParam.HasValue) yield return skill.TriggerParam.Value;
                foreach (var effect in skill.Effects)
                {
                    switch (effect)
                    {
                        case EnergyEffect energy: yield return energy.Amount; break;
                        case DamageEffect damage: yield return damage.CoefPercent.Whole; break;
                        case AmountEffect amount:
                            if (amount.CoefPercent.HasValue) yield return amount.CoefPercent.Value.Whole;
                            if (amount.MaxHpPercent.HasValue) yield return amount.MaxHpPercent.Value.Whole;
                            break;
                    }
                }
            }

            foreach (var change in relic.Modifiers) yield return change.Value.Whole;
        }

        private static void Rejects(Func<string, string> change, string message)
        {
            var error = Assert.Throws<ArgumentException>(() => MonsterRelicData.ReadRelics(change));
            StringAssert.Contains(message, error.Message);
        }

        [Test]
        public void WrongRelicFiles_AreRejected()
        {
            Rejects(text => Once(text, "\"iconKey\"", "\"icon\""), "unknown field: icon");
            Rejects(text => Once(text, "\"relic_warm_heart\"", "\"relic_ember_jar\""), "relic relic_ember_jar is defined twice");
            Rejects(text => Once(text, "\"passive_relic_ember_jar\"", "\"passive_nothing\""), "unknown skill: passive_nothing");
            Rejects(text => Once(text, "\"passive_relic_ember_jar\"", "\"skill_cleave\""), "skill_cleave is not a passive");
            Rejects(text => Once(text, "\"passive_relic_ember_jar\"\n            ]", "]"), "a relic needs a passive or a modifier");
            Rejects(text => Once(text, "\"stat\": \"Atk\"", "\"stat\": \"Power\""), "Power");
            Rejects(text => Once(text, "\"offerCount\": 2", "\"offerCount\": 0"), "offerCount must be 1 or more");
        }

        // 규칙 1 얻기

        [Test]
        public void OnlyElites_GiveRelics()
        {
            Assert.IsTrue(RelicDraw.IsRewardedBy(EncounterNode.Elite));
            Assert.IsFalse(RelicDraw.IsRewardedBy(EncounterNode.Battle));
            Assert.IsFalse(RelicDraw.IsRewardedBy(EncounterNode.Boss));
        }

        private static IReadOnlyList<string> Offer(IReadOnlyCollection<string> owned, int seed, RelicBook book = null, IReadOnlyCollection<string> unlocked = null) =>
            RelicDraw.Offer(book ?? Book, owned, unlocked ?? new string[0], new BattleRandom(seed));

        [Test]
        public void Offer_ShowsTwoDifferentRelicsNotOwned()
        {
            var owned = new[] { "relic_ember_jar", "relic_glass_sword" };
            var seen = new HashSet<string>();
            for (var seed = 0; seed < 200; seed++)
            {
                var offer = Offer(owned, seed);
                Assert.AreEqual(2, offer.Count);
                Assert.AreNotEqual(offer[0], offer[1]);
                CollectionAssert.IsEmpty(offer.Intersect(owned));
                seen.UnionWith(offer);
            }

            CollectionAssert.AreEquivalent(All.Except(new[] { "relic_ember_jar", "relic_glass_sword" }), seen);
        }

        [Test]
        public void Offer_ShrinksWhenFewAreLeft()
        {
            CollectionAssert.AreEqual(new[] { "relic_glass_sword" }, Offer(All.Take(5).ToArray(), 1));
            CollectionAssert.IsEmpty(Offer(All, 1));
        }

        [Test]
        public void LockedRelic_AppearsOnlyOnceUnlocked()
        {
            var book = MonsterRelicData.ReadRelics(text => Once(text, "\"unlockedByDefault\": true", "\"unlockedByDefault\": false"));
            var others = All.Skip(1).ToArray();

            CollectionAssert.IsEmpty(Offer(others, 1, book));
            CollectionAssert.AreEqual(new[] { "relic_ember_jar" }, Offer(others, 1, book, new[] { "relic_ember_jar" }));
        }

        [Test]
        public void Offer_IsFixedByTheRandom()
        {
            var first = Enumerable.Range(0, 20).SelectMany(seed => Offer(new string[0], seed)).ToArray();
            var again = Enumerable.Range(0, 20).SelectMany(seed => Offer(new string[0], seed)).ToArray();

            CollectionAssert.AreEqual(first, again);
        }

        [Test]
        public void Take_AddsInOrderOrPasses()
        {
            var owned = new[] { "relic_hourglass" };
            var offer = new[] { "relic_red_fang", "relic_thorn_armor" };

            CollectionAssert.AreEqual(new[] { "relic_hourglass", "relic_thorn_armor" }, RelicDraw.Take(Book, owned, offer, "relic_thorn_armor"));
            CollectionAssert.AreEqual(owned, RelicDraw.Take(Book, owned, offer, null));
        }

        [Test]
        public void Take_RejectsWhatWasNotOfferedOrIsOwned()
        {
            StringAssert.Contains("is not in the offer",
                Assert.Throws<ArgumentException>(() => RelicDraw.Take(Book, new string[0], new[] { "relic_red_fang" }, "relic_hourglass")).Message);
            StringAssert.Contains("is already owned",
                Assert.Throws<ArgumentException>(() => RelicDraw.Take(Book, new[] { "relic_red_fang" }, new[] { "relic_red_fang" }, "relic_red_fang")).Message);
            StringAssert.Contains("unknown relic",
                Assert.Throws<ArgumentException>(() => RelicDraw.Take(Book, new string[0], new[] { "relic_nothing" }, "relic_nothing")).Message);
        }

        // 규칙 2 효과

        [Test]
        public void RelicSkillsAndModifiers_ComeFromRun()
        {
            Assert.IsTrue(Book.Relics.SelectMany(relic => relic.RunSkills()).All(skill => skill.Source == SkillSource.Run));
            var modifiers = Book["relic_glass_sword"].RunModifiers(7).ToArray();
            Assert.IsTrue(modifiers.All(modifier => modifier.Source.Kind == StatSourceKind.Run && modifier.Source.Id == 7));
        }

        private static SkillDef Card(string id) => Passive(id, SkillTrigger.OnBattleStart, TargetType.Self, new EnergyEffect(1));

        /// <summary>카드와 유물은 함께 얻은 순서로 발동한다(06 규칙 8-5).</summary>
        [Test]
        public void CardsAndRelics_FireInTheOrderGained()
        {
            var gains = new[]
            {
                new RunGain(2, Own(SkillSource.Run, Card("card_late"))),
                new RunGain(0, Own(SkillSource.Run, Card("card_first"))),
                new RunGain(1, Book["relic_warm_heart"].RunSkills())
            };
            var player = Player(energy: new EnergySetup(5, 0, 0, 0));
            player.Skills = RelicEffects.RunSkillsInOrder(gains);
            var kit = new BattleTestKit(Setup(player, Enemy(0)));
            kit.Step();

            CollectionAssert.AreEqual(new[] { "0 card_first", "0 passive_relic_warm_heart", "0 card_late" }, kit.Fired());
        }

        [Test]
        public void RunSkillsInOrder_RejectsASharedOrderAndOtherSources()
        {
            var relic = Book["relic_warm_heart"].RunSkills();
            Assert.Throws<ArgumentException>(() => RelicEffects.RunSkillsInOrder(new[] { new RunGain(1, relic), new RunGain(1, Own(SkillSource.Run, Card("card"))) }));
            Assert.Throws<ArgumentException>(() => RelicEffects.RunSkillsInOrder(new[] { new RunGain(0, Own(SkillSource.Character, Card("card"))) }));
        }

        private static BattleTestKit WithRelic(string relic, UnitSetup player, params UnitSetup[] enemies)
        {
            player.Skills = Book[relic].RunSkills().ToList();
            player.Modifiers = Book[relic].RunModifiers(0).ToList();
            return new BattleTestKit(Setup(player, enemies.Length == 0 ? new[] { Enemy(0) } : enemies));
        }

        [Test]
        public void EmberJar_BurnsEveryEnemyAtTheStart()
        {
            var kit = WithRelic("relic_ember_jar", Player(), Enemy(0), Enemy(1));
            kit.Step();

            Assert.AreEqual(new[] { "status_burn", "status_burn" }, new[] { 1, 2 }.Select(id => kit.Unit(id).Statuses.Single().Def.Id).ToArray());
        }

        /// <summary>유물 패시브 하나의 에너지 효과 양. 시험은 데이터의 수치를 읽어 기대값을 낸다.</summary>
        private static int EnergyOf(string relic) => ((EnergyEffect)Book[relic].Passives.Single().Effects.Single()).Amount;

        [Test]
        public void WarmHeart_GivesEnergyAtTheStart()
        {
            var kit = WithRelic("relic_warm_heart", Player(energy: new EnergySetup(10, 0, 0, 0)));
            kit.Step();

            Assert.Greater(EnergyOf("relic_warm_heart"), 0);
            Assert.AreEqual(EnergyOf("relic_warm_heart"), kit.Unit(0).Energy);
        }

        [Test]
        public void Hourglass_GivesEnergyEveryNthRound()
        {
            var every = Book["relic_hourglass"].Passives.Single().TriggerParam.Value;
            var amount = EnergyOf("relic_hourglass");
            var kit = WithRelic("relic_hourglass", Player(energy: new EnergySetup(100, 0, 0, 0)));
            var energy = new List<int>();
            kit.On(TriggerType.TurnEnd, 0, () => energy.Add(kit.Unit(0).Energy.Value));
            var turns = 2 * every + 1;
            while (energy.Count < turns) kit.Step();

            // N라운드가 끝날 때 발동하므로 N+1라운드의 턴부터 보인다.
            CollectionAssert.AreEqual(Enumerable.Range(1, turns).Select(round => (round - 1) / every * amount), energy);
        }

        [Test]
        public void ThornArmor_HitsTheAttackerBack()
        {
            var kit = WithRelic("relic_thorn_armor", Player(atk: 100), Enemy(0, hp: 100000, atk: 10, spd: 20));
            kit.Step();

            Assert.AreEqual("0 passive_relic_thorn_armor", kit.Fired().First());
            Assert.Less(kit.Unit(1).CurrentHp, 100000);
        }

        [Test]
        public void RedFang_HealsOnAKill()
        {
            var kit = WithRelic("relic_red_fang", Player(hp: 1000, atk: 1000), Enemy(0, hp: 10), Enemy(1, hp: 100000));
            kit.On(TriggerType.TurnStart, 0, () =>
            {
                if (kit.Unit(0).CurrentHp == 1000) kit.DealPiercing(0, 500, 1);
            });
            kit.Step();

            // 최대 HP 1000 의 p% 는 p 를 0.1% 단위로 센 수와 같다.
            var tenths = ((AmountEffect)Book["relic_red_fang"].Passives.Single().Effects.Single()).MaxHpPercent.Value.Tenths;
            CollectionAssert.AreEqual(new[] { "0 passive_relic_red_fang" }, kit.Fired());
            Assert.Greater(tenths, 0);
            Assert.AreEqual(500 + tenths, kit.Unit(0).CurrentHp);
        }

        /// <summary>유리 검의 stat 보정 비율을 소수 1자리(0.1%) 단위로. 시험은 데이터의 수치를 읽어 기대값을 낸다.</summary>
        private static long GlassTenths(StatType stat) => Book["relic_glass_sword"].Modifiers.Single(change => change.Stat == stat).Value.Tenths;

        /// <summary>Atk 100·HP 1000 에 p% 를 곱하면 Atk 는 소수 1자리로 100 + p, 최대 HP 는 1000 + 10p 다. 0.1% 단위 값이 정수 안에서 그대로 맞는다.</summary>
        [Test]
        public void GlassSword_RaisesAtkAndCutsMaxHp()
        {
            var kit = WithRelic("relic_glass_sword", Player(hp: 1000, atk: 100));

            Assert.AreEqual(1000 + GlassTenths(StatType.Atk), kit.Unit(0).Stats[StatType.Atk].Tenths);
            Assert.AreEqual(1000 + GlassTenths(StatType.Hp), kit.Unit(0).MaxHp);
        }

        /// <summary>최대 HP 가 줄면 지금 HP 도 거기까지 잘린다(2-4).</summary>
        [Test]
        public void ClampHp_CutsToTheNewMaxHp()
        {
            var player = Player(hp: 1000);
            player.Modifiers = Book["relic_glass_sword"].RunModifiers(0).ToList();
            var limits = BattleDataFile.Config().StatLimits;

            var maxHp = (int)(1000 + GlassTenths(StatType.Hp));
            Assert.Less(maxHp, 1000);
            Assert.AreEqual(maxHp, RelicEffects.ClampHp(999, player, limits));
            Assert.AreEqual(maxHp - 1, RelicEffects.ClampHp(maxHp - 1, player, limits));
        }
    }
}
