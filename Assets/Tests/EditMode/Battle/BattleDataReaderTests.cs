using System;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using DungeonGO2.Battle.Data;
using NUnit.Framework;

namespace DungeonGO2.Tests.EditMode.Battle
{
    /// <summary>판 JSON 읽기가 터미널 도구와 같은 숫자를 받는지 본다.</summary>
    public class BattleDataReaderTests
    {
        [TestCase("5", 50)]
        [TestCase("5.5", 55)]
        [TestCase("5.50", 55)]
        [TestCase("12.0", 120)]
        [TestCase("-0.5", -5)]
        [TestCase("-12.50", -125)]
        public void Number_ReadsOneDecimalPlace(string text, long tenths)
        {
            Assert.AreEqual(tenths, BattleDataReader.Number(text).Tenths);
        }

        [TestCase("2.55")]
        [TestCase("1.")]
        [TestCase("1.2.3")]
        public void Number_RejectsMoreThanOneDecimalPlace(string text)
        {
            Assert.Throws<ArgumentException>(() => BattleDataReader.Number(text));
        }

        [Test]
        public void Policy_ReadsEnergyUseAndHealFirst()
        {
            var policy = BattleDataFile.Battle("sample-battle.json").AutoBattlePolicy;

            Assert.AreEqual(DungeonGO2.Battle.EnergyUse.SaveForHighestCost, policy.EnergyUse);
            Assert.IsTrue(policy.HealFirst);
        }

        [TestCase("\"energyUse\": \"SaveForHighestCost\", ", "energyUse")]
        [TestCase("\"healFirst\": true ", "healFirst")]
        [TestCase("\"healFirst\": true ", "healFirst", "\"healFirst\": \"true\" ")]
        public void Policy_WithoutAField_IsRejected(string field, string name, string replacement = "")
        {
            var config = Encoding.UTF8.GetString(BattleDataFile.Bytes("battle-config.json"));
            StringAssert.Contains(field, config);
            var broken = Encoding.UTF8.GetBytes(config.Replace(field, replacement).Replace(", }", " }"));
            var reader = new BattleDataReader(BattleDataFile.Bytes("skills.json"), BattleDataFile.Bytes("statuses.json"), broken);

            var exception = Assert.Catch<Exception>(() => reader.Battle(BattleDataFile.Bytes("sample-battle.json"), 1));
            StringAssert.Contains(name, exception.Message);
        }

        [Test]
        public void Skills_WithoutVfxKey_AreReadLikeTheCli()
        {
            const string skills = "[{\"id\":\"sweep\",\"name\":\"sweep\",\"kind\":\"Active\",\"trigger\":\"OnSelect\",\"cost\":1," +
                "\"targetType\":\"AllEnemies\",\"effects\":[{\"type\":\"Damage\",\"coefPercent\":100}]}]";
            var reader = new BattleDataReader(Encoding.UTF8.GetBytes(skills), BattleDataFile.Bytes("statuses.json"), BattleDataFile.Bytes("battle-config.json"));

            var skill = reader.Skills.Single();
            Assert.AreEqual("sweep", skill.Id);
            Assert.IsNull(skill.VfxKey);
        }

        [Test]
        public void Battle_ReadsTrailingZerosLikeTheCli()
        {
            var battle = Encoding.UTF8.GetString(BattleDataFile.Bytes("stat-battle.json"));
            var changed = new Regex("\"critRate\": 5,").Replace(battle, "\"critRate\": 5.50,", 1);
            Assert.AreNotEqual(battle, changed);
            var reader = new BattleDataReader(BattleDataFile.Bytes("skills.json"), BattleDataFile.Bytes("statuses.json"), BattleDataFile.Bytes("battle-config.json"));

            var setup = reader.Battle(Encoding.UTF8.GetBytes(changed), 1);

            Assert.AreEqual(55, setup.Player.BaseStats[DungeonGO2.Battle.StatType.CritRate].Tenths);
        }

        private const string ExtraSkills = "[{\"id\":\"extra_poke\",\"name\":\"poke\",\"kind\":\"Active\",\"trigger\":\"OnSelect\",\"cost\":1," +
            "\"targetType\":\"SingleEnemy\",\"effects\":[{\"type\":\"ApplyStatus\",\"statusId\":\"status_poison\",\"chance\":100,\"stacks\":1}]}]";

        private static BattleDataReader Files(string[] skills, string[] statuses) =>
            new BattleDataReader(
                skills.Select(name => name == null ? Encoding.UTF8.GetBytes(ExtraSkills) : BattleDataFile.Bytes(name)).ToList(),
                statuses.Select(BattleDataFile.Bytes).ToList(),
                BattleDataFile.Bytes("battle-config.json"));

