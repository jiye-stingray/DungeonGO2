using System.IO;
using System.Linq;
using DungeonGO2.Battle;
using NUnit.Framework;
using static DungeonGO2.Tests.EditMode.Battle.BattleTestKit;

namespace DungeonGO2.Tests.EditMode.Battle
{
    /// <summary>표본 전투의 값은 Assets/Data/Battle 의 JSON 과 같아야 한다.</summary>
    public class BattleGoldenLogTests
    {
        [Test]
        public void SampleBattle_MatchesGoldenLog()
        {
            var setup = Sample(918273);
            setup.Player = Player(atk: 100, energy: new EnergyConfig(3, 2, 0, 1), skills: new[]
            {
                Skill(1, coefPercent: 130, id: "skill_smash"),
                Skill(2, coefPercent: 150, id: "skill_fireball"),
                Skill(3, TargetType.AllEnemies, id: "skill_cleave")
            });
            var kit = new BattleTestKit(setup, 5);
            while (kit.Step() != StepResult.Ended) { }

            Assert.AreEqual(File.ReadAllText(FindGoldenLog()), BattleLogText.Write(kit.Battle.State));

            var state = kit.Battle.State;
            CollectionAssert.AreEqual(new[] { 0, 1, 2, 3 }, ((RoundStartedPayload)state.Events.First().Payload).Queue);
            Assert.AreEqual(Result.Win, state.Result);
            Assert.AreEqual(EndReason.EnemiesDefeated, state.EndReason);
            Assert.AreEqual(10, state.Round);
            Assert.AreEqual(282, kit.Unit(0).CurrentHp);
        }

        [Test]
        public void FiveSlimes_Lose()
        {
            var setup = Sample(918273);
            for (var slot = 3; slot < 5; slot++) setup.Enemies.Add(Enemy(slot, hp: 300, atk: 40, spd: 8));
            var kit = new BattleTestKit(setup, 5);
            while (kit.Step() != StepResult.Ended) { }

            Assert.AreEqual(Result.Lose, kit.Battle.State.Result);
            Assert.AreEqual(EndReason.PlayerDied, kit.Battle.State.EndReason);
            Assert.AreEqual(7, kit.Battle.State.Round);
        }

        private static string FindGoldenLog()
        {
            for (var folder = new DirectoryInfo(Directory.GetCurrentDirectory()); folder != null; folder = folder.Parent)
            {
                var candidate = Path.Combine(folder.FullName, "Assets", "Tests", "EditMode", "Battle", "Golden", "seed-918273.txt");
                if (File.Exists(candidate))
                {
                    return candidate;
                }
            }

            throw new FileNotFoundException("seed-918273.txt");
        }
    }
}
