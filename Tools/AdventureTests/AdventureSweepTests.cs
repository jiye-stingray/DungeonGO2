using System;
using System.Collections.Generic;
using System.Linq;
using DungeonGO2.Adventure;
using DungeonGO2.Battle;
using DungeonGO2.Battle.Monsters;
using DungeonGO2.Run;
using DungeonGO2.Save;
using DungeonGO2.Tests.EditMode.Adventure;
using NUnit.Framework;

namespace DungeonGO2.AdventureTests
{
    /// <summary>시드 수천 개로 모험 전체를 도는 시험. 오래 걸려 .NET 에서만 돈다.</summary>
    public class AdventureSweepTests
    {
        private const int Seeds = 5000;
        private const double Tolerance = 0.03;

        private static AdventureData Data => AdventureFixture.Data;

        /// <summary>
        /// 지금 상태만으로 정하는 선택. 같은 상태에서 이으면 같은 선택이 나와, 끊은 모험과 끊지 않은 모험을 견줄 수 있다.
        /// 교체 취소는 고르지 않는다. 상태가 같아 같은 카드를 다시 골라 끝나지 않는다.
        /// </summary>
        private static Func<AdventureSession, AdventureChoice> StateChoice(int seed) => session =>
        {
            var choices = session.Choices().Where(choice => choice.Kind != AdventureChoiceKind.Cancel).ToList();
            var random = RunSeeds.Player(seed, session.Depth * 131 + (int)session.Phase * 17 + session.Gains.Count * 3 + session.Coins);
            return choices[random.Range(0, choices.Count - 1)];
        };

        /// <summary>
        /// 규칙 2 를 테스트 쪽에서 따로 쓴 것. <see cref="Doors.Check"/> 를 부르지 않는다. 어긴 조건의 이름을 돌려준다.
        /// </summary>
        private static List<string> RuleTwo(IReadOnlyList<Room> rooms, int depth, IReadOnlyList<Door> doors)
        {
            var broken = new List<string>();
            var chapter = Data.Chapter;
            var stage = depth / chapter.RoomsPerStage;
            var previous = rooms[rooms.Count - 1].Kind;
            var battles = doors.Where(door => door.Kind == RoomKind.Battle).ToList();
            if (doors.Count < 2 || doors.Count > 3) broken.Add("2~3 doors");
            if (battles.Count == 0) broken.Add("a battle door");
            if (battles.Count > 2 || battles.Select(door => door.EncounterId).Distinct().Count() != battles.Count) broken.Add("battles differ");
            foreach (var kind in new[] { RoomKind.Elite, RoomKind.Event, RoomKind.Treasure, RoomKind.Rest, RoomKind.Shop, RoomKind.Boss })
            {
                if (doors.Count(door => door.Kind == kind) > 1) broken.Add("one " + kind);
            }

            if (doors.Any(door => door.Kind == RoomKind.Shop || door.Kind == RoomKind.Boss)) broken.Add("no shop or boss");
            if (stage == 0 && doors.Any(door => door.Kind == RoomKind.Elite)) broken.Add("no elite in stage 1");
            if ((previous == RoomKind.Event || previous == RoomKind.Treasure || previous == RoomKind.Rest) && doors.Any(door => door.Kind == previous)) broken.Add("not the kind just passed");
            if (depth == 13 && doors.All(door => door.Kind != RoomKind.Rest)) broken.Add("rest before the boss");
            if (depth == 12 && doors.Any(door => door.Kind == RoomKind.Rest)) broken.Add("no rest two before the boss");
            var seen = rooms.Where(room => room.EventId != null).Select(room => room.EventId).ToList();
            if (seen.Count == chapter.EventIds.Count && doors.Any(door => door.Kind == RoomKind.Event)) broken.Add("no event when none is left");
            foreach (var door in doors)
            {
                var node = door.Kind == RoomKind.Battle ? EncounterNode.Battle : door.Kind == RoomKind.Elite ? EncounterNode.Elite : (EncounterNode?)null;
                if (node == null)
                {
                    if (door.EncounterId != null) broken.Add(door.Kind + " has no encounter");
                    continue;
                }

                var encounter = Data.Monsters.Encounter(door.EncounterId);
                if (encounter.Node != node || !encounter.Depths.Contains(depth)) broken.Add(door.EncounterId + " fits the depth");
                var lastTrait = rooms.LastOrDefault(room => room.TraitId != null)?.TraitId;
                if (node == EncounterNode.Elite && (door.TraitId == null || door.TraitId == lastTrait)) broken.Add("elite trait");
                if (node == EncounterNode.Battle && door.TraitId != null) broken.Add("battle has no trait");
            }

            return broken;
        }

