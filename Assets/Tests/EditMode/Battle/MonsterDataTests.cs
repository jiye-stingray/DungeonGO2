using System;
using System.Linq;
using System.Text.RegularExpressions;
using DungeonGO2.Battle;
using DungeonGO2.Battle.Monsters;
using NUnit.Framework;
using static DungeonGO2.Tests.EditMode.Battle.MonsterRelicData;

namespace DungeonGO2.Tests.EditMode.Battle
{
    /// <summary>기획서 12 의 몬스터·패턴·구성·특성 데이터가 기획서의 표와 같고, 잘못된 파일은 읽을 때 거절한다.</summary>
    public sealed class MonsterDataTests
    {
        private static MonsterBook Book => MonsterRelicData.Book;

        private static string Stats(MonsterDef monster) =>
            string.Join("/", new[] { StatType.Hp, StatType.Atk, StatType.Def, StatType.Spd }.Select(stat => monster.BaseStats[stat].ToString()));

        [Test]
        public void Monsters_AreTheSixOfTheDesign()
        {
            var rows = Book.Monsters.Select(monster => monster.Id + " " + monster.Name + " " + monster.UnitType + " " + Stats(monster) + " " +
                string.Join(",", monster.Skills.Select(skill => skill.Id)) + " " + (monster.Pattern?.Id ?? "-") + " " + monster.SpriteKey);

            CollectionAssert.AreEqual(new[]
            {
                "mon_slime_01 슬라임 Normal 300/40/20/8  - swampy",
                "mon_goblin 고블린 Normal 220/45/10/12  - goblin",
                "mon_skeleton 해골 Normal 240/40/60/7  - skelet",
                "mon_masked_orc 가면 오크 Normal 280/35/20/9 passive_toxic_touch - masked_orc",
                "mon_orc_warrior 오크 전사 Elite 700/55/30/9 skill_orc_swing pattern_orc_warrior orc_warrior",
                "mon_slime_king 슬라임 킹 Boss 900/50/30/9 skill_king_slam,skill_king_roar pattern_slime_king big_zombie"
            }, rows);
        }

        [Test]
        public void MonsterSkills_AreTheValuesOfTheDesign()
        {
            var swing = Book.Monster("mon_orc_warrior").Skills.Single();
            Assert.AreEqual(2, swing.Cost);
            Assert.AreEqual(160, ((DamageEffect)swing.Effects.Single()).CoefPercent.Whole);

            var king = Book.Monster("mon_slime_king");
            Assert.AreEqual(0, king.InitialEnergy);
            Assert.AreEqual(1, king.BaseStats[StatType.EnergyGainPerBasic].Whole);
            var slam = king.Skills[0];
            var roar = king.Skills[1];
            Assert.AreEqual(new[] { 2, 2 }, new[] { slam.Cost, roar.Cost });
            Assert.AreEqual(200, ((DamageEffect)slam.Effects.Single()).CoefPercent.Whole);
            Assert.AreEqual(120, ((DamageEffect)roar.Effects[0]).CoefPercent.Whole);
            Assert.AreEqual("status_atk_down", ((ApplyStatusEffect)roar.Effects[1]).Grant.Status.Id);

            var toxic = Book.Monster("mon_masked_orc").Skills.Single();
            Assert.AreEqual(SkillTrigger.OnAfterAction, toxic.Trigger);
            Assert.AreEqual(30, toxic.Chance);
            Assert.AreEqual("status_poison", ((ApplyStatusEffect)toxic.Effects.Single()).Grant.Status.Id);
        }

        [Test]
        public void SlimeKingPattern_IsTheTableOfTheDesign()
        {
            var phases = Book.Monster("mon_slime_king").Pattern.Phases;

            CollectionAssert.AreEqual(new[] { 100, 50 }, phases.Select(phase => phase.HpBelowPercent));
            CollectionAssert.AreEqual(new[] { "basic", "basic", "skill_king_slam" }, phases[0].Actions);
            CollectionAssert.AreEqual(new[] { "skill_king_roar", "basic", "basic", "skill_king_slam", "basic", "basic" }, phases[1].Actions);
        }

