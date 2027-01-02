using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using DungeonGO2.Adventure;
using DungeonGO2.Save;
using DungeonGO2.Tests.EditMode.Adventure;
using DungeonGO2.Tests.EditMode.Run;
using NUnit.Framework;
using static DungeonGO2.Tests.EditMode.Save.SaveTestKit;

namespace DungeonGO2.Tests.EditMode.Save
{
    /// <summary>
    /// 형식 버전 3: 런 밖의 모험 기록(깬 도전 단계, 11 규칙 9-1)과 이긴 모험의 기록 올림. 버전 1·2 옮기기, 얼린 버전 3 파일.
    /// 도전 단계의 조건 수치는 보지 않는다. 승패는 가짜 전투(늘 이김)로 만든다.
    /// </summary>
    public sealed class SaveProgressTests
    {
        private static readonly string[] Slots = SaveStore.SlotNames.ToArray();

        private static AdventureData Data => AdventureFixture.Data;

        private static string Fixture(string name) => RunFixture.Find("Tests", "EditMode", "Save", "Fixtures", name);

        /// <summary>모든 전투를 이긴 것으로 치고 끝까지 민 모험. 차례마다 onStep 을 부른다.</summary>
        private static AdventureSession Won(int seed, int challenge = 0, Action<AdventureSession> onStep = null)
        {
            var session = AdventurePilot.Play(new AdventureSession(Data, AdventureFixture.Start, seed, challenge), AdventurePilot.RandomChoice(seed), AdventurePilot.FakeWin(), onStep);
            Assert.AreEqual(AdventurePhase.Won, session.Phase);
            return session;
        }

        /// <summary>차례마다 게임처럼 저장 내용에 모험을 담아 가며 끝까지 민 것. 마지막 저장 내용을 준다.</summary>
        private static SaveData PlayAndKeep(SaveData start, int seed, int challenge)
        {
            var saved = start;
            var won = Won(seed, challenge, s => saved = saved.WithAdventure(s.State));
            return saved.WithAdventure(won.State);
        }

        [Test]
        public void WonAdventure_RaisesTheRecordOnce()
        {
            var saved = PlayAndKeep(Meta(), 3, 0);

            Assert.AreEqual(0, saved.Progress.ClearedOf("ch_1"));
            Assert.IsTrue(saved.Run.RaisedRecord);
            Assert.AreEqual(1, saved.Progress.Cleared.Count);
        }

        [Test]
        public void SavingTheWonAdventureAgain_KeepsTheRecordAndTheFlag()
        {
            var saved = PlayAndKeep(Meta(), 3, 0);
            var won = saved.Run.Adventure;

            // 결과 창에서 설정을 바꾸거나 다시 저장해도 같다.
            var again = saved.WithSettings(new GameSettings(2, false)).WithAdventure(won).WithAdventure(won);
            Assert.IsTrue(again.Run.RaisedRecord);
            Assert.AreEqual(0, again.Progress.ClearedOf("ch_1"));

            // 파일로 쓰고 읽어도 같다(껐다 켠 뒤).
            var read = SaveFormat.Current.Read(SaveFormat.Current.Write(again));
            Assert.IsTrue(read.Run.RaisedRecord);
            Assert.AreEqual(0, read.Progress.ClearedOf("ch_1"));
            Assert.IsTrue(read.WithAdventure(read.Run.Adventure).Run.RaisedRecord);
        }

        [Test]
        public void WinningAgainAtTheSameOrALowerLevel_DoesNotRaise()
        {
            var first = PlayAndKeep(Meta(), 3, 1).WithAdventure(null);
            Assert.AreEqual(1, first.Progress.ClearedOf("ch_1"));

            var same = PlayAndKeep(first, 5, 1);
            Assert.IsFalse(same.Run.RaisedRecord);
            Assert.AreEqual(1, same.Progress.ClearedOf("ch_1"));

            var lower = PlayAndKeep(first, 5, 0);
            Assert.IsFalse(lower.Run.RaisedRecord);
            Assert.AreEqual(1, lower.Progress.ClearedOf("ch_1"), "the record does not go down");

            var higher = PlayAndKeep(first, 5, 2);
            Assert.IsTrue(higher.Run.RaisedRecord);
            Assert.AreEqual(2, higher.Progress.ClearedOf("ch_1"));
        }

        [Test]
        public void LostAndAbandonedAdventures_DoNotRecord()
        {
            var session = new AdventureSession(Data, AdventureFixture.Start, 9, 1);
            var saved = Meta().WithAdventure(session.State);
            session.Abandon();
            saved = saved.WithAdventure(session.State);

            Assert.IsNull(saved.Progress.ClearedOf("ch_1"));
            Assert.IsFalse(saved.Run.RaisedRecord);
        }

        [Test]
        public void ClosingTheResult_KeepsTheRecord()
        {
            var saved = PlayAndKeep(Meta(), 3, 0).WithAdventure(null);

            Assert.IsNull(saved.Run);
            Assert.AreEqual(0, saved.Progress.ClearedOf("ch_1"));
            Assert.AreEqual(0, SaveFormat.Current.Read(SaveFormat.Current.Write(saved)).Progress.ClearedOf("ch_1"));
        }

