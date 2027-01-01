using System.Collections.Generic;
using System.Linq;
using DungeonGO2.Battle;
using DungeonGO2.Run;
using DungeonGO2.Save;
using DungeonGO2.Tests.EditMode.Run;
using NUnit.Framework;
using static DungeonGO2.Tests.EditMode.Save.SaveTestKit;

namespace DungeonGO2.Tests.EditMode.Save
{
    /// <summary>진행 중인 런을 저장하고 이어 가기. 시험 런을 여러 시드로 끝까지 돌린다.</summary>
    public sealed class SaveRunTests
    {
        private static readonly int[] Seeds = { 1, 3, 6, 7, 42, 918273, 20270101, -5 };

        /// <summary>끊지 않고 끝까지 한 런. 차례마다 한 일과 그 뒤의 모습이다.</summary>
        private static (List<string> Steps, List<RunPhase> Phases, string End) Straight(int seed)
        {
            var run = new RunSession(RunFixture.TrialWithoutPetsData, seed);
            var steps = new List<string>();
            var phases = new List<RunPhase> { run.Phase };
            while (!run.IsOver)
            {
                steps.Add(Step(run));
                phases.Add(run.Phase);
            }

            return (steps, phases, Snapshot(run));
        }

        /// <summary>런의 차례 k 마다 저장 파일에 쓰고, 새로 연 저장소에서 읽어 이은 런이 끊지 않은 런과 같다.</summary>
        [Test]
        public void ResumeAtEveryStep_EndsLikeTheRunWithoutABreak([ValueSource(nameof(Seeds))] int seed)
        {
            var straight = Straight(seed);
            for (var k = 0; k <= straight.Steps.Count; k++)
            {
                var run = new RunSession(RunFixture.TrialWithoutPetsData, seed);
                var steps = new List<string>();
                for (var i = 0; i < k; i++) steps.Add(Step(run));

                var storage = new MemoryStorage();
                SaveOnce(storage, Meta().WithRun(SavedRun.Of(run)));
                var load = new SaveStore(storage).Load(RunFixture.TrialWithoutPetsData);
                var resumed = load.Run;
                Assert.IsNotNull(resumed, "seed " + seed + " step " + k + ": " + string.Join(", ", load.Notices));
                CollectionAssert.IsEmpty(load.Notices);
                Assert.AreEqual(Snapshot(run), Snapshot(resumed), "seed " + seed + " step " + k + ": the saved state comes back as it was");
                CollectionAssert.AreEqual(run.Choices(), resumed.Choices());

                while (!resumed.IsOver) steps.Add(Step(resumed));
                CollectionAssert.AreEqual(straight.Steps, steps, "seed " + seed + " step " + k);
                Assert.AreEqual(straight.End, Snapshot(resumed), "seed " + seed + " step " + k);
            }
        }

        /// <summary>여러 시드를 합쳐 모든 차례(전투 전, 3택, 교체, 이김, 짐)에서 저장해 보았다.</summary>
        [Test]
        public void Seeds_CoverEveryPhase()
        {
            var phases = new HashSet<RunPhase>(Seeds.SelectMany(seed => Straight(seed).Phases));
            CollectionAssert.AreEquivalent(new[] { RunPhase.Battle, RunPhase.Offer, RunPhase.Replace, RunPhase.Won, RunPhase.Lost }, phases);
        }

        /// <summary>전투 중에 꺼지면 저장은 전투 전이고, 이으면 같은 판을 같은 시드로 처음부터 다시 해 끊지 않은 것과 같은 전투가 된다(11 규칙 7-4).</summary>
        [Test]
        public void CrashInBattle_ReplaysTheSameBattleFromTheStart([ValueSource(nameof(Seeds))] int seed)
        {
            var run = new RunSession(RunFixture.TrialWithoutPetsData, seed);
            Step(run);
            Step(run);
            Assert.AreEqual(RunPhase.Battle, run.Phase);
            var storage = new MemoryStorage();
            SaveOnce(storage, Meta().WithRun(SavedRun.Of(run)));
            var expected = Fight(run.PrepareBattle());

            // 전투를 반쯤 하다 꺼진다. 전투 중에는 저장하지 않으므로 저장소에는 전투 전 상태가 남아 있다.
            var half = new BattleSimulation(run.PrepareBattle(), new TemporaryBattleRules());
            for (var i = 0; i < 10 && half.Step() != StepResult.Ended; i++) { }

            var resumed = new SaveStore(storage).Load(RunFixture.TrialWithoutPetsData).Run;
            Assert.AreEqual(RunPhase.Battle, resumed.Phase);
            var again = resumed.PrepareBattle();
            Assert.AreEqual(run.PrepareBattle().Seed, again.Seed);
            var replay = Fight(again);
            Assert.AreEqual(expected.Log, replay.Log);
            Assert.AreEqual(expected.Hp, replay.Hp);
        }