        /// <summary>시드 5000 개를 무작위 선택으로 끝까지 돌려 모든 갈림길이 규칙 2 를 지킨다(따로 쓴 조건과 Doors.Check 둘 다). 모든 모험이 끝난다.</summary>
        [Test]
        public void EveryCrossroadOf5000Adventures_FollowsRule2()
        {
            var crossroads = 0;
            for (var seed = 1; seed <= Seeds; seed++)
            {
                var adventure = AdventurePilot.Play(new AdventureSession(Data, AdventureFixture.Start, seed), AdventurePilot.RandomChoice(seed), AdventurePilot.FakeWin(8), a =>
                {
                    if (a.Phase != AdventurePhase.Crossroad) return;
                    crossroads++;
                    var broken = RuleTwo(a.Rooms, a.Depth, a.Doors);
                    Assert.IsEmpty(broken, "seed " + seed + " depth " + a.Depth + ": " + string.Join(", ", a.Doors));
                    Assert.DoesNotThrow(() => Doors.Check(Data, 0, a.Rooms, a.Depth, a.Doors), "seed " + seed);
                });
                Assert.IsTrue(adventure.IsOver, "seed " + seed);
            }

            Assert.Greater(crossroads, Seeds * 5);
        }

        /// <summary>
        /// 둘째 스테이지의 첫 갈림길(depth 6, 앞 방은 고정 전투)에서 강제 전투 문을 뺀 자리의 종류 비율이 가중치에서 구한 기대값과 ±3%p 안이다.
        /// 문이 둘이면 한 자리, 셋이면 두 자리를 가중치로 뽑고, 둘째 자리는 첫째 종류를 뺀다(전투는 강제 문과 합쳐 둘까지).
        /// </summary>
        [Test]
        public void DoorKinds_FollowTheWeights()
        {
            var weights = Data.Chapter.RoomWeights.Where(pair => pair.Key != RoomKind.Shop && pair.Value > 0).ToDictionary(pair => pair.Key, pair => (double)pair.Value);
            var total = weights.Values.Sum();
            var expectedSlots = weights.ToDictionary(pair => pair.Key, pair =>
            {
                var first = pair.Value / total;
                var second = weights.Where(other => other.Key != pair.Key).Sum(other => other.Value / total * pair.Value / (total - other.Value));
                return (0.5 * first + 0.5 * (first + second)) / 1.5;
            });

            var counts = weights.Keys.ToDictionary(kind => kind, _ => 0);
            var slots = 0;
            for (var seed = 1; seed <= Seeds; seed++)
            {
                var adventure = AdventurePilot.Until(new AdventureSession(Data, AdventureFixture.Start, seed), a => a.Phase == AdventurePhase.Crossroad && a.Depth == 6,
                    AdventurePilot.RandomChoice(seed), AdventurePilot.FakeWin(5));
                var kinds = adventure.Doors.Select(door => door.Kind).ToList();
                kinds.Remove(RoomKind.Battle);
                foreach (var kind in kinds) counts[kind]++;
                slots += kinds.Count;
            }

            foreach (var kind in weights.Keys)
            {
                var share = (double)counts[kind] / slots;
                TestContext.Out.WriteLine(kind + " " + share.ToString("F3") + " expected " + expectedSlots[kind].ToString("F3"));
                Assert.That(share, Is.EqualTo(expectedSlots[kind]).Within(Tolerance), kind.ToString());
            }
        }

        /// <summary>수상한 상자를 열면 60% 코인, 40% 전투다(±3%p, 5000 표본).</summary>
        [Test]
        public void SuspiciousChest_Is60To40()
        {
            var fights = 0;
            var samples = 0;
            Func<AdventureSession, AdventureChoice> choose = a =>
                a.Phase == AdventurePhase.Event && a.CurrentEvent.Id == "evt_suspicious_chest" ? AdventureChoice.EventOption(0) : AdventurePilot.Prefer(RoomKind.Event, RoomKind.Battle)(a);
            for (var seed = 1; samples < Seeds; seed++)
            {
                var found = AdventurePilot.Until(new AdventureSession(Data, AdventureFixture.Start, seed),
                    a => a.Phase == AdventurePhase.EventResult && a.CurrentEvent.Id == "evt_suspicious_chest", choose, AdventurePilot.FakeWin(5));
                if (found == null) continue;
                samples++;
                if (found.EventOutcome.Fights) fights++;
            }

            Assert.That((double)fights / samples, Is.EqualTo(0.4).Within(Tolerance));
        }

