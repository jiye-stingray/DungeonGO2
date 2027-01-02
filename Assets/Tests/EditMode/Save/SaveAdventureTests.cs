using System;
using System.IO;
using System.Linq;
using System.Text;
using DungeonGO2.Adventure;
using DungeonGO2.Battle;
using DungeonGO2.Run;
using DungeonGO2.Save;
using DungeonGO2.Tests.EditMode.Adventure;
using DungeonGO2.Tests.EditMode.Run;
using NUnit.Framework;
using static DungeonGO2.Tests.EditMode.Save.SaveTestKit;

namespace DungeonGO2.Tests.EditMode.Save
{
    /// <summary>형식 버전 2: run.adventure 에 든 모험, 버전 1 옮기기, 시험 런과 모험이 섞인 칸.</summary>
    public sealed class SaveAdventureTests
    {
        private static readonly string[] Slots = SaveStore.SlotNames.ToArray();

        private static AdventureData Data => AdventureFixture.Data;

        /// <summary>시드 7 의 모험을 무작위 선택·가짜 전투로 둘째 스테이지 갈림길까지 민 것.</summary>
        private static AdventureSession Midway(int seed = 7, int depth = 6)
        {
            var session = new AdventureSession(Data, AdventureFixture.Start, seed);
            var choose = AdventurePilot.RandomChoice(seed);
            var fight = AdventurePilot.FakeWin();
            while (!(session.Phase == AdventurePhase.Crossroad && session.Depth >= depth))
            {
                if (session.Phase == AdventurePhase.Battle)
                {
                    var (result, hp) = fight(session);
                    session.FinishBattle(result, hp);
                }
                else session.Submit(choose(session));
            }

            return session;
        }

        private static string Fixture(string name) => RunFixture.Find("Tests", "EditMode", "Save", "Fixtures", name);

        /// <summary>모든 차례에서 쓰고 읽은 모험이 같은 바이트로 다시 쓰이고, 이은 모험이 같은 모습이다.</summary>
        [TestCase(3)]
        [TestCase(11)]
        public void AdventureAtEveryStep_WritesReadsAndResumes(int seed)
        {
            var session = new AdventureSession(Data, AdventureFixture.Start, seed);
            AdventurePilot.Play(session, AdventurePilot.RandomChoice(seed), AdventurePilot.FakeWin(), s =>
            {
                var bytes = SaveFormat.Current.Write(Meta().WithRun(SavedRun.Of(s)));
                var read = SaveFormat.Current.Read(bytes);
                CollectionAssert.AreEqual(bytes, SaveFormat.Current.Write(read));
                var resumed = read.Run.Resume(null, Data);
                Assert.IsTrue(resumed.Succeeded, resumed.Problem);
                Assert.AreEqual(AdventurePilot.Describe(s), AdventurePilot.Describe(resumed.Adventure));
            });
        }

        /// <summary>3단계에 적 Hp, 5단계에 적 Atk 를 더하기 전의 단계표. 이 표로 저장한 모험을 지금 단계표로 잇는다.</summary>
        private const string BookBeforeStatSteps = @"{
  ""levels"": [
    { ""level"": 1, ""conditions"": [ { ""kind"": ""EnemyAtkPercent"", ""value"": 10 } ] },
    { ""level"": 2, ""conditions"": [ { ""kind"": ""WinHealPercent"", ""value"": 50 } ] },
    { ""level"": 3, ""conditions"": [ { ""kind"": ""FirstStageEliteTraits"" } ] },
    { ""level"": 4, ""conditions"": [ { ""kind"": ""EnemyHpPercent"", ""value"": 15 } ] },
    { ""level"": 5, ""conditions"": [ { ""kind"": ""BossFromSecondPhase"" } ] }
  ]
}";