        /// <summary>교체 차례에서 이으면 취소해 같은 3택으로 돌아간다(10 규칙 6-4, 4-9).</summary>
        [Test]
        public void ResumeInReplace_CancelGoesBackToTheSameOffer()
        {
            foreach (var seed in Seeds)
            {
                var run = new RunSession(RunFixture.TrialWithoutPetsData, seed);
                while (!run.IsOver && run.Phase != RunPhase.Replace) Step(run);
                if (run.Phase != RunPhase.Replace) continue;

                var storage = new MemoryStorage();
                SaveOnce(storage, Meta().WithRun(SavedRun.Of(run)));
                var resumed = new SaveStore(storage).Load(RunFixture.TrialWithoutPetsData).Run;
                Assert.IsTrue(resumed.Submit(RunChoice.Cancel));
                Assert.AreEqual(RunPhase.Offer, resumed.Phase);
                CollectionAssert.AreEqual(run.Offer.AugmentIds, resumed.Offer.AugmentIds);
                return;
            }

            Assert.Fail("no seed reaches Replace");
        }

        /// <summary>런 순서가 바뀌면 런만 버리고 캐릭터·펫·설정은 지킨다.</summary>
        [Test]
        public void OtherRunId_DiscardsOnlyTheRun()
        {
            var run = RunFixture.WinAll(RunFixture.TrialWithoutPetsData, 7, untilBattle: 2);
            var storage = new MemoryStorage();
            // 지금 런 데이터로 잇지 못하는 런은 저장되지 않으므로, 다른 런 순서로 저장한 파일을 바로 둔다.
            Put(storage, SaveStore.SlotNames[0], Meta().WithRun(new SavedRun("chapter_1", run.State)), 1);

            var load = new SaveStore(storage).Load(RunFixture.TrialWithoutPetsData);
            Assert.IsNull(load.Run);
            Assert.IsNull(load.Data.Run);
            Assert.AreEqual(Json(Meta()), Json(load.Data));
            Assert.AreEqual(SaveNoticeKind.RunDiscarded, load.Notices.Single().Kind);
            StringAssert.Contains("chapter_1", load.Notices.Single().Detail);
        }

        /// <summary>카드가 빠진 뒤의 런은 이을 수 없어 버린다. 런 밖 상태는 그대로다.</summary>
        [Test]
        public void RemovedCard_DiscardsOnlyTheRun()
        {
            var run = RunFixture.WinAll(RunFixture.TrialWithoutPetsData, 7, untilBattle: 3);
            var owned = run.Owned.First().AugmentId;
            var storage = new MemoryStorage();
            SaveOnce(storage, Meta().WithRun(SavedRun.Of(run)));

            var fewer = new RunFixture { Run = RunFixture.TrialWithoutPets, Augments = WithoutCard(owned) }.Read();
            var load = new SaveStore(storage).Load(fewer);
            Assert.IsNull(load.Run);
            Assert.AreEqual(Json(Meta()), Json(load.Data));
            Assert.AreEqual(SaveNoticeKind.RunDiscarded, load.Notices.Single().Kind);
            StringAssert.Contains(owned, load.Notices.Single().Detail);
        }

        /// <summary>판이 줄어 저장한 판 번호가 없으면 런을 버린다.</summary>
        [Test]
        public void FewerBattles_DiscardsOnlyTheRun()
        {
            var run = RunFixture.WinAll(RunFixture.TrialWithoutPetsData, 7, untilBattle: 4);
            var storage = new MemoryStorage();
            SaveOnce(storage, Meta().WithRun(SavedRun.Of(run)));

            var shorter = new RunFixture { Run = RunFixture.Plan(5, "trial-1-battle.json", "trial-2-battle.json", "trial-3-battle.json").Replace("\"test\"", "\"trial\"") }.Read();
            var load = new SaveStore(storage).Load(shorter);
            Assert.IsNull(load.Run);
            Assert.AreEqual(SaveNoticeKind.RunDiscarded, load.Notices.Single().Kind);
        }