        [Test]
        public void SkillFiles_AreReadTogetherInFileOrder_AndShareTheStatuses()
        {
            var reader = Files(new[] { "skills.json", null }, new[] { "statuses.json" });

            var one = new BattleDataReader(BattleDataFile.Bytes("skills.json"), BattleDataFile.Bytes("statuses.json"), BattleDataFile.Bytes("battle-config.json"));
            CollectionAssert.AreEqual(one.Skills.Select(skill => skill.Id).Concat(new[] { "extra_poke" }), reader.Skills.Select(skill => skill.Id));
            var grant = ((DungeonGO2.Battle.ApplyStatusEffect)reader.Skills.Last().Effects.Single()).Grant;
            Assert.AreSame(reader.Statuses["status_poison"], grant.Status);
        }

        [Test]
        public void SkillFiles_WithTheSameSkillId_AreRejected()
        {
            var exception = Assert.Catch<ArgumentException>(() => Files(new[] { "skills.json", "skills.json" }, new[] { "statuses.json" }));
            StringAssert.Contains("skill skill_smash is defined twice", exception.Message);
        }

        [Test]
        public void StatusFiles_WithTheSameStatusId_AreRejected()
        {
            var exception = Assert.Catch<ArgumentException>(() => Files(new[] { "skills.json" }, new[] { "statuses.json", "statuses.json" }));
            StringAssert.Contains("status status_burn is defined twice", exception.Message);
        }

        [TestCase("{}")]
        [TestCase("null")]
        [TestCase("42")]
        public void SkillAndStatusFiles_ThatAreNotLists_AreRejected(string text)
        {
            var broken = Encoding.UTF8.GetBytes(text);
            var skills = Assert.Catch<ArgumentException>(() => new BattleDataReader(new[] { BattleDataFile.Bytes("skills.json"), broken }, new[] { BattleDataFile.Bytes("statuses.json") },
                BattleDataFile.Bytes("battle-config.json")));
            StringAssert.Contains("skills must be a list", skills.Message);
            var statuses = Assert.Catch<ArgumentException>(() => new BattleDataReader(new[] { BattleDataFile.Bytes("skills.json") }, new[] { BattleDataFile.Bytes("statuses.json"), broken },
                BattleDataFile.Bytes("battle-config.json")));
            StringAssert.Contains("statuses must be a list", statuses.Message);
        }

        [TestCase("\"id\": \"status_burn\", \"id\": \"status_x\", ", "statuses has id twice")]
        [TestCase("\"id\": \"status_burn\", \"failChance\": 10, ", "failChance is not supported yet")]
        [TestCase("\"id\": \"status_burn\", \"icon\": \"x\", ", "statuses has an unknown field: icon")]
        public void Statuses_AreRejectedLikeTheCli(string field, string word)
        {
            var statuses = Encoding.UTF8.GetString(BattleDataFile.Bytes("statuses.json"));
            var changed = new Regex("\"id\": \"status_burn\",\\s*").Replace(statuses, field, 1);
            Assert.AreNotEqual(statuses, changed, "the status file changed, fix this test");
            var exception = Assert.Catch<ArgumentException>(() =>
                new BattleDataReader(BattleDataFile.Bytes("skills.json"), Encoding.UTF8.GetBytes(changed), BattleDataFile.Bytes("battle-config.json")));
            StringAssert.Contains(word, exception.Message);
        }

        [Test]
        public void Statuses_WithRemovedByValues_AreRejectedLikeTheCli()
        {
            var statuses = Encoding.UTF8.GetString(BattleDataFile.Bytes("statuses.json"));
            var changed = new Regex("\"removedBy\": \\[\\]").Replace(statuses, "\"removedBy\": [ \"Cleanse\" ]", 1);
            Assert.AreNotEqual(statuses, changed, "the status file changed, fix this test");
            var exception = Assert.Catch<ArgumentException>(() =>
                new BattleDataReader(BattleDataFile.Bytes("skills.json"), Encoding.UTF8.GetBytes(changed), BattleDataFile.Bytes("battle-config.json")));
            StringAssert.Contains("a removedBy with values is not supported yet", exception.Message);
        }

        [Test]
        public void Files_WithAUtf8Bom_AreReadLikeTheCli()
        {
            var bom = new byte[] { 0xEF, 0xBB, 0xBF };
            var reader = new BattleDataReader(new[] { BattleDataFile.Bytes("skills.json"), bom.Concat(Encoding.UTF8.GetBytes(ExtraSkills)).ToArray() },
                new[] { bom.Concat(BattleDataFile.Bytes("statuses.json")).ToArray() }, BattleDataFile.Bytes("battle-config.json"));

            Assert.AreEqual("extra_poke", reader.Skills.Last().Id);
        }

        [Test]
        public void Skills_CannotBeChangedFromOutside()
        {
            var reader = new BattleDataReader(BattleDataFile.Bytes("skills.json"), BattleDataFile.Bytes("statuses.json"), BattleDataFile.Bytes("battle-config.json"));
            Assert.IsNotInstanceOf<System.Collections.ICollection>(reader.Skills);
            Assert.IsNotInstanceOf<System.Collections.Generic.ICollection<DungeonGO2.Battle.SkillDef>>(reader.Skills);
            CollectionAssert.IsNotEmpty(reader.Skills);
        }
    }
}
