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
        public void TargetBattle_WithTaps_MatchesGoldenLog()
        {
            // 3 탭 일반, 일반, 처형, 2 탭 화살, 일반, 1 탭 일반, 처형
            var kit = PlayTaps(TargetBattle(),
                (new[] { 3 }, null), (new int[0], null), (new int[0], 1), (new[] { 2 }, 0),
                (new int[0], null), (new[] { 1 }, null), (new int[0], 1));

            Assert.AreEqual(File.ReadAllText(FindGoldenLog("seed-918273-target-actions.txt")),
                BattleLogText.Write(kit.Battle.State));

            var state = kit.Battle.State;
            Assert.AreEqual(Result.Win, state.Result);
            Assert.AreEqual(7, state.Round);
            Assert.AreEqual(520, kit.Unit(0).CurrentHp);
            Assert.AreEqual(95, state.Events.Count);
        }

        [Test]
        public void StatBattle_WithActions_MatchesGoldenLog()
        {
            // 일반, 베기, 일반, 베기
            var kit = PlayManual(StatBattle(), null, 2, null, 2);

            Assert.AreEqual(File.ReadAllText(FindGoldenLog("seed-918273-stat-actions.txt")),
                BattleLogText.Write(kit.Battle.State));

            var state = kit.Battle.State;
            Assert.AreEqual(Result.Win, state.Result);
            Assert.AreEqual(7, state.Round);
            Assert.AreEqual(277, kit.Unit(0).CurrentHp);
            Assert.AreEqual(118, state.Events.Count);
        }

        [Test]
        public void StatBattle_Auto_Wins()
        {
            var kit = new BattleTestKit(StatBattle(), 5);
            while (kit.Step() != StepResult.Ended) { }

            Assert.AreEqual(Result.Win, kit.Battle.State.Result);
            Assert.AreEqual(9, kit.Battle.State.Round);
            Assert.AreEqual(171, kit.Unit(0).CurrentHp);
        }

        [Test]
        public void WriteStats_ListsEveryStat()
        {
            var kit = new BattleTestKit(StatBattle(), 5);

            var lines = BattleLogText.WriteStats(kit.Unit(0)).TrimEnd('\n').Split('\n');

            CollectionAssert.AreEqual(StatTypes.All.Select(stat => stat.ToString()), lines.Select(line => line.Split(' ')[2]));
            Assert.AreEqual("stat 0 Atk final=195 base=100 flat=Equipment:30,Pet:20 percent=Equipment:10,Run:20", lines[1]);
            Assert.AreEqual("stat 0 Accuracy final=100 base=100", lines[7]);
            Assert.AreEqual(StatTypes.All.Count, BattleLogText.WriteStats(kit.Unit(1)).Split('\n').Count(line => line.StartsWith("stat 1 ")));
        }

        [Test]
        public void TargetBattle_Auto_Wins()
        {
            var kit = new BattleTestKit(TargetBattle(), 5);
            while (kit.Step() != StepResult.Ended) { }

            Assert.AreEqual(Result.Win, kit.Battle.State.Result);
            Assert.AreEqual(8, kit.Battle.State.Round);
            Assert.AreEqual(243, kit.Unit(0).CurrentHp);
        }

        [Test]
        public void BossBattle_TapThenCleave_Loses()
        {
            var kit = PlayTaps(BossBattle(), (new[] { 3 }, null), (new int[0], 2));

            Assert.AreEqual(Result.Lose, kit.Battle.State.Result);
            Assert.AreEqual(8, kit.Battle.State.Round);
        }

        [Test]
        public void TwoTaps_MoveFocusInOrder()
        {
            var kit = PlayTaps(TargetBattle(), (new[] { 3, 2 }, null));

            var taps = kit.Battle.State.Events.Select(e => e.Payload).OfType<FocusChangedPayload>()
                .Where(change => change.Reason == FocusSource.PlayerTap)
                .Select(change => change.FromUnitId + ">" + change.ToUnitId);
            CollectionAssert.AreEqual(new[] { "1>3", "3>2" }, taps);
            CollectionAssert.AreEqual(new[] { 2 }, kit.PlayerChoices()[0].TargetIds);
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

        private static string FindGoldenLog(string name) => FindAsset("Tests", "EditMode", "Battle", "Golden", name);

        internal static string FindAsset(params string[] path)
        {
            for (var folder = new DirectoryInfo(Directory.GetCurrentDirectory()); folder != null; folder = folder.Parent)
            {
                var candidate = Path.Combine(new[] { folder.FullName, "Assets" }.Concat(path).ToArray());
                if (File.Exists(candidate))
                {
                    return candidate;
                }
            }

            throw new FileNotFoundException(string.Join("/", path));
        }
    }
}
