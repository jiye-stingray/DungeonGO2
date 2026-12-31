using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using DungeonGO2.Battle;
using NUnit.Framework;
using static DungeonGO2.Tests.EditMode.Battle.BattleTestKit;

namespace DungeonGO2.Tests.EditMode.Battle
{
    /// <summary>테스트에 적은 상한·하한과 판의 값이 데이터 파일과 같은지 본다.</summary>
    public class BattleDataFileTests
    {
        private static string Read(string name) => File.ReadAllText(BattleGoldenLogTests.FindAsset("Data", "Battle", name));

        private static string Key(StatType stat) => stat.ToString().Substring(0, 1).ToLowerInvariant() + stat.ToString().Substring(1);

        [Test]
        public void Limits_MatchTheConfigFile()
        {
            var ranges = Regex.Matches(Read("battle-config.json"), "\"(\\w+)\": \\{ \"min\": (-?[0-9.]+), \"max\": (null|[0-9.]+) \\}").Cast<Match>()
                .Select(range => range.Groups[1].Value + " " + range.Groups[2].Value + " " + range.Groups[3].Value.Replace("null", int.MaxValue.ToString()));

            CollectionAssert.AreEqual(StatTypes.All.Select(stat => Key(stat) + " " + Limits()[stat].Min + " " + Limits()[stat].Max), ranges);
        }

        [Test]
        public void Damage_MatchesTheConfigFile()
        {
            var damage = SampleBattle().Config.Damage;

            StringAssert.Contains($"\"damage\": {{ \"defenseConstant\": {damage.DefenseConstant}, \"minDamage\": {damage.MinDamage}, \"variancePercent\": {damage.VariancePercent} }}", Read("battle-config.json"));
        }

        [TestCase("sample-battle.json")]
        [TestCase("boss-battle.json")]
        [TestCase("target-battle.json")]
        [TestCase("stat-battle.json")]
        [TestCase("damage-battle.json")]
        public void Battle_MatchesTheDataFile(string name)
        {
            var setup = Setups[name]();
            var file = Read(name);

            Assert.AreEqual(setup.BattleId, First(file, "\"battleId\": \"(\\w+)\""));
            // 유닛의 sourceId 만 글자다. 보정의 sourceId 는 수라 유닛을 가르지 않는다.
            var units = Regex.Split(file, "(?=\"sourceId\": \")").Skip(1);
            CollectionAssert.AreEqual(new[] { setup.Player }.Concat(setup.Enemies).Select(Text), units.Select(Text));
        }

        private static readonly Dictionary<string, Func<BattleSetup>> Setups = new Dictionary<string, Func<BattleSetup>>
        {
            { "sample-battle.json", SampleBattle },
            { "boss-battle.json", BossBattle },
            { "target-battle.json", TargetBattle },
            { "stat-battle.json", StatBattle },
            { "damage-battle.json", DamageBattle }
        };

        /// <summary>유닛 하나를 데이터 파일에 적힌 모든 값으로.</summary>
        private static string Text(UnitSetup unit)
        {
            var isPlayer = unit.UnitType == UnitType.Player;
            return Lines(unit.SourceId, isPlayer ? "" : unit.UnitType.ToString(), isPlayer ? "" : unit.SlotIndex.ToString(), unit.InitialEnergy.ToString(), unit.InitialShield == 0 ? "" : unit.InitialShield.ToString(),
                StatTypes.All.Select(stat => Key(stat) + " " + unit.BaseStats[stat]),
                unit.Modifiers.Select(modifier => modifier.Stat + " " + modifier.Kind + " " + modifier.Value + " " + modifier.Source.Kind + " " + modifier.Source.Id),
                unit.Skills.Select(skill => skill.Id + " " + skill.Cost + " " + skill.TargetType + " " + skill.Effect + " " + skill.CoefPercent));
        }

        /// <summary>파일에서 유닛 하나에 해당하는 부분을 같은 모습으로.</summary>
        private static string Text(string unit)
        {
            return Lines(First(unit, "\"sourceId\": \"(\\w+)\""), First(unit, "\"unitType\": \"(\\w+)\""), First(unit, "\"slotIndex\": ([0-9]+)"), First(unit, "\"initialEnergy\": ([0-9]+)"), First(unit, "\"initialShield\": ([0-9]+)"),
                All(First(unit, "\"stats\": \\{([^}]*)\\}"), "\"(\\w+)\": (-?[0-9.]+)"),
                All(unit, "\"stat\": \"(\\w+)\", \"kind\": \"(\\w+)\", \"value\": (-?[0-9.]+), \"source\": \"(\\w+)\", \"sourceId\": ([0-9]+)"),
                All(unit, "\"id\": \"(\\w+)\", \"cost\": ([0-9]+), \"targetType\": \"(\\w+)\", \"effect\": \"(\\w+)\", \"coefPercent\": ([0-9]+)"));
        }

        private static string Lines(string sourceId, string unitType, string slot, string energy, string shield, params IEnumerable<string>[] lists)
        {
            return sourceId + " type=" + unitType + " slot=" + slot + " energy=" + energy + " shield=" + shield + "\n" + string.Join("\n", lists.Select(list => string.Join("\n", list)));
        }

        /// <summary>첫 번째로 맞는 값. 없으면 빈 글이다.</summary>
        private static string First(string text, string pattern) => Regex.Match(text, pattern).Groups[1].Value;

        private static IEnumerable<string> All(string text, string pattern)
        {
            return Regex.Matches(text, pattern).Cast<Match>().Select(match => string.Join(" ", match.Groups.Cast<Group>().Skip(1).Select(group => group.Value)));
        }
    }
}
