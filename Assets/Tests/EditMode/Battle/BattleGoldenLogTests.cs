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
            setup.Player = SamplePlayer();
            var kit = new BattleTestKit(setup, 5);
            while (kit.Step() != StepResult.Ended) { }

            Assert.AreEqual(File.ReadAllText(FindGoldenLog("seed-918273.txt")), BattleLogText.Write(kit.Battle.State));

            var state = kit.Battle.State;
            CollectionAssert.AreEqual(new[] { 0, 1, 2, 3 }, ((RoundStartedPayload)state.Events.First(e => e.Type == EventType.RoundStarted).Payload).Queue);
            Assert.AreEqual(Result.Win, state.Result);
            Assert.AreEqual(EndReason.EnemiesDefeated, state.EndReason);
            Assert.AreEqual(9, state.Round);
            Assert.AreEqual(402, kit.Unit(0).CurrentHp);
        }

        [Test]
        public void BossBattle_WithActions_MatchesGoldenLog()
        {
            // 일반, 베기, 일반, 일반, 일반, 베기
            var kit = PlayManual(BossBattle(), null, 2, null, null, null, 2);

            Assert.AreEqual(File.ReadAllText(FindGoldenLog("seed-918273-boss-actions.txt")),
                BattleLogText.Write(kit.Battle.State));

            var state = kit.Battle.State;
            Assert.AreEqual(Result.Win, state.Result);
            Assert.AreEqual(8, state.Round);
            Assert.AreEqual(182, kit.Unit(0).CurrentHp);
            CollectionAssert.AreEqual(
                Enumerable.Repeat(Chooser.Manual, 6).Concat(Enumerable.Repeat(Chooser.AutoBattle, 2)),
                kit.PlayerChoices().Select(choice => choice.ChosenBy.Value));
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

        private static string FindGoldenLog(string name)
        {
            for (var folder = new DirectoryInfo(Directory.GetCurrentDirectory()); folder != null; folder = folder.Parent)
            {
                var candidate = Path.Combine(folder.FullName, "Assets", "Tests", "EditMode", "Battle", "Golden", name);
                if (File.Exists(candidate))
                {
                    return candidate;
                }
            }

            throw new FileNotFoundException(name);
        }
    }
}