        [Test]
        public void Encounters_AreTheTenOfTheDesign()
        {
            var rows = Book.Encounters.Select(encounter => encounter.TableId + " " + encounter.Node + " " + string.Join("+", encounter.MonsterIds) + " " +
                encounter.Depths.Min + "~" + encounter.Depths.Max + " w" + encounter.Weight);

            CollectionAssert.AreEqual(new[]
            {
                "enc_chapter_1 Battle mon_slime_01+mon_slime_01 0~4 w10",
                "enc_chapter_1 Battle mon_goblin+mon_goblin 0~7 w10",
                "enc_chapter_1 Battle mon_slime_01+mon_goblin 0~7 w10",
                "enc_chapter_1 Battle mon_skeleton+mon_slime_01 3~13 w10",
                "enc_chapter_1 Battle mon_masked_orc+mon_masked_orc 3~13 w10",
                "enc_chapter_1 Battle mon_skeleton+mon_goblin+mon_goblin 6~13 w10",
                "enc_chapter_1 Battle mon_slime_01+mon_slime_01+mon_slime_01+mon_slime_01+mon_slime_01 8~13 w10",
                "enc_chapter_1 Elite mon_orc_warrior 4~13 w10",
                "enc_chapter_1 Elite mon_orc_warrior+mon_goblin 8~13 w10",
                "enc_chapter_1 Boss mon_slime_king+mon_slime_01+mon_slime_01 14~14 w10"
            }, rows);
        }

        /// <summary>11 규칙 1 에서 나오는 진행도를 표의 선언과 따로 적는다. 전투 0~13, 엘리트 4~13, 보스 14.</summary>
        [Test]
        public void EveryDepthOfChapterOne_HasAnEncounter()
        {
            foreach (var depth in Enumerable.Range(0, 14)) Assert.IsNotEmpty(Book.Candidates("enc_chapter_1", EncounterNode.Battle, depth), "Battle " + depth);
            foreach (var depth in Enumerable.Range(4, 10)) Assert.IsNotEmpty(Book.Candidates("enc_chapter_1", EncounterNode.Elite, depth), "Elite " + depth);
            Assert.IsNotEmpty(Book.Candidates("enc_chapter_1", EncounterNode.Boss, 14));
        }

        [Test]
        public void Traits_AreTheFourOfTheDesign()
        {
            var rows = Book.Traits.Traits.Select(trait => trait.Id + " " + trait.Name + " " +
                string.Join(",", trait.StatChanges.Select(pair => pair.Key + ":" + pair.Value)) + " " + (trait.Passive?.Id ?? "-"));

            CollectionAssert.AreEqual(new[]
            {
                "trait_tough 단단한 Def:40 -",
                "trait_swift 재빠른 Spd:5,Dodge:10 -",
                "trait_venomous 독을 품은  passive_trait_venomous",
                "trait_enraged 성난  passive_trait_enraged"
            }, rows);
            Assert.AreEqual(3, Book.Traits.FirstStageChallenge);

            var venom = Book.Traits["trait_venomous"].Passive;
            Assert.AreEqual(SkillTrigger.OnAfterAction, venom.Trigger);
            Assert.AreEqual(50, venom.Chance);
            Assert.AreEqual(1, ((ApplyStatusEffect)venom.Effects.Single()).Grant.Stacks);
            var rage = Book.Traits["trait_enraged"].Passive;
            Assert.AreEqual(SkillTrigger.OnHpBelow, rage.Trigger);
            Assert.AreEqual(50, rage.TriggerParam);
            var change = ((StatModEffect)rage.Effects.Single()).Grant.Status.StatModifier;
            Assert.AreEqual((StatType.Atk, ModifierKind.Percent, 40), (change.Stat, change.Kind, change.Value.Whole));
        }

        /// <summary>12 규칙 5-2: 프로토타입에서는 보스도 면역이 없다.</summary>
        [Test]
        public void NoMonster_IsImmuneYet()
        {
            Assert.IsTrue(Book.Monsters.All(monster => monster.ImmuneCategories.Count == 0));
        }

        /// <summary>12 규칙 6: 펫 그림은 적으로 쓰지 않고, 보스는 큰 그림이며, 같은 그림을 두 몬스터가 쓰지 않는다.</summary>
        [Test]
        public void Sprites_DoNotUsePetsAndBossIsBig()
        {
            var petSprites = BattleDataFile.Pets.Values.Select(pet => pet.SpriteKey).ToArray();
            CollectionAssert.IsEmpty(Book.Monsters.Select(monster => monster.SpriteKey).Intersect(petSprites));
            Assert.AreEqual(Book.Monsters.Count, Book.Monsters.Select(monster => monster.SpriteKey).Distinct().Count());
            // 0x72 타일셋의 큰 몬스터(32×36).
            CollectionAssert.Contains(new[] { "big_zombie", "big_demon", "ogre" }, Book.Monster("mon_slime_king").SpriteKey);
        }

        /// <summary>12 규칙 1-3: 일반 몬스터의 개성은 패시브 하나 또는 스탯이다. 패시브가 있는 일반 몬스터는 슬라임과 같은 스탯에서 하나만 다르지 않아도 되지만 패시브는 하나다.</summary>
        [Test]
        public void NormalMonsters_HaveAtMostOnePassive()
        {
            Assert.IsTrue(Book.Monsters.Where(monster => monster.UnitType == UnitType.Normal).All(monster => monster.Skills.Count <= 1));
        }