        /// <summary>수치만 바뀐 카드 데이터(가중치)로는 이어 가고, 떠 있던 3택은 다시 뽑지 않는다(10 규칙 4-9).</summary>
        [Test]
        public void ChangedWeights_ResumesWithTheSavedOffer()
        {
            var run = new RunSession(RunFixture.TrialWithoutPetsData, 42);
            while (run.Phase != RunPhase.Offer) Step(run);
            var storage = new MemoryStorage();
            SaveOnce(storage, Meta().WithRun(SavedRun.Of(run)));

            var cards = new RunFixture().Augments;
            var fewerCommons = cards.Replace("\"Common\": 70", "\"Common\": 10");
            Assert.AreNotEqual(cards, fewerCommons);
            var changed = new RunFixture { Run = RunFixture.TrialWithoutPets, Augments = fewerCommons }.Read();
            var load = new SaveStore(storage).Load(changed);
            var resumed = load.Run;
            Assert.IsNotNull(resumed);
            CollectionAssert.IsEmpty(load.Notices);
            CollectionAssert.AreEqual(run.Offer.AugmentIds, resumed.Offer.AugmentIds);
        }

        /// <summary>끝난 런도 저장하고 읽는다. 결과 화면을 닫기 전에 꺼졌을 때 결과를 다시 보인다.</summary>
        [Test]
        public void EndedRun_ComesBackEnded()
        {
            foreach (var seed in Seeds)
            {
                var run = new RunSession(RunFixture.TrialWithoutPetsData, seed);
                while (!run.IsOver) Step(run);
                var storage = new MemoryStorage();
                SaveOnce(storage, SaveData.Empty.WithRun(SavedRun.Of(run)));
                var resumed = new SaveStore(storage).Load(RunFixture.TrialWithoutPetsData).Run;
                Assert.AreEqual(run.Phase, resumed.Phase);
                Assert.AreEqual(Snapshot(run), Snapshot(resumed));
                CollectionAssert.IsEmpty(resumed.Choices());
            }
        }

        /// <summary>
        /// 저장한 런의 숫자 칸을 하나씩 흔든다. 파일로 읽지 못하거나, 읽으면 런 규칙이 받거나 이유와 함께 거절한다. 다른 예외로 게임이 멈추지 않는다.
        /// </summary>
        [Test]
        public void ChangedRunNumbers_AreRejectedWithAReasonOrResumed()
        {
            var run = new RunSession(RunFixture.TrialWithoutPetsData, 1);
            while (!run.IsOver && run.Phase != RunPhase.Replace) Step(run);
            Assert.AreEqual(RunPhase.Replace, run.Phase);
            var json = Json(Meta().WithRun(SavedRun.Of(run)));
            var fields = new System.Text.RegularExpressions.Regex("\"(hp|maxHp|battleIndex|nextOrder|pendingPick|slotIndex|level|order|offerIndex|runSeed)\": (-?[0-9]+|null)");
            var values = new[] { "-1", "0", "1", "2", "3", "4", "5", "99", "null", "2147483647" };
            var resumed = 0;
            var rejected = 0;
            foreach (System.Text.RegularExpressions.Match match in fields.Matches(json))
            {
                foreach (var value in values)
                {
                    var changed = json.Substring(0, match.Index) + "\"" + match.Groups[1].Value + "\": " + value + json.Substring(match.Index + match.Length);
                    SaveData data;
                    try
                    {
                        data = SaveFormat.Current.Read(System.Text.Encoding.UTF8.GetBytes(Reseal(changed)));
                    }
                    catch (SaveFormatException)
                    {
                        rejected++;
                        continue;
                    }

                    var result = data.Run.Resume(RunFixture.TrialWithoutPetsData);
                    if (result.Succeeded) resumed++;
                    else rejected++;
                }
            }

            Assert.Greater(resumed, 0);
            Assert.Greater(rejected, 0);
        }

        /// <summary>카드 파일에서 그 카드의 id 를 바꿔, 저장한 런이 가진 카드가 데이터에서 빠진 것으로 만든다.</summary>
        private static string WithoutCard(string augmentId)
        {
            var json = new RunFixture().Augments;
            var key = "\"id\": \"" + augmentId + "\"";
            Assert.AreEqual(1, json.Split(new[] { key }, System.StringSplitOptions.None).Length - 1, augmentId + " is in augments.json once");
            return json.Replace(key, "\"id\": \"" + augmentId + "_gone\"");
        }
    }
}
