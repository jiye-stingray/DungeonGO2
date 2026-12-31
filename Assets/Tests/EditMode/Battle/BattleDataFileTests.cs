using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using DungeonGO2.Battle;
using NUnit.Framework;
using static DungeonGO2.Tests.EditMode.Battle.BattleTestKit;

namespace DungeonGO2.Tests.EditMode.Battle
{
    /// <summary>테스트에 적은 상한·하한과 판의 스탯, 보정, 초기 에너지가 데이터 파일과 같은지 본다.</summary>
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

        [TestCase("boss-battle.json")]
        [TestCase("target-battle.json")]
        [TestCase("stat-battle.json")]
        public void Battle_MatchesTheDataFile(string name)
        {
            var setup = name == "boss-battle.json" ? BossBattle() : name == "target-battle.json" ? TargetBattle() : StatBattle();
            var units = new[] { setup.Player }.Concat(setup.Enemies).ToList();
            var file = Read(name);

            var stats = Regex.Matches(file, "\"stats\": \\{([^}]*)\\}").Cast<Match>().Select(block => string.Join(" ",
                Regex.Matches(block.Groups[1].Value, "\"(\\w+)\": (-?[0-9.]+)").Cast<Match>().Select(stat => stat.Groups[1].Value + "=" + stat.Groups[2].Value)));
            CollectionAssert.AreEqual(units.Select(unit => string.Join(" ", StatTypes.All.Select(stat => Key(stat) + "=" + unit.BaseStats[stat]))), stats);

            var modifiers = Regex.Matches(file, "\"stat\": \"(\\w+)\", \"kind\": \"(\\w+)\", \"value\": (-?[0-9.]+), \"source\": \"(\\w+)\"").Cast<Match>()
                .Select(modifier => string.Join(" ", modifier.Groups.Cast<Group>().Skip(1).Select(group => group.Value)));
            CollectionAssert.AreEqual(units.SelectMany(unit => unit.Modifiers).Select(modifier =>
                modifier.Stat + " " + modifier.Kind + " " + modifier.Value + " " + modifier.Source.Kind), modifiers);

            CollectionAssert.AreEqual(units.Where(unit => unit.InitialEnergy != null).Select(unit => unit.InitialEnergy.ToString()),
                Regex.Matches(file, "\"initialEnergy\": ([0-9]+)").Cast<Match>().Select(energy => energy.Groups[1].Value));
        }
    }
}