        /// <summary>이긴 순간 저장하고 껐다 켜서 다시 저장해도 기록이 빠지거나 두 번 되지 않는다(저장소를 거친다).</summary>
        [Test]
        public void WonAdventureThroughTheStore_IsRecordedOnceAcrossRestarts()
        {
            var storage = new MemoryStorage();
            var load = new SaveStore(storage).Load(null, Data);
            var saved = Meta();
            var won = Won(3, 0, s =>
            {
                saved = saved.WithAdventure(s.State);
                Assert.IsTrue(load.Save(saved).Succeeded);
            });
            saved = saved.WithAdventure(won.State);
            Assert.IsTrue(load.Save(saved).Succeeded);

            for (var restart = 0; restart < 3; restart++)
            {
                var again = new SaveStore(storage).Load(null, Data);
                Assert.AreEqual(AdventurePhase.Won, again.Adventure.Phase);
                Assert.IsTrue(again.Data.Run.RaisedRecord);
                Assert.AreEqual(0, again.Data.Progress.ClearedOf("ch_1"));
                Assert.IsTrue(again.Save(again.Data.WithAdventure(again.Adventure.State)).Succeeded);
            }

            var home = new SaveStore(storage).Load(null, Data);
            Assert.IsTrue(home.Save(home.Data.WithAdventure(null)).Succeeded);
            var after = new SaveStore(storage).Load(null, Data);
            Assert.IsNull(after.Adventure);
            Assert.AreEqual(0, after.Data.Progress.ClearedOf("ch_1"));
        }

        /// <summary>게임이 바뀌어 모험을 잇지 못해도 런만 버리고 기록은 지킨다(11 규칙 7-7).</summary>
        [Test]
        public void ProgressSurvives_WhenTheRunCannotBeResumed()
        {
            var storage = new MemoryStorage();
            var saved = PlayAndKeep(Meta(), 3, 0).WithAdventure(new AdventureSession(Data, AdventureFixture.Start, 11).State);
            Put(storage, Slots[0], saved, 1);
            var other = new AdventureFixture { Chapter = AdventureFixture.Replace(AdventureFixture.Text("Adventure", "chapter-1.json"), "\"ch_1\"", "\"ch_other\"") }.Read();

            var load = new SaveStore(storage).Load(null, other);
            Assert.IsNull(load.Adventure);
            Assert.AreEqual(0, load.Data.Progress.ClearedOf("ch_1"));
        }

        [Test]
        public void Progress_IsWrittenAsAListInChapterOrder()
        {
            var progress = AdventureProgress.Empty.WithWin("ch_b", 2).WithWin("ch_a", 0).WithWin("ch_b", 1);
            var json = Json(Meta());
            StringAssert.Contains("\"progress\": {\n    \"challenges\": []\n  },", json);

            var with = Json(new SaveData(Meta().Settings, Meta().Characters, Meta().Pets, null, progress));
            var a = with.IndexOf("\"chapterId\": \"ch_a\"", StringComparison.Ordinal);
            var b = with.IndexOf("\"chapterId\": \"ch_b\"", StringComparison.Ordinal);
            Assert.That(a, Is.GreaterThan(0).And.LessThan(b));
            Assert.AreEqual(2, SaveFormat.Current.Read(Encoding.UTF8.GetBytes(with)).Progress.ClearedOf("ch_b"));
        }

        [Test]
        public void BadProgressAndRecordFlags_AreBadShape()
        {
            var won = PlayAndKeep(Meta(), 3, 0);
            var json = Json(won);

            void Bad(string from, string to, string message)
            {
                var e = Assert.Throws<SaveFormatException>(() => SaveFormat.Current.Read(Encoding.UTF8.GetBytes(Reseal(AdventureFixture.Replace(json, from, to)))));
                Assert.AreEqual(SaveProblem.BadShape, e.Problem, e.Message);
                StringAssert.Contains(message, e.Message);
            }

            Bad("\"cleared\": 0", "\"cleared\": -1", "cleared must be 0 or more");
            Bad("\"chapterId\": \"ch_1\",\n        \"cleared\": 0", "\"chapterId\": \"ch_0\",\n        \"cleared\": 0", "does not hold it");
            Bad("\"phase\": \"Won\"", "\"phase\": \"Lost\"", "only a won adventure raises the record");

            var trial = Json(Meta().WithRun(SavedRun.Of(RunFixture.WinAll(RunFixture.TrialWithoutPetsData, 3, untilBattle: 2))));
            var e2 = Assert.Throws<SaveFormatException>(() => SaveFormat.Current.Read(Encoding.UTF8.GetBytes(Reseal(AdventureFixture.Replace(trial, "\"raisedRecord\": false", "\"raisedRecord\": true")))));
            Assert.AreEqual(SaveProblem.BadShape, e2.Problem, e2.Message);
        }

        // ---------------------------------------------------------------- 옛 버전

