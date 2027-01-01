using System;
using System.IO;
using System.Linq;
using System.Text;
using DungeonGO2.Run;
using DungeonGO2.Save;
using DungeonGO2.Tests.EditMode.Run;
using NUnit.Framework;
using static DungeonGO2.Tests.EditMode.Save.SaveTestKit;

namespace DungeonGO2.Tests.EditMode.Save
{
    /// <summary>저장 파일과 바로 앞 저장, 쓰다 꺼짐, 읽지 못한 파일 남기기.</summary>
    public sealed class SaveStoreTests
    {
        private static SaveData First => Meta();
        private static SaveData Second => Meta().WithSettings(new GameSettings(1, false));
        private static SaveData Third => Meta().WithRun(SavedRun.Of(RunFixture.WinAll(RunFixture.Trial, 3, untilBattle: 2)));

        [Test]
        public void NothingSaved_LoadsNothingWithoutNotice()
        {
            var load = new SaveStore(new MemoryStorage()).Load();
            Assert.IsNull(load.Data);
            CollectionAssert.IsEmpty(load.Notices);
            CollectionAssert.IsEmpty(load.Unreadable);
            Assert.IsNull(load.ResumeRun(RunFixture.Trial));
        }

        [Test]
        public void Save_KeepsTheSaveBefore()
        {
            var storage = new MemoryStorage();
            var store = new SaveStore(storage);
            store.Save(First);
            store.Save(Second);
            store.Save(Third);
            CollectionAssert.AreEquivalent(new[] { SaveStore.MainName, SaveStore.PreviousName }, storage.Files.Keys);
            Assert.AreEqual(Json(Third), storage.Text(SaveStore.MainName));
            Assert.AreEqual(Json(Second), storage.Text(SaveStore.PreviousName));
            var load = new SaveStore(storage).Load();
            Assert.AreEqual(Json(Third), Json(load.Data));
            Assert.AreEqual(SaveStore.MainName, load.Source);
            CollectionAssert.IsEmpty(load.Notices);
        }

        /// <summary>
        /// 저장의 모든 동작마다 그 동작에서 꺼져 본다. 다음에 켜면 새 저장이나 바로 앞 저장이 알림 없이 읽히고,
        /// 그 뒤의 저장과 읽기도 제대로 된다.
        /// </summary>
        [Test]
        public void CrashAtEveryOperation_LeavesTheNewOrTheOldSave()
        {
            var probe = new MemoryStorage();
            new SaveStore(probe).Save(First);
            new SaveStore(probe).Save(Second);
            var before = probe.Operations;
            new SaveStore(probe).Save(Third);
            var count = probe.Operations - before;
            Assert.AreEqual(4, count, "write the temp, delete the previous, move the main, move the temp");

            for (var crashAt = 1; crashAt <= count; crashAt++)
            {
                var storage = new MemoryStorage();
                new SaveStore(storage).Save(First);
                new SaveStore(storage).Save(Second);
                storage.CrashAt = storage.Operations + crashAt;
                Assert.Throws<Crash>(() => new SaveStore(storage).Save(Third), "crash at " + crashAt);
                storage.CrashAt = null;

                var load = new SaveStore(storage).Load();
                Assert.That(Json(load.Data), Is.EqualTo(Json(Second)).Or.EqualTo(Json(Third)), "crash at " + crashAt);
                CollectionAssert.IsEmpty(load.Notices, "crash at " + crashAt);
                // 지금 저장이 그대로 있는 동안 꺼지면 그 쓰기는 없던 것이다. 지금 저장을 옮긴 뒤에 꺼지면 다 쓴 임시 파일이 새 저장이다.
                Assert.AreEqual(crashAt == count ? Json(Third) : Json(Second), Json(load.Data), "crash at " + crashAt);

                new SaveStore(storage).Save(First);
                Assert.AreEqual(Json(First), Json(new SaveStore(storage).Load().Data), "save after crash at " + crashAt);
                Assert.IsFalse(storage.Exists(SaveStore.TempName));
            }
        }

        /// <summary>처음 저장이 꺼지면 바로 앞 저장이 없어도 파일이 없는 것과 같다.</summary>
        [Test]
        public void CrashInTheFirstSave_LoadsNothing()
        {
            var storage = new MemoryStorage { CrashAt = 1 };
            Assert.Throws<Crash>(() => new SaveStore(storage).Save(First));
            storage.CrashAt = null;
            var load = new SaveStore(storage).Load();
            Assert.IsNull(load.Data);
            CollectionAssert.IsEmpty(load.Notices);
        }

