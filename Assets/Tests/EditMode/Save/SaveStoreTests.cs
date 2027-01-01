using System;
using System.IO;
using System.Linq;
using System.Text;
using DungeonGO2.Run;
using DungeonGO2.Battle;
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
            var load = new SaveStore(new MemoryStorage()).Load(RunFixture.Trial);
            Assert.IsNull(load.Data);
            CollectionAssert.IsEmpty(load.Notices);
            CollectionAssert.IsEmpty(load.Unreadable);
            Assert.IsNull(load.Run);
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
            var load = new SaveStore(storage).Load(RunFixture.Trial);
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

                var load = new SaveStore(storage).Load(RunFixture.Trial);
                Assert.That(Json(load.Data), Is.EqualTo(Json(Second)).Or.EqualTo(Json(Third)), "crash at " + crashAt);
                CollectionAssert.IsEmpty(load.Notices, "crash at " + crashAt);
                // 지금 저장이 그대로 있는 동안 꺼지면 그 쓰기는 없던 것이다. 지금 저장을 옮긴 뒤에 꺼지면 다 쓴 임시 파일이 새 저장이다.
                Assert.AreEqual(crashAt == count ? Json(Third) : Json(Second), Json(load.Data), "crash at " + crashAt);

                new SaveStore(storage).Save(First);
                Assert.AreEqual(Json(First), Json(new SaveStore(storage).Load(RunFixture.Trial).Data), "save after crash at " + crashAt);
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
            var load = new SaveStore(storage).Load(RunFixture.Trial);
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

            var load = new SaveStore(storage).Load(RunFixture.Trial);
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
            Assert.AreEqual(Json(Third), Json(new SaveStore(storage).Load(RunFixture.Trial).Data));
        }

        [Test]
        public void BothUnreadable_StartsOverAndKeepsBothFiles()
        {
            var storage = new MemoryStorage();
            storage.Files["save.unreadable-1.json"] = Encoding.UTF8.GetBytes("older");
            storage.Files[SaveStore.MainName] = Encoding.UTF8.GetBytes("{broken");
            storage.Files[SaveStore.PreviousName] = new byte[0];

            var load = new SaveStore(storage).Load(RunFixture.Trial);
            Assert.IsNull(load.Data);
            Assert.AreEqual(SaveNoticeKind.StartedOver, load.Notices.Single().Kind);
            CollectionAssert.AreEqual(new[] { "save.unreadable-2.json", "save.unreadable-3.json" }, load.Unreadable.Select(file => file.KeptAs));
            Assert.AreEqual("older", storage.Text("save.unreadable-1.json"));
            Assert.AreEqual("{broken", storage.Text("save.unreadable-2.json"));
            Assert.AreEqual(0, storage.Files["save.unreadable-3.json"].Length);
            StringAssert.Contains("save.unreadable-2.json", load.Notices.Single().Detail);

            new SaveStore(storage).Save(First);
            Assert.AreEqual(Json(First), Json(new SaveStore(storage).Load(RunFixture.Trial).Data));
        }

        [Test]
        public void OnlyAnUnreadablePrevious_StartsOver()
        {
            var storage = new MemoryStorage();
            storage.Files[SaveStore.PreviousName] = Encoding.UTF8.GetBytes("[1, 2");
            var load = new SaveStore(storage).Load(RunFixture.Trial);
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

            var load = new SaveStore(storage).Load(RunFixture.Trial);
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

            var load = new SaveStore(storage).Load(RunFixture.Trial);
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
                      "\"characters\": {\"owned\": [], \"selectedId\": null}, \"pets\": {\"owned\": [], \"slots\": [null, null, null]}, \"run\": null}";
            storage.Files[SaveStore.MainName] = Encoding.UTF8.GetBytes(old);
            var format = new SaveFormat(1, new[] { new SaveMigration(0, root => root) });

            var load = new SaveStore(storage, format).Load(RunFixture.Trial);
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
            var load = new SaveStore(storage).Load(RunFixture.Trial);
            Assert.IsNull(load.Run);
            new SaveStore(storage).Save(load.Data);
            Assert.AreEqual(Json(Meta()), Json(new SaveStore(storage).Load(RunFixture.Trial).Data));
        }

        /// <summary>
        /// 지금 저장은 읽히지만 그 런이 런 규칙에 맞지 않고(HP -1, 손상) 바로 앞 저장의 같은 런은 이어지면, 런만 바로 앞 것으로 돌아간다.
        /// 런 밖 상태는 지금 저장의 것이고, 지금 저장의 내용은 옆에 한 벌 남는다.
        /// </summary>
        [Test]
        public void RunThatDoesNotFitInMain_TakesTheRunFromThePrevious()
        {
            var storage = new MemoryStorage();
            new SaveStore(storage).Save(Third);
            new SaveStore(storage).Save(Third.WithSettings(new GameSettings(2, false)));
            var hp = "\"hp\": " + Third.Run.State.Hp + ",";
            var broken = storage.Text(SaveStore.MainName).Replace(hp, "\"hp\": -1,");
            Assert.AreNotEqual(storage.Text(SaveStore.MainName), broken);
            storage.Files[SaveStore.MainName] = Encoding.UTF8.GetBytes(broken);

            var load = new SaveStore(storage).Load(RunFixture.Trial);
            Assert.IsNotNull(load.Run);
            Assert.AreEqual(Json(Third.WithSettings(new GameSettings(2, false))), Json(load.Data));
            Assert.AreEqual(SaveNoticeKind.RestoredPrevious, load.Notices.Single().Kind);
            var kept = load.Unreadable.Single();
            Assert.AreEqual(SaveProblem.RunDoesNotFit, kept.Problem);
            Assert.AreEqual(broken, storage.Text(kept.KeptAs));
            Assert.AreEqual(broken, storage.Text(SaveStore.MainName));

            new SaveStore(storage).Save(load.Data);
            Assert.AreEqual(Json(load.Data), Json(new SaveStore(storage).Load(RunFixture.Trial).Data));
        }

        /// <summary>바로 앞 저장이 없을 때 런이 깨진 저장은 런만 버리고, 원래 내용을 옆에 한 벌 남긴다. 다음 저장들이 돌아도 그 한 벌은 남는다.</summary>
        [Test]
        public void RunThatDoesNotFitWithoutAPrevious_IsDiscardedAndKept()
        {
            var storage = new MemoryStorage();
            new SaveStore(storage).Save(Third);
            var broken = storage.Text(SaveStore.MainName).Replace("\"hp\": " + Third.Run.State.Hp + ",", "\"hp\": -1,");
            storage.Files[SaveStore.MainName] = Encoding.UTF8.GetBytes(broken);

            var load = new SaveStore(storage).Load(RunFixture.Trial);
            Assert.IsNull(load.Run);
            Assert.AreEqual(Json(Meta()), Json(load.Data));
            Assert.AreEqual(SaveNoticeKind.RunDiscarded, load.Notices.Single().Kind);
            var kept = load.Unreadable.Single().KeptAs;
            new SaveStore(storage).Save(load.Data);
            new SaveStore(storage).Save(load.Data);
            Assert.AreEqual(broken, storage.Text(kept));
        }

        /// <summary>
        /// 지금 저장의 런이 데이터에서 빠진 카드를 가졌고 바로 앞 저장(첫 전투 전)의 런은 이어지면, 런만 바로 앞 것으로 돌아가고
        /// 지금 저장의 캐릭터·펫·설정은 그대로다.
        /// </summary>
        [Test]
        public void RemovedCardInTheLatestRun_KeepsTheLatestMeta()
        {
            var run = new RunSession(RunFixture.Trial, 7);
            var before = SavedRun.Of(run);
            Step(run);
            Step(run);
            var picked = run.Owned.Single().AugmentId;
            var storage = new MemoryStorage();
            new SaveStore(storage).Save(SaveData.Empty.WithRun(before));
            new SaveStore(storage).Save(Meta().WithRun(SavedRun.Of(run)));

            var fewer = new RunFixture { Augments = new RunFixture().Augments.Replace("\"id\": \"" + picked + "\"", "\"id\": \"" + picked + "_gone\"") }.Read();
            var load = new SaveStore(storage).Load(fewer);
            Assert.IsNotNull(load.Run);
            Assert.AreEqual(RunPhase.Battle, load.Run.Phase);
            Assert.AreEqual(0, load.Run.State.BattleIndex);
            Assert.AreEqual(Json(Meta()), Json(load.Data.WithRun(null)));
            Assert.AreEqual(SaveNoticeKind.RestoredPrevious, load.Notices.Single().Kind);
        }

        /// <summary>더 오래된 저장의 런이 다른 런(앞서 끝낸 런)이면 되살리지 않고 런을 버린다.</summary>
        [Test]
        public void OlderSaveOfAnotherRun_IsNotRevived()
        {
            var storage = new MemoryStorage();
            var other = Meta().WithRun(SavedRun.Of(RunFixture.WinAll(RunFixture.Trial, 11, untilBattle: 1)));
            new SaveStore(storage).Save(other);
            new SaveStore(storage).Save(Third.WithRun(new SavedRun("old_run", Third.Run.State)));

            var load = new SaveStore(storage).Load(RunFixture.Trial);
            Assert.IsNull(load.Run);
            Assert.AreEqual(SaveNoticeKind.RunDiscarded, load.Notices.Single().Kind);
        }

        /// <summary>지금 저장과 바로 앞 저장의 런을 모두 잇지 못하면(게임 데이터가 바뀜) 지금 저장에서 런만 비운다. 두 파일은 자리에 있다.</summary>
        [Test]
        public void RunThatFitsNowhere_IsDiscardedFromTheLatestSave()
        {
            var storage = new MemoryStorage();
            var old = Third.WithRun(new SavedRun("old_run", Third.Run.State));
            new SaveStore(storage).Save(old);
            new SaveStore(storage).Save(old.WithSettings(new GameSettings(2, false)));

            var load = new SaveStore(storage).Load(RunFixture.Trial);
            Assert.AreEqual(SaveStore.MainName, load.Source);
            Assert.IsNull(load.Run);
            Assert.IsNull(load.Data.Run);
            Assert.AreEqual(2, load.Data.Settings.Speed);
            Assert.AreEqual(SaveNoticeKind.RunDiscarded, load.Notices.Single().Kind);
            Assert.IsTrue(load.Unreadable.All(file => file.Problem == SaveProblem.RunDoesNotFit));
            Assert.IsTrue(storage.Exists(SaveStore.MainName) && storage.Exists(SaveStore.PreviousName));
        }

        /// <summary>런 데이터 없이 읽으면 런을 잇지 않고 저장한 그대로 둔다.</summary>
        [Test]
        public void WithoutRunData_KeepsTheSavedRun()
        {
            var storage = new MemoryStorage();
            new SaveStore(storage).Save(Third);
            var load = new SaveStore(storage).Load(null);
            Assert.IsNull(load.Run);
            Assert.AreEqual(Json(Third), Json(load.Data));
            CollectionAssert.IsEmpty(load.Notices);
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
                var load = new SaveStore(new FileSaveStorage(folder)).Load(RunFixture.Trial);
                Assert.AreEqual(Json(Third), Json(load.Data));
                Assert.IsNotNull(load.Run);

                File.WriteAllText(Path.Combine(folder, SaveStore.MainName), "{\"format\"");
                load = new SaveStore(new FileSaveStorage(folder)).Load(RunFixture.Trial);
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