        /// <summary>
        /// 단계표의 수치가 바뀌어도 진행 중이던 모험을 잇는다. 저장에는 단계 번호만 있고 적의 Hp·Atk 는 전투를 준비할 때 지금 단계표로 정한다.
        /// 옛 단계표로 실제 전투를 치르며 모든 차례에서 쓰고, 지금 단계표로 읽어 같은 모습으로 잇고, 이은 모험을 끝까지 둔다.
        /// </summary>
        [TestCase(3, 3)]
        [TestCase(12, 5)]
        [TestCase(918273, 5)]
        public void ChallengedAdventureSavedBeforeTheNumbersChanged_ResumesWithTheNewNumbers(int seed, int level)
        {
            var before = new AdventureFixture { Challenges = BookBeforeStatSteps }.Read();
            var steps = 0;
            AdventurePilot.Play(new AdventureSession(before, AdventureFixture.Start, seed, level), AdventurePilot.RandomChoice(seed), AdventurePilot.RealFight, s =>
            {
                var read = SaveFormat.Current.Read(SaveFormat.Current.Write(Meta().WithRun(SavedRun.Of(s))));
                var resumed = read.Run.Resume(null, Data);
                Assert.IsTrue(resumed.Succeeded, resumed.Problem);
                Assert.AreEqual(level, resumed.Adventure.State.Challenge);
                Assert.AreEqual(AdventurePilot.Describe(s), AdventurePilot.Describe(resumed.Adventure));
                if (s.Phase == AdventurePhase.Battle)
                {
                    var oldEnemies = AdventureSession.Restore(before, s.State).PrepareBattle().Enemies;
                    var newEnemies = resumed.Adventure.PrepareBattle().Enemies;
                    Assert.AreEqual(oldEnemies.Count, newEnemies.Count);
                    for (var i = 0; i < newEnemies.Count; i++)
                    {
                        Assert.Greater(newEnemies[i].BaseStats[StatType.Hp].Tenths, oldEnemies[i].BaseStats[StatType.Hp].Tenths, "Hp: 3단계부터 적 Hp +10%");
                        if (level >= 5) Assert.Greater(newEnemies[i].BaseStats[StatType.Atk].Tenths, oldEnemies[i].BaseStats[StatType.Atk].Tenths, "Atk: 5단계에 적 Atk +5%");
                    }
                }

                if (steps++ % 7 == 0) AdventurePilot.Play(resumed.Adventure, AdventurePilot.RandomChoice(seed + steps), AdventurePilot.RealFight);
            });
            Assert.Greater(steps, 0);
        }

        [Test]
        public void Adventure_IsWrittenInRunAdventureWithStateNull()
        {
            var json = Json(Meta().WithRun(SavedRun.Of(Midway())));
            StringAssert.Contains("\"state\": null", json);
            StringAssert.Contains("\"chapterId\": \"ch_1\"", json);
            StringAssert.Contains("\"runId\": \"ch_1\"", json);
        }

        /// <summary>옮긴 버전 1 파일도 검사합을 본다. 값 하나를 바꾼 버전 1 파일은 검사합이 맞지 않는다.</summary>
        [Test]
        public void Version1FileWithAChangedValue_IsChecksumMismatch()
        {
            var text = File.ReadAllText(Fixture("save-v1.json"));
            var changed = AdventureFixture.Replace(text, "\"speed\": 2", "\"speed\": 3");
            var e = Assert.Throws<SaveFormatException>(() => SaveFormat.Current.Read(Encoding.UTF8.GetBytes(changed)));
            Assert.AreEqual(SaveProblem.ChecksumMismatch, e.Problem, e.Message);
        }

        [Test]
        public void Version1FileWithAnAdventure_IsBadShape()
        {
            var text = File.ReadAllText(Fixture("save-v1.json"));
            var changed = AdventureFixture.Replace(text, "\"adventure\": null", "\"adventure\": {}");
            var e = Assert.Throws<SaveFormatException>(() => SaveFormat.Current.Read(Encoding.UTF8.GetBytes(changed)));
            Assert.AreEqual(SaveProblem.BadShape, e.Problem, e.Message);
            StringAssert.Contains("run.adventure must be null in version 1", e.Message);
        }