        [TestCase("", SaveProblem.Empty)]
        [TestCase("{\"format\": \"dungeongo2-save\", \"vers", SaveProblem.NotJson)]
        [TestCase("{\"format\": \"other\"}", SaveProblem.NotASave)]
        [TestCase("{\"format\": \"dungeongo2-save\", \"version\": 99}", SaveProblem.NewerVersion)]
        [TestCase("{\"format\": \"dungeongo2-save\", \"version\": 0}", SaveProblem.UnsupportedVersion)]
        [TestCase("{\"format\": \"dungeongo2-save\", \"version\": 1}", SaveProblem.BadShape)]
        public void UnreadableMain_GoesBackToThePreviousAndKeepsTheFile(string main, SaveProblem problem)
        {
            var storage = new MemoryStorage();
            new SaveStore(storage).Save(First);
            new SaveStore(storage).Save(Second);
            storage.Files[SaveStore.MainName] = Encoding.UTF8.GetBytes(main);

            var load = new SaveStore(storage).Load();
            Assert.AreEqual(Json(First), Json(load.Data));
            Assert.AreEqual(SaveStore.PreviousName, load.Source);
            Assert.AreEqual(SaveNoticeKind.RestoredPrevious, load.Notices.Single().Kind);
            var kept = load.Unreadable.Single();
            Assert.AreEqual(problem, kept.Problem);
            Assert.AreEqual("save.unreadable-1.json", kept.KeptAs);
            Assert.AreEqual(main, storage.Text(kept.KeptAs));
            Assert.IsFalse(storage.Exists(SaveStore.MainName));

            // 다음 저장은 깨진 파일을 바로 앞 저장 자리에 밀어 넣지 않는다.
            new SaveStore(storage).Save(Third);
            Assert.AreEqual(Json(First), storage.Text(SaveStore.PreviousName));
            Assert.AreEqual(Json(Third), Json(new SaveStore(storage).Load().Data));
        }

        [Test]
        public void BothUnreadable_StartsOverAndKeepsBothFiles()
        {
            var storage = new MemoryStorage();
            storage.Files["save.unreadable-1.json"] = Encoding.UTF8.GetBytes("older");
            storage.Files[SaveStore.MainName] = Encoding.UTF8.GetBytes("{broken");
            storage.Files[SaveStore.PreviousName] = new byte[0];

            var load = new SaveStore(storage).Load();
            Assert.IsNull(load.Data);
            Assert.AreEqual(SaveNoticeKind.StartedOver, load.Notices.Single().Kind);
            CollectionAssert.AreEqual(new[] { "save.unreadable-2.json", "save.unreadable-3.json" }, load.Unreadable.Select(file => file.KeptAs));
            Assert.AreEqual("older", storage.Text("save.unreadable-1.json"));
            Assert.AreEqual("{broken", storage.Text("save.unreadable-2.json"));
            Assert.AreEqual(0, storage.Files["save.unreadable-3.json"].Length);
            StringAssert.Contains("save.unreadable-2.json", load.Notices.Single().Detail);

            new SaveStore(storage).Save(First);
            Assert.AreEqual(Json(First), Json(new SaveStore(storage).Load().Data));
        }

        [Test]
        public void OnlyAnUnreadablePrevious_StartsOver()
        {
            var storage = new MemoryStorage();
            storage.Files[SaveStore.PreviousName] = Encoding.UTF8.GetBytes("[1, 2");
            var load = new SaveStore(storage).Load();
            Assert.IsNull(load.Data);
            Assert.AreEqual(SaveNoticeKind.StartedOver, load.Notices.Single().Kind);
            Assert.AreEqual(SaveProblem.NotJson, load.Unreadable.Single().Problem);
        }

        /// <summary>지금 저장을 읽지 못해도 온전한 임시 파일이 있으면 그것이 가장 새 저장이다. 잃은 것이 없어 알리지 않는다.</summary>
        [Test]
        public void UnreadableMainWithAWholeTemp_UsesTheTemp()
        {
            var storage = new MemoryStorage();
            new SaveStore(storage).Save(First);
            storage.Files[SaveStore.TempName] = SaveFormat.Current.Write(Second);
            storage.Files[SaveStore.MainName] = Encoding.UTF8.GetBytes("{");

            var load = new SaveStore(storage).Load();
            Assert.AreEqual(Json(Second), Json(load.Data));
            CollectionAssert.IsEmpty(load.Notices);
            Assert.AreEqual(Json(Second), storage.Text(SaveStore.MainName));
            Assert.IsFalse(storage.Exists(SaveStore.TempName));
            Assert.AreEqual("{", storage.Text(load.Unreadable.Single().KeptAs));
        }