        private static void Rejects(string file, Func<string, string> change, string message)
        {
            var error = Assert.Throws<ArgumentException>(() => MonsterRelicData.ReadBook(file, change));
            StringAssert.Contains(message, error.Message);
        }

        [Test]
        public void UnknownFields_AreRejected()
        {
            Rejects("monsters.json", text => Once(text, "\"spriteKey\"", "\"sprite\""), "unknown field: sprite");
            Rejects("patterns.json", text => Once(text, "\"actions\"", "\"steps\""), "unknown field: steps");
            Rejects("encounters.json", text => Once(text, "\"weight\"", "\"chance\""), "unknown field: chance");
            Rejects("encounters.json", text => Once(text, "\"depthHpPercent\"", "\"hpPercent\""), "unknown field: hpPercent");
            Rejects("elite-traits.json", text => Once(text, "\"passiveId\"", "\"skillId\""), "unknown field: skillId");
        }

        [Test]
        public void UnknownReferences_AreRejected()
        {
            Rejects("monsters.json", text => Once(text, "\"passive_toxic_touch\"", "\"passive_nothing\""), "unknown skill: passive_nothing");
            Rejects("monsters.json", text => Once(text, "\"pattern_slime_king\"", "\"pattern_nothing\""), "unknown pattern: pattern_nothing");
            Rejects("encounters.json", text => Once(text, "\"mon_goblin\"", "\"mon_nothing\""), "unknown monster mon_nothing");
            Rejects("encounters.json", text => Once(text, "\"tableId\": \"enc_chapter_1\"", "\"tableId\": \"enc_nothing\""), "unknown table enc_nothing");
            Rejects("elite-traits.json", text => Once(text, "\"passive_trait_venomous\"", "\"passive_nothing\""), "unknown skill: passive_nothing");
        }

        [Test]
        public void DuplicateIds_AreRejected()
        {
            Rejects("monsters.json", text => Once(text, "\"mon_goblin\"", "\"mon_slime_01\""), "monster mon_slime_01 is defined twice");
            Rejects("patterns.json", text => Once(text, "\"pattern_orc_warrior\"", "\"pattern_slime_king\""), "pattern pattern_slime_king is defined twice");
            Rejects("encounters.json", text => Once(text, "\"enc_goblin_pair\"", "\"enc_slime_pair\""), "encounter enc_slime_pair is defined twice");
            Rejects("elite-traits.json", text => Once(text, "\"trait_swift\"", "\"trait_tough\""), "elite trait trait_tough is defined twice");
        }

        [Test]
        public void MonsterAgainstItsGrade_IsRejected()
        {
            Rejects("monsters.json", text => Once(text, "\"unitType\": \"Elite\"", "\"unitType\": \"Normal\""), "a Normal monster has no active skill");
            Rejects("monsters.json", text => Once(text, "\"patternId\": \"pattern_slime_king\"", "\"patternId\": null"), "a Boss monster needs a pattern");
            Rejects("monsters.json", text => Once(text, "\"hp\": 300", "\"hp\": 0"), "Hp must be 1 or more");
        }

        [Test]
        public void WrongEncounters_AreRejected()
        {
            Rejects("encounters.json", text => Once(text, "\"nodeType\": \"Elite\"", "\"nodeType\": \"Battle\""), "Battle cannot have Elite");
            Rejects("encounters.json", text => Once(text, "\"nodeType\": \"Elite\"", "\"nodeType\": \"Shop\""), "nodeType is not a EncounterNode: Shop");
            Rejects("encounters.json", text => Once(text, "\"weight\": 10", "\"weight\": 0"), "weight must be 1 or more");
            Rejects("encounters.json", text => Once(text, "\"maxDepth\": 4,", "\"maxDepth\": -1,"), "maxDepth is lower than minDepth");
            Rejects("encounters.json", text => Once(text, "\"mon_slime_01\",\n                \"mon_slime_01\",\n                \"mon_slime_01\"",
                "\"mon_slime_01\",\n                \"mon_slime_01\",\n                \"mon_slime_01\",\n                \"mon_slime_01\""), "has more than 5 monsters");
        }

        /// <summary>12 규칙 2-5: 맞는 구성이 없는 진행도는 데이터 오류다.</summary>
        [Test]
        public void DepthWithoutEncounter_IsRejected()
        {
            Rejects("encounters.json", text => Once(text, "\"Boss\": {\n                    \"minDepth\": 14", "\"Boss\": {\n                    \"minDepth\": 13"),
                "has no Boss encounter at depth 13");
            Rejects("encounters.json", text => Regex.Replace(text, "\"minDepth\": 4,\n            \"maxDepth\": 13", "\"minDepth\": 5,\n            \"maxDepth\": 13"),
                "has no Elite encounter at depth 4");
        }