        /// <summary>옮긴 버전 1 파일을 다시 쓰면 지금 버전이고 내용은 같다.</summary>
        [Test]
        public void Version1File_IsRewrittenAsTheLatestVersion()
        {
            var file = SaveFormat.Current.ReadFile(File.ReadAllBytes(Fixture("save-v1.json")));
            var again = Encoding.UTF8.GetString(SaveFormat.Current.Write(file.Data, file.Seq));
            StringAssert.Contains("\"version\": " + SaveFormat.LatestVersion + ",", again);
            Assert.AreEqual(again, Encoding.UTF8.GetString(SaveFormat.Current.Write(SaveFormat.Current.Read(Encoding.UTF8.GetBytes(again)), file.Seq)));
        }

        /// <summary>버전 2 로 쓴 시험 런 파일과 모험 파일을 얼려 둔 것. 형식을 바꿔도 계속 읽혀야 한다.</summary>
        [Test]
        public void FrozenVersion2Files_AreStillRead()
        {
            var trial = SaveFormat.Current.ReadFile(File.ReadAllBytes(Fixture("save-v2-trial.json")));
            Assert.AreEqual(RunPhase.Offer, trial.Data.Run.State.Phase);
            Assert.IsFalse(trial.Data.Run.IsAdventure);

            var adventure = SaveFormat.Current.ReadFile(File.ReadAllBytes(Fixture("save-v2-adventure.json")));
            var run = adventure.Data.Run;
            Assert.IsTrue(run.IsAdventure);
            Assert.AreEqual(AdventurePhase.Crossroad, run.Adventure.Phase);
            // 지금 모험 데이터로 잇는다. 잇지 못하면 데이터를 바꾼 것이 옛 저장을 깨뜨린 것이다.
            var resumed = run.Resume(null, Data);
            Assert.IsTrue(resumed.Succeeded, resumed.Problem);
            Assert.AreEqual(6, resumed.Adventure.Depth);
            Assert.AreEqual(AdventurePhase.Crossroad, resumed.Adventure.Phase);
        }

        [Test]
        public void LoadWithAdventureData_ResumesTheAdventure()
        {
            var storage = new MemoryStorage();
            var midway = Midway();
            Put(storage, Slots[0], Meta().WithRun(SavedRun.Of(midway)), 1);
            var load = new SaveStore(storage).Load(RunFixture.TrialWithoutPetsData, Data);
            Assert.IsNull(load.Run);
            Assert.IsNotNull(load.Adventure);
            Assert.AreEqual(AdventurePilot.Describe(midway), AdventurePilot.Describe(load.Adventure));
            CollectionAssert.IsEmpty(load.Notices);

            load.Adventure.Submit(load.Adventure.Choices()[0]);
            var saved = load.Save(load.Data.WithRun(SavedRun.Of(load.Adventure)));
            Assert.IsTrue(saved.Succeeded, saved.Problem);
        }

        /// <summary>모험 데이터 없이 읽으면 모험을 잇지 않고 그대로 두며, 그 읽기로는 저장하지 않는다.</summary>
        [Test]
        public void LoadWithoutAdventureData_KeepsTheAdventureAndCannotSave()
        {
            var storage = new MemoryStorage();
            Put(storage, Slots[0], Meta().WithRun(SavedRun.Of(Midway())), 1);
            var dump = storage.Dump();
            var load = new SaveStore(storage).Load(RunFixture.TrialWithoutPetsData);
            Assert.IsNull(load.Adventure);
            Assert.IsTrue(load.Data.Run.IsAdventure);
            CollectionAssert.IsEmpty(load.Notices);
            Assert.IsFalse(load.Save(load.Data).Succeeded);
            Assert.AreEqual(dump, storage.Dump());
        }

        /// <summary>가장 새 칸의 모험이 깨졌고 그 앞 칸은 시험 런이면, 다른 런이라 되살리지 않고 모험만 버린다.</summary>
        [Test]
        public void BrokenAdventureBeforeATrialRun_DiscardsOnlyTheAdventure()
        {
            var storage = new MemoryStorage();
            Put(storage, Slots[0], Meta().WithRun(SavedRun.Of(RunFixture.WinAll(RunFixture.TrialWithoutPetsData, 7, untilBattle: 1))), 1);
            var broken = Json(Meta().WithRun(SavedRun.Of(Midway(7))));
            storage.Files[Slots[1]] = Encoding.UTF8.GetBytes(Reseal(BreakHp(broken).Replace("\"seq\": 0", "\"seq\": 2")));

            var load = new SaveStore(storage).Load(RunFixture.TrialWithoutPetsData, Data);
            Assert.IsNull(load.Run);
            Assert.IsNull(load.Adventure);
            Assert.IsNull(load.Data.Run);
            Assert.AreEqual(SaveNoticeKind.RunDiscarded, load.Notices.Single().Kind);
        }

