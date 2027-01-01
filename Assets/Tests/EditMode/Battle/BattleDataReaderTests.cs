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
