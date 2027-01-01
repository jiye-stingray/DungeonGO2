using System.IO;
using System.Linq;
using DungeonGO2.Battle;
using NUnit.Framework;
using static DungeonGO2.Tests.EditMode.Battle.BattleTestKit;

namespace DungeonGO2.Tests.EditMode.Battle
{
    /// <summary>데이터 파일의 판을 같은 입력으로 돌리면 규칙만 보고 따로 짠 계산기의 로그와 같다.</summary>
    public class BattleGoldenLogTests
    {
        [Test]
        public void SampleBattle_MatchesGoldenLog()
        {
            var kit = new BattleTestKit(SampleBattle());
            while (kit.Step() != StepResult.Ended) { }

            Assert.AreEqual(File.ReadAllText(FindGoldenLog("seed-918273.txt")), BattleLogText.Write(kit.Battle.State));

            var state = kit.Battle.State;
            CollectionAssert.AreEqual(new[] { 0, 1, 2, 3 }, ((RoundStartedPayload)state.Events.First(e => e.Type == EventType.RoundStarted).Payload).Queue);
            Assert.AreEqual(Result.Win, state.Result);
            Assert.AreEqual(EndReason.EnemiesDefeated, state.EndReason);
            Assert.AreEqual(9, state.Round);
            Assert.AreEqual(554, kit.Unit(0).CurrentHp);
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
            Assert.AreEqual(11, state.Round);
            Assert.AreEqual(293, kit.Unit(0).CurrentHp);
            CollectionAssert.AreEqual(
                Enumerable.Repeat(Chooser.Manual, 6).Concat(Enumerable.Repeat(Chooser.AutoBattle, 5)),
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
            Assert.AreEqual(10, state.Round);
            Assert.AreEqual(598, kit.Unit(0).CurrentHp);
            Assert.AreEqual(138, state.Events.Count);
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
            Assert.AreEqual(937, kit.Unit(0).CurrentHp);
            Assert.AreEqual(118, state.Events.Count);
        }

        [Test]
        public void StatBattle_Auto_Wins()
        {
            var kit = new BattleTestKit(StatBattle());
            while (kit.Step() != StepResult.Ended) { }

            Assert.AreEqual(Result.Win, kit.Battle.State.Result);
            Assert.AreEqual(7, kit.Battle.State.Round);
            Assert.AreEqual(937, kit.Unit(0).CurrentHp);
        }

        [Test]
        public void DamageBattle_WithActions_MatchesGoldenLog()
        {
            // 화염구, 일반, 강타, 일반, 일반, 화염구
            var kit = PlayManual(DamageBattle(), 1, null, 0, null, null, 1);

            Assert.AreEqual(File.ReadAllText(FindGoldenLog("seed-918273-damage-actions.txt")),
                BattleLogText.Write(kit.Battle.State));

            var state = kit.Battle.State;
            Assert.AreEqual(Result.Win, state.Result);
            Assert.AreEqual(13, state.Round);
            Assert.AreEqual(548, kit.Unit(0).CurrentHp);
            Assert.AreEqual(198, state.Events.Count);
            foreach (var type in new[] { EventType.Miss, EventType.ShieldBroken }) Assert.IsTrue(state.Events.Any(e => e.Type == type), type.ToString());
        }

        [Test]
        public void SkillBattle_WithActions_MatchesGoldenLog()
        {
            // 3 탭 일반, 화염구, 회복, 일반 넷, 베기, 일반, 강타. 끝까지 직접 골라 패시브 시점이 모두 나온다. 스킬 번호는 출처 순서다.
            var kit = PlayTaps(SkillBattle(), (new[] { 3 }, null), (new int[0], 2), (new int[0], 5),
                (new int[0], null), (new int[0], null), (new int[0], null), (new int[0], null), (new int[0], 6), (new int[0], null), (new int[0], 0));

            Assert.AreEqual(File.ReadAllText(FindGoldenLog("seed-918273-skill-actions.txt")),
                BattleLogText.Write(kit.Battle.State));

            var state = kit.Battle.State;
            Assert.AreEqual(Result.Win, state.Result);
            Assert.AreEqual(10, state.Round);
            Assert.AreEqual(283, kit.Unit(0).CurrentHp);
            Assert.AreEqual(255, state.Events.Count);
            Assert.AreEqual(45, state.Events.Select(e => e.Payload).OfType<StatChangedPayload>().Where(change => change.Stat == StatType.SkillDmg).Max(change => change.After.Whole));
            var fired = state.Events.Select(e => e.Payload).OfType<PassiveTriggeredPayload>().GroupBy(passive => passive.Trigger)
                .OrderBy(group => group.Key).Select(group => group.Key + " " + group.Count());
            CollectionAssert.AreEqual(new[] { "OnHitTaken 5", "OnKill 1", "OnHpBelow 1", "OnEveryNRounds 4" }, fired);
        }

        [Test]
        public void StatusBattle_WithActions_MatchesGoldenLog()
        {
            // 방패 치기, 일반, 4 탭 일반, 일반, 화염구, 함성, 일반, 함성. 끝까지 직접 골라 상태의 정리까지 나온다. 스킬 번호는 출처 순서다.
            var kit = PlayTaps(StatusBattle(), (new int[0], 5), (new int[0], null), (new[] { 4 }, null), (new int[0], null), (new int[0], 4),
                (new int[0], 0), (new int[0], null), (new int[0], 0));

            Assert.AreEqual(File.ReadAllText(FindGoldenLog("seed-918273-status-actions.txt")),
                BattleLogText.Write(kit.Battle.State));

            var state = kit.Battle.State;
            Assert.AreEqual(Result.Win, state.Result);
            Assert.AreEqual(8, state.Round);
            Assert.AreEqual(572, kit.Unit(0).CurrentHp);
            Assert.AreEqual(227, state.Events.Count);
            foreach (var type in new[] { EventType.StatusApplied, EventType.StatusTicked, EventType.StatusExpired, EventType.StatusRemoved, EventType.ActionSkipped })
            {
                Assert.IsTrue(state.Events.Any(e => e.Type == type), type.ToString());
            }
        }

        [Test]
        public void StatusBattle_Auto_Wins()
        {
            var kit = new BattleTestKit(StatusBattle());
            while (kit.Step() != StepResult.Ended) { }

            Assert.AreEqual(Result.Win, kit.Battle.State.Result);
            Assert.AreEqual(8, kit.Battle.State.Round);
            Assert.AreEqual(417, kit.Unit(0).CurrentHp);
        }

        [Test]
        public void SkillBattle_Auto_Wins()
        {
            var kit = new BattleTestKit(SkillBattle());
            while (kit.Step() != StepResult.Ended) { }

            Assert.AreEqual(Result.Win, kit.Battle.State.Result);
            Assert.AreEqual(8, kit.Battle.State.Round);
            Assert.AreEqual(525, kit.Unit(0).CurrentHp);
        }

        [Test]
        public void WriteStats_ListsEveryStat()
        {
            var kit = new BattleTestKit(StatBattle());

            var lines = BattleLogText.WriteStats(kit.Unit(0)).TrimEnd('\n').Split('\n');

            CollectionAssert.AreEqual(StatTypes.All.Select(stat => stat.ToString()), lines.Select(line => line.Split(' ')[2]));
            Assert.AreEqual("stat 0 Atk final=195 base=100 flat=Equipment:30,Pet:20 percent=Equipment:10,Run:20", lines[1]);
            Assert.AreEqual("stat 0 Accuracy final=100 base=100", lines[7]);
            Assert.AreEqual(StatTypes.All.Count, BattleLogText.WriteStats(kit.Unit(1)).Split('\n').Count(line => line.StartsWith("stat 1 ")));
        }

        [Test]
        public void TargetBattle_Auto_Wins()
        {
            var kit = new BattleTestKit(TargetBattle());
            while (kit.Step() != StepResult.Ended) { }

            Assert.AreEqual(Result.Win, kit.Battle.State.Result);
            Assert.AreEqual(7, kit.Battle.State.Round);
            Assert.AreEqual(601, kit.Unit(0).CurrentHp);
        }

        [Test]
        public void BossBattle_TapThenCleave_Wins()
        {
            var kit = PlayTaps(BossBattle(), (new[] { 3 }, null), (new int[0], 2));

            Assert.AreEqual(Result.Win, kit.Battle.State.Result);
            Assert.AreEqual(10, kit.Battle.State.Round);
            Assert.AreEqual(258, kit.Unit(0).CurrentHp);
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
            var kit = new BattleTestKit(setup);
            while (kit.Step() != StepResult.Ended) { }

            Assert.AreEqual(Result.Lose, kit.Battle.State.Result);
            Assert.AreEqual(EndReason.PlayerDied, kit.Battle.State.EndReason);
            Assert.AreEqual(6, kit.Battle.State.Round);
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