        /// <summary>가장 새 칸의 모험이 깨졌으면 그 앞 칸의 같은 모험으로 잇는다.</summary>
        [Test]
        public void BrokenAdventure_IsRestoredFromThePreviousSlot()
        {
            var storage = new MemoryStorage();
            var earlier = Midway(7, 3);
            Put(storage, Slots[0], Meta().WithRun(SavedRun.Of(earlier)), 1);
            var broken = Json(Meta().WithRun(SavedRun.Of(Midway(7))));
            storage.Files[Slots[1]] = Encoding.UTF8.GetBytes(Reseal(BreakHp(broken).Replace("\"seq\": 0", "\"seq\": 2")));

            var load = new SaveStore(storage).Load(RunFixture.TrialWithoutPetsData, Data);
            Assert.AreEqual(AdventurePilot.Describe(earlier), AdventurePilot.Describe(load.Adventure));
            Assert.AreEqual(SaveNoticeKind.RestoredPrevious, load.Notices.Single().Kind);
        }

        /// <summary>다른 챕터의 모험은 잇지 않는다.</summary>
        [Test]
        public void AdventureOfAnotherChapter_IsDiscarded()
        {
            var storage = new MemoryStorage();
            Put(storage, Slots[0], Meta().WithRun(SavedRun.Of(Midway())), 1);
            var other = new AdventureFixture { Chapter = AdventureFixture.Replace(AdventureFixture.Text("Adventure", "chapter-1.json"), "\"ch_1\"", "\"ch_other\"") }.Read();
            var load = new SaveStore(storage).Load(RunFixture.TrialWithoutPetsData, other);
            Assert.IsNull(load.Adventure);
            Assert.AreEqual(SaveNoticeKind.RunDiscarded, load.Notices.Single().Kind);
        }

        private static SavedRun Trial(int seed = 7) => SavedRun.Of(RunFixture.WinAll(RunFixture.TrialWithoutPetsData, seed, untilBattle: 1));

        /// <summary>
        /// 모험 게임은 시험 런 데이터 없이 읽는다. 가장 새 칸의 런이 시험 런이면 그 런만 잇지 못한 런으로 비워 알리고, 런 밖 상태(캐릭터, 펫, 설정, 깬 단계)는 지키며
        /// 그 읽기로 저장할 수 있다. 읽기만으로는 아무것도 쓰지 않는다. 저장한 것은 껐다 켜도 남는다.
        /// </summary>
        [Test]
        public void TrialRunNewest_AdventureLoadKeepsTheRestAndCanSave()
        {
            var storage = new MemoryStorage();
            var meta = new SaveData(Meta().Settings, Meta().Characters, Meta().Pets, Trial(),
                new AdventureProgress(new[] { new System.Collections.Generic.KeyValuePair<string, int>("ch_1", 2) }));
            Put(storage, Slots[0], meta, 4);
            var dump = storage.Dump();

            var load = new SaveStore(storage).Load(null, Data);
            Assert.AreEqual(dump, storage.Dump(), "읽기만으로는 쓰지 않는다");
            Assert.IsNull(load.Run);
            Assert.IsNull(load.Adventure);
            Assert.IsNull(load.Data.Run, "시험 런만 비운다");
            Assert.AreEqual(Json(meta.WithRun(null)), Json(load.Data), "캐릭터, 펫, 설정, 깬 단계는 그대로다");
            Assert.AreEqual(SaveNoticeKind.RunDiscarded, load.Notices.Single().Kind, "이어 갈 수 없다고 알린다");

            var fresh = new AdventureSession(Data, AdventureFixture.Start, 11);
            var saved = load.Save(load.Data.WithAdventure(fresh.State));
            Assert.IsTrue(saved.Succeeded, saved.Problem);
            Assert.AreNotEqual(Slots[0], saved.Slot, "시험 런이 든 칸은 덮지 않는다");

            var again = new SaveStore(storage).Load(null, Data);
            Assert.AreEqual(AdventurePilot.Describe(fresh), AdventurePilot.Describe(again.Adventure), "저장한 모험이 다시 읽힌다");
            Assert.AreEqual(2, again.Data.Progress.ClearedOf("ch_1"));
        }