        /// <summary>더 새 버전의 파일은 지우거나 덮어쓰지 않고 남긴 뒤 바로 앞 저장으로 잇는다.</summary>
        [Test]
        public void NewerMain_IsKeptAndThePreviousIsUsed()
        {
            var storage = new MemoryStorage();
            new SaveStore(storage).Save(First);
            new SaveStore(storage).Save(Second);
            var newer = storage.Text(SaveStore.MainName).Replace("\"version\": 1,", "\"version\": 2,");
            storage.Files[SaveStore.MainName] = Encoding.UTF8.GetBytes(newer);

            var load = new SaveStore(storage).Load();
            Assert.AreEqual(Json(First), Json(load.Data));
            Assert.AreEqual(SaveProblem.NewerVersion, load.Unreadable.Single().Problem);
            Assert.AreEqual(newer, storage.Text(load.Unreadable.Single().KeptAs));
        }

        /// <summary>옛 버전의 저장은 옮겨 읽고, 다음 저장이 새 형식으로 쓰며 옛 파일은 바로 앞 저장으로 남는다.</summary>
        [Test]
        public void OldMain_IsMigratedAndKeptAsThePrevious()
        {
            var storage = new MemoryStorage();
            var old = "{\"format\": \"dungeongo2-save\", \"version\": 0, \"settings\": {\"speed\": 2, \"autoBattle\": false}, " +
                      "\"characters\": {\"owned\": {}, \"selectedId\": null}, \"pets\": {\"owned\": [], \"slots\": [null, null, null]}, \"run\": null}";
            storage.Files[SaveStore.MainName] = Encoding.UTF8.GetBytes(old);
            var format = new SaveFormat(1, new[] { new SaveMigration(0, root => root) });

            var load = new SaveStore(storage, format).Load();
            Assert.AreEqual(2, load.Data.Settings.Speed);
            CollectionAssert.IsEmpty(load.Notices);
            new SaveStore(storage, format).Save(load.Data);
            Assert.AreEqual(old, storage.Text(SaveStore.PreviousName));
            StringAssert.Contains("\"version\": 1,", storage.Text(SaveStore.MainName));
        }

        /// <summary>런을 버려도 캐릭터·펫·설정은 남고, 다음 저장에는 런이 없다.</summary>
        [Test]
        public void DiscardedRun_IsGoneFromTheNextSave()
        {
            var storage = new MemoryStorage();
            new SaveStore(storage).Save(Third.WithRun(new SavedRun("old_run", Third.Run.State)));
            var load = new SaveStore(storage).Load();
            Assert.IsNull(load.ResumeRun(RunFixture.Trial));
            new SaveStore(storage).Save(load.Data);
            Assert.AreEqual(Json(Meta()), Json(new SaveStore(storage).Load().Data));
        }

        /// <summary>기기에서 쓰는 파일 저장소로 실제 폴더에 쓰고 읽는다.</summary>
        [Test]
        public void FileStorage_SavesAndLoadsInAFolder()
        {
            var folder = Path.Combine(Path.GetTempPath(), "dungeongo2-save-" + Guid.NewGuid().ToString("N"));
            try
            {
                var store = new SaveStore(new FileSaveStorage(folder));
                store.Save(First);
                store.Save(Third);
                CollectionAssert.AreEquivalent(new[] { SaveStore.MainName, SaveStore.PreviousName }, Directory.GetFiles(folder).Select(Path.GetFileName));
                var load = new SaveStore(new FileSaveStorage(folder)).Load();
                Assert.AreEqual(Json(Third), Json(load.Data));
                Assert.IsNotNull(load.ResumeRun(RunFixture.Trial));

                File.WriteAllText(Path.Combine(folder, SaveStore.MainName), "{\"format\"");
                load = new SaveStore(new FileSaveStorage(folder)).Load();
                Assert.AreEqual(Json(First), Json(load.Data));
                Assert.IsTrue(File.Exists(Path.Combine(folder, "save.unreadable-1.json")));
                Assert.Throws<ArgumentException>(() => new FileSaveStorage(folder).Read("../outside.json"));
            }
            finally
            {
                if (Directory.Exists(folder)) Directory.Delete(folder, true);
            }
        }
    }
}