        /// <summary>버전 2 로 쓴 파일(도전 단계 기록이 없던 때). 지금 형식의 옮기기로 읽는다.</summary>
        private static byte[] Version2(SaveData data, int seq = 1) => new SaveFormat(2, new[] { SaveFormat.FromVersion1 }).Write(data, seq);

        [Test]
        public void FrozenVersion2Adventure_MigratesWithNoRecordAndResumes()
        {
            var file = SaveFormat.Current.ReadFile(File.ReadAllBytes(Fixture("save-v2-adventure.json")));
            Assert.AreEqual(0, file.Data.Progress.Cleared.Count);
            Assert.IsFalse(file.Data.Run.RaisedRecord);
            Assert.AreEqual(0, file.Data.Run.Adventure.Challenge);
            var resumed = file.Data.Run.Resume(null, Data);
            Assert.IsTrue(resumed.Succeeded, resumed.Problem);
        }

        [Test]
        public void Version2WonAdventure_IsRecordedWhenMigrated()
        {
            var won = Won(3);
            var file = SaveFormat.Current.ReadFile(Version2(Meta().WithRun(SavedRun.Of(won)), 4));

            Assert.AreEqual(4, file.Seq);
            Assert.AreEqual(0, file.Data.Progress.ClearedOf("ch_1"));
            Assert.IsTrue(file.Data.Run.RaisedRecord);
            Assert.AreEqual(AdventurePhase.Won, file.Data.Run.Adventure.Phase);
        }

        [Test]
        public void Version2InProgressAdventure_IsNotRecorded()
        {
            var session = new AdventureSession(Data, AdventureFixture.Start, 5);
            var file = SaveFormat.Current.ReadFile(Version2(Meta().WithRun(SavedRun.Of(session))));
            Assert.AreEqual(0, file.Data.Progress.Cleared.Count);
            Assert.IsFalse(file.Data.Run.RaisedRecord);
        }

        [Test]
        public void Version2FileWithAChangedValue_IsChecksumMismatch()
        {
            var text = File.ReadAllText(Fixture("save-v2-adventure.json"));
            var changed = AdventureFixture.Replace(text, "\"speed\": 3", "\"speed\": 2");
            var e = Assert.Throws<SaveFormatException>(() => SaveFormat.Current.Read(Encoding.UTF8.GetBytes(changed)));
            Assert.AreEqual(SaveProblem.ChecksumMismatch, e.Problem, e.Message);
        }

        [Test]
        public void Version2FileWithProgress_IsBadShape()
        {
            var text = Encoding.UTF8.GetString(Version2(Meta()));
            var changed = AdventureFixture.Replace(text, "\"run\": null", "\"progress\": {\"challenges\": []},\n  \"run\": null");
            var e = Assert.Throws<SaveFormatException>(() => SaveFormat.Current.Read(Encoding.UTF8.GetBytes(changed)));
            Assert.AreEqual(SaveProblem.BadShape, e.Problem, e.Message);
        }

        [Test]
        public void FrozenVersion1File_IsMigratedToTheLatestVersion()
        {
            var file = SaveFormat.Current.ReadFile(File.ReadAllBytes(Fixture("save-v1.json")));
            Assert.AreEqual(0, file.Data.Progress.Cleared.Count);
            StringAssert.Contains("\"version\": " + SaveFormat.LatestVersion + ",", Encoding.UTF8.GetString(SaveFormat.Current.Write(file.Data, file.Seq)));
        }

        /// <summary>
        /// 버전 3 으로 쓴 파일을 얼려 둔 것. 하나는 도전 1 단계로 첫 스테이지를 가는 중이고 챕터 1 을 보통으로 깬 기록이 있다.
        /// 다른 하나는 보통으로 이겨 결과 창에 있는 모험(기록을 올렸다)이다. 형식을 바꿔도 계속 읽혀야 한다.
        /// </summary>
        [Test]
        public void FrozenVersion3Files_AreStillRead()
        {
            var going = SaveFormat.Current.ReadFile(File.ReadAllBytes(Fixture("save-v3-challenge.json")));
            Assert.AreEqual(0, going.Data.Progress.ClearedOf("ch_1"));
            Assert.AreEqual(1, going.Data.Run.Adventure.Challenge);
            Assert.IsFalse(going.Data.Run.RaisedRecord);
            var resumed = going.Data.Run.Resume(null, Data);
            Assert.IsTrue(resumed.Succeeded, resumed.Problem);
            Assert.AreEqual(1, resumed.Adventure.Challenge.Level);

            var won = SaveFormat.Current.ReadFile(File.ReadAllBytes(Fixture("save-v3-won.json")));
            Assert.AreEqual(0, won.Data.Progress.ClearedOf("ch_1"));
            Assert.IsTrue(won.Data.Run.RaisedRecord);
            Assert.AreEqual(AdventurePhase.Won, won.Data.Run.Adventure.Phase);
            Assert.IsTrue(won.Data.Run.Resume(null, Data).Succeeded);
        }
    }
}