        /// <summary>가장 새 칸의 시험 런이 그 앞의 모험을 대신했다. 앞 칸의 모험은 찾지 않고, 런 밖 상태는 가장 새 칸의 것이다(11-1 이어할 런은 하나).</summary>
        [Test]
        public void TrialRunOverAnAdventure_DoesNotLookBehindIt()
        {
            var storage = new MemoryStorage();
            Put(storage, Slots[0], Meta().WithRun(SavedRun.Of(Midway())), 1);
            Put(storage, Slots[1], Meta().WithSettings(new GameSettings(2, false)).WithRun(Trial()), 2);
            var dump = storage.Dump();

            var load = new SaveStore(storage).Load(null, Data);
            Assert.AreEqual(dump, storage.Dump());
            Assert.IsNull(load.Adventure);
            Assert.IsNull(load.Data.Run);
            Assert.AreEqual(2, load.Data.Settings.Speed, "런 밖 상태는 가장 새 칸의 것이다");
            Assert.AreEqual(SaveNoticeKind.RunDiscarded, load.Notices.Single().Kind);

            var fresh = new AdventureSession(Data, AdventureFixture.Start, 13);
            var saved = load.Save(load.Data.WithAdventure(fresh.State));
            Assert.IsTrue(saved.Succeeded, saved.Problem);
            var again = new SaveStore(storage).Load(null, Data);
            Assert.AreEqual(AdventurePilot.Describe(fresh), AdventurePilot.Describe(again.Adventure), "껐다 켜도 새 모험이 남는다");
            Assert.AreEqual(2, again.Data.Settings.Speed);
        }

        /// <summary>시험 런 칸과 모험 칸 사이에 런이 없는 저장이 있으면(모험을 끝냈다) 앞의 모험을 되살리지 않는다.</summary>
        [Test]
        public void TrialRunOverAFinishedAdventure_DoesNotBringItBack()
        {
            var storage = new MemoryStorage();
            Put(storage, Slots[0], Meta().WithRun(SavedRun.Of(Midway())), 1);
            Put(storage, Slots[1], Meta(), 2);
            Put(storage, Slots[2], Meta().WithRun(Trial()), 3);

            var load = new SaveStore(storage).Load(null, Data);
            Assert.IsNull(load.Adventure);
            Assert.IsNull(load.Data.Run);
            Assert.IsTrue(load.Save(load.Data).Succeeded);
        }

        /// <summary>얼린 버전 1 파일(시험 런)과 버전 2 시험 런 파일 하나만 있어도 모험 게임이 저장할 수 있다.</summary>
        [TestCase("save-v1.json")]
        [TestCase("save-v2-trial.json")]
        public void FrozenTrialFile_AloneDoesNotBlockTheAdventureSave(string name)
        {
            var storage = new MemoryStorage();
            storage.Files[Slots[0]] = File.ReadAllBytes(Fixture(name));
            var load = new SaveStore(storage).Load(null, Data);
            Assert.IsNotNull(load.Data);
            Assert.IsNull(load.Data.Run);
            var saved = load.Save(load.Data.WithAdventure(new AdventureSession(Data, AdventureFixture.Start, 5).State));
            Assert.IsTrue(saved.Succeeded, saved.Problem);
        }

        /// <summary>모험의 HP 를 최대 HP 보다 크게 바꾼다. 모양은 맞고 잇기만 실패한다.</summary>
        private static string BreakHp(string json)
        {
            var hp = new System.Text.RegularExpressions.Regex("\"hp\": ([0-9]+),");
            Assert.IsTrue(hp.IsMatch(json));
            return hp.Replace(json, "\"hp\": 999999,", 1);
        }
    }
}