        /// <summary>
        /// 수백 시드의 모든 차례에서 저장 파일로 쓰고 읽어 이은 모험을 끝까지 돌리면, 끊지 않은 모험과 선택지·저장 바이트·얻은 기록·끝 상태가 같다.
        /// 11 가지 차례가 모두 나온다.
        /// </summary>
        [Test]
        public void ResumingAtEveryStep_EndsTheSameAsNotStopping()
        {
            var phases = new HashSet<AdventurePhase>();
            for (var seed = 1; seed <= 200; seed++)
            {
                var choose = StateChoice(seed);
                // 다섯 시드에 하나는 그 시드로 정한 방에서 진다. 진 모험의 차례도 이어 본다.
                var win = AdventurePilot.FakeWin(9);
                var loseAt = seed % 5 == 0 ? seed % 14 : -1;
                Func<AdventureSession, (Result, int)> fight = a => a.Depth == loseAt ? (Result.Lose, 0) : win(a);
                var steps = new List<(byte[] Bytes, string Seen)>();
                var whole = AdventurePilot.Play(new AdventureSession(Data, AdventureFixture.Start, seed), choose, fight, a =>
                {
                    phases.Add(a.Phase);
                    steps.Add((SaveFormat.Current.Write(SaveData.Empty.WithRun(SavedRun.Of(a))), AdventurePilot.Describe(a)));
                });
                var end = AdventurePilot.Describe(whole);
                var endBytes = SaveFormat.Current.Write(SaveData.Empty.WithRun(SavedRun.Of(whole)));

                for (var i = 0; i < steps.Count; i += 3)
                {
                    var read = SaveFormat.Current.Read(steps[i].Bytes);
                    var resumed = read.Run.Resume(null, Data);
                    Assert.IsTrue(resumed.Succeeded, resumed.Problem);
                    Assert.AreEqual(steps[i].Seen, AdventurePilot.Describe(resumed.Adventure), "seed " + seed + " step " + i);
                    CollectionAssert.AreEqual(steps[i].Bytes, SaveFormat.Current.Write(SaveData.Empty.WithRun(SavedRun.Of(resumed.Adventure))));
                    var finished = AdventurePilot.Play(resumed.Adventure, choose, fight);
                    Assert.AreEqual(end, AdventurePilot.Describe(finished), "seed " + seed + " step " + i);
                    CollectionAssert.AreEqual(endBytes, SaveFormat.Current.Write(SaveData.Empty.WithRun(SavedRun.Of(finished))));
                }
            }

            CollectionAssert.AreEquivalent(Enum.GetValues(typeof(AdventurePhase)), phases);
        }

        /// <summary>실제 전투로: 전투 차례에서 끊고 이으면 같은 판을 같은 시드로 처음부터 하고, 전투 로그가 같다(규칙 7-4).</summary>
        [Test]
        public void ResumingBeforeABattle_FightsTheSameBattle()
        {
            for (var seed = 1; seed <= 20; seed++)
            {
                var choose = StateChoice(seed);
                AdventurePilot.Play(new AdventureSession(Data, AdventureFixture.Start, seed), choose, a =>
                {
                    var bytes = SaveFormat.Current.Write(SaveData.Empty.WithRun(SavedRun.Of(a)));
                    var copy = SaveFormat.Current.Read(bytes).Run.Resume(null, Data).Adventure;
                    var here = Fight(a.PrepareBattle());
                    var there = Fight(copy.PrepareBattle());
                    Assert.AreEqual(here.Log, there.Log, "seed " + seed + " depth " + a.Depth);
                    return (here.Result, here.Hp);
                });
            }
        }

        private static (Result Result, int Hp, string Log) Fight(BattleSetup setup)
        {
            var battle = new BattleSimulation(setup, new TemporaryBattleRules());
            while (battle.Step() != StepResult.Ended) { }
            return (battle.State.Result, battle.State.Units[0].CurrentHp, BattleLogText.Write(battle.State));
        }
    }
}