        /// <summary>전투의 스탯 한도 밖이면 전투를 만들 때가 아니라 읽을 때 거절한다. 엘리트는 특성을 더한 값까지 본다.</summary>
        [Test]
        public void StatsOutsideTheLimits_AreRejected()
        {
            Rejects("monsters.json", text => Once(text, "\"critRate\": 0", "\"critRate\": 101"), "monster mon_slime_01 at depth 4: ");
            Rejects("monsters.json", text => Once(text, "\"atk\": 40", "\"atk\": 0"), "monster mon_slime_01 at depth 4: ");
            Rejects("elite-traits.json", text => Once(text, "\"dodge\": 10", "\"dodge\": 70"), "monster mon_orc_warrior at depth 13 with trait_swift: ");
        }

        /// <summary>에너지는 정수로 충전되므로 0.5 는 충전이 아니다. 그 패턴은 스킬 자리에서 영영 멈춘다.</summary>
        [Test]
        public void HalfAnEnergyGain_CannotPayThePattern()
        {
            Rejects("monsters.json", text => Once(text, "\"energyGainPerBasic\": 1", "\"energyGainPerBasic\": 0.5"), "can never pay for skill_orc_swing");
        }

        [Test]
        public void EmptyTablesOrEncounters_AreRejected()
        {
            Rejects("encounters.json", text => Regex.Replace(text, "\"encounters\": \\[.*\\]\\s*\\}\\s*$", "\"encounters\": []\n}", RegexOptions.Singleline),
                "monsters, tables and encounters must not be empty");
        }

        [Test]
        public void EncounterDepthsOutsideTheTable_AreRejected()
        {
            Rejects("encounters.json", text => Regex.Replace(text, "(\"id\": \"enc_orc_warrior\",.*?\"minDepth\": )4", "${1}3", RegexOptions.Singleline),
                "encounter enc_orc_warrior: depths 3~13 go outside Elite depths 4~13");
            Rejects("encounters.json", text => Regex.Replace(text, "\"maxDepth\": 14", "\"maxDepth\": 1000"), "maxDepth must be 999 or less");
        }

        /// <summary>특성이 에너지를 바꾸면 그 몬스터의 패턴을 낼 수 있는지가 달라진다.</summary>
        [Test]
        public void TraitChangingEnergy_IsRejected()
        {
            Rejects("elite-traits.json", text => Once(text, "\"spd\": 5", "\"energyMax\": -2"), "elite trait trait_swift: energy stats cannot change");
        }

        /// <summary>어느 몬스터도 쓰지 않는 패턴은 스킬 참조를 검사할 몬스터가 없다. 그런 패턴은 두지 않는다.</summary>
        [Test]
        public void UnusedPattern_IsRejected()
        {
            Rejects("patterns.json", text => Once(text, "[\n", "[\n    {\"id\": \"pattern_spare\", \"phases\": [{\"hpBelowPercent\": 100, \"actions\": [\"skill_nothing\"]}]},\n"),
                "pattern pattern_spare is not used by any monster");
        }

        /// <summary>배율을 곱한 스탯은 그 구성이 나오는 가장 깊은 진행도(챕터 1)까지 전투의 한도 안이어야 한다.</summary>
        [Test]
        public void ScalingPastTheStatRange_IsRejected()
        {
            Rejects("encounters.json", text => Once(text, "\"depthHpPercent\": 6", "\"depthHpPercent\": 2147483647"), "at depth 4");
        }

        [Test]
        public void WeightsPastTheLargestInt_AreRejected()
        {
            Rejects("encounters.json", text => Regex.Replace(text, "\"weight\": 10", "\"weight\": 1000000000"), "the weights add up past");
        }

        [Test]
        public void WrongPatternsAndTraits_AreRejected()
        {
            Rejects("patterns.json", text => Once(text, "\"hpBelowPercent\": 50", "\"hpBelowPercent\": 100"), "must get lower");
            Rejects("patterns.json", text => Once(text, "\"skill_orc_swing\"", "\"skill_king_slam\""), "names skill_king_slam, not one of its active skills");
            Rejects("elite-traits.json", text => Once(text, "\"passiveId\": null", "\"passiveId\": \"passive_trait_enraged\""), "give statChanges or one passive, not both");
            Rejects("elite-traits.json", text => Once(text, "\"spd\": 5", "\"speed\": 5"), "statChanges has an unknown stat: speed");
        }
    }
}
