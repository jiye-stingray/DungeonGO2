using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using DungeonGO2.Run;
using DungeonGO2.Save;
using DungeonGO2.Tests.EditMode.Run;
using NUnit.Framework;
using static DungeonGO2.Tests.EditMode.Save.SaveTestKit;

namespace DungeonGO2.Tests.EditMode.Save
{
    /// <summary>저장 칸 셋을 돌려 쓰기, 쓰다 꺼짐·실패·일부만 쓰임, 읽지 못한 칸 남기기.</summary>
    public sealed class SaveStoreTests
    {
        private static readonly string[] Slots = SaveStore.SlotNames.ToArray();

        private static SaveData First => Meta();
        private static SaveData Second => Meta().WithSettings(new GameSettings(1, false));
        private static SaveData Third => Meta().WithRun(SavedRun.Of(RunFixture.WinAll(RunFixture.TrialWithoutPetsData, 3, untilBattle: 2)));

        private static string Key(SaveLoad load) => (load.Data == null ? "null" : Json(load.Data)) + "|" + (load.Run == null ? "none" : Snapshot(load.Run));

        private static SaveLoad LoadTrial(ISaveStorage storage) => new SaveStore(storage).Load(RunFixture.TrialWithoutPetsData);

        [Test]
        public void NothingSaved_LoadsNothingWithoutNotice()
        {
            var load = LoadTrial(new MemoryStorage());
            Assert.IsNull(load.Data);
            Assert.IsNull(load.Run);
            Assert.IsNull(load.Source);
            CollectionAssert.IsEmpty(load.Notices);
            CollectionAssert.IsEmpty(load.Unreadable);
        }

        /// <summary>한 번 읽은 것으로 계속 저장하면 빈칸부터 채우고, 그다음은 가장 오래된 칸에 쓴다. 순번이 하나씩 는다.</summary>
        [Test]
        public void Saves_RotateThroughThreeSlots()
        {
            var storage = new MemoryStorage();
            var load = LoadTrial(storage);
            var saved = new[] { First, Second, Third, First.WithSettings(new GameSettings(4, true)) }.Select(data => load.Save(data)).ToList();
            Assert.IsTrue(saved.All(result => result.Succeeded));
            CollectionAssert.AreEqual(new[] { Slots[0], Slots[1], Slots[2], Slots[0] }, saved.Select(result => result.Slot));
            CollectionAssert.AreEquivalent(Slots, storage.Files.Keys);
            Assert.AreEqual(4, SaveFormat.Current.ReadFile(storage.Files[Slots[0]]).Seq);

            var again = LoadTrial(storage);
            Assert.AreEqual(Json(First.WithSettings(new GameSettings(4, true))), Json(again.Data));
            Assert.AreEqual(Slots[0], again.Source);
            CollectionAssert.IsEmpty(again.Notices);
        }

        /// <summary>읽기는 읽기만 한다. 깨진 칸, 런이 안 맞는 칸이 있어도 파일을 하나도 바꾸지 않는다.</summary>
        [Test]
        public void Load_WritesNothing()
        {
            var storage = Prepared(new[] { State.RunBroken, State.Broken, State.Whole }, 0);
            var before = storage.Dump();
            var load = LoadTrial(storage);
            Assert.IsNotNull(load.Data);
            Assert.AreEqual(before, storage.Dump());
        }

        // ---- 세 칸의 모든 조합 ----

        internal enum State { None, Whole, Broken, RunBroken }

        private static readonly State[] States = { State.None, State.Whole, State.Broken, State.RunBroken };

        /// <summary>순번 k 의 저장: 배속 k, 같은 런(시드 7)을 k-1 차례 나아간 것. 순번이 클수록 새 상태다.</summary>
        private static readonly Dictionary<int, string> ByOrder = new Dictionary<int, string>();

        private static string SaveJson(int seq)
        {
            if (ByOrder.TryGetValue(seq, out var json)) return json;
            var run = new RunSession(RunFixture.TrialWithoutPetsData, 7);
            for (var i = 1; i < seq; i++) Step(run);
            var data = Meta().WithSettings(new GameSettings(seq, false)).WithRun(SavedRun.Of(run));
            json = Encoding.UTF8.GetString(SaveFormat.Current.Write(data, seq));
            ByOrder[seq] = json;
            return json;
        }

        private static string WithHpMinusOne(string json)
        {
            var broken = new Regex("\"hp\": [0-9]+,").Replace(json, "\"hp\": -1,", 1);
            Assert.AreNotEqual(json, broken);
            return Reseal(broken);
        }

        /// <summary>칸 i 에 순번 (i + shift) % 3 + 1 의 저장을 그 상태로 둔다.</summary>
        private static MemoryStorage Prepared(IReadOnlyList<State> states, int shift)
        {
            var storage = new MemoryStorage();
            for (var i = 0; i < Slots.Length; i++)
            {
                var json = SaveJson((i + shift) % Slots.Length + 1);
                var bytes = Encoding.UTF8.GetBytes(json);
                switch (states[i])
                {
                    case State.Whole:
                        storage.Files[Slots[i]] = bytes;
                        break;
                    case State.Broken:
                        storage.Files[Slots[i]] = bytes.Take(bytes.Length / 2).ToArray();
                        break;
                    case State.RunBroken:
                        storage.Files[Slots[i]] = Encoding.UTF8.GetBytes(WithHpMinusOne(json));
                        break;
                }
            }

            return storage;
        }

        private static IEnumerable<(State[] States, int Shift)> Combinations()
        {
            foreach (var shift in new[] { 0, 1, 2 })
            foreach (var a in States)
            foreach (var b in States)
            foreach (var c in States)
                yield return (new[] { a, b, c }, shift);
        }

        internal enum Cell { None, Whole, Broken, RunMisfit, Changed, OtherRun }

        private static readonly Cell[] Cells = { Cell.None, Cell.Whole, Cell.Broken, Cell.RunMisfit, Cell.Changed, Cell.OtherRun };

        /// <summary>순번 k 의 다른 런(시드 8)을 k-1 차례 나아간 저장. 배속은 20 + k 다.</summary>
        private static string OtherRunJson(int seq)
        {
            var run = new RunSession(RunFixture.TrialWithoutPetsData, 8);
            for (var i = 1; i < seq; i++) Step(run);
            var data = Meta().WithSettings(new GameSettings(20 + seq, false)).WithRun(SavedRun.Of(run));
            return Encoding.UTF8.GetString(SaveFormat.Current.Write(data, seq));
        }

        private static readonly Dictionary<string, Dictionary<string, byte[]>> FilledFiles = new Dictionary<string, Dictionary<string, byte[]>>();

        /// <summary>칸 i 에 순번 (i + shift) % 3 + 1 의 저장을 그 상태로 둔다. 같은 배치의 내용은 한 번만 만든다.</summary>
        private static MemoryStorage Filled(IReadOnlyList<Cell> cells, int shift)
        {
            var key = string.Join(",", cells) + "/" + shift;
            if (!FilledFiles.TryGetValue(key, out var files)) FilledFiles[key] = files = Fill(cells, shift).Files;
            var storage = new MemoryStorage();
            foreach (var file in files) storage.Files[file.Key] = file.Value.ToArray();
            return storage;
        }

        private static MemoryStorage Fill(IReadOnlyList<Cell> cells, int shift)
        {
            var storage = new MemoryStorage();
            for (var i = 0; i < Slots.Length; i++)
            {
                var seq = (i + shift) % Slots.Length + 1;
                var json = SaveJson(seq);
                switch (cells[i])
                {
                    case Cell.Whole:
                        storage.Files[Slots[i]] = Encoding.UTF8.GetBytes(json);
                        break;
                    case Cell.Broken:
                        var bytes = Encoding.UTF8.GetBytes(json);
                        storage.Files[Slots[i]] = bytes.Take(bytes.Length / 2).ToArray();
                        break;
                    case Cell.RunMisfit:
                        storage.Files[Slots[i]] = Encoding.UTF8.GetBytes(WithHpMinusOne(json));
                        break;
                    case Cell.Changed:
                        storage.Files[Slots[i]] = Encoding.UTF8.GetBytes(MemoryStorage.TripleHp(json));
                        break;
                    case Cell.OtherRun:
                        storage.Files[Slots[i]] = Encoding.UTF8.GetBytes(OtherRunJson(seq));
                        break;
                }
            }

            return storage;
        }

        private static readonly Dictionary<string, string> Resumed = new Dictionary<string, string>();

        /// <summary>런을 시험 런 데이터로 이어 본 상태의 글. 잇지 못하면 null 이다.</summary>
        private static string Resumes(SavedRun run)
        {
            var text = Json(SaveData.Empty.WithRun(run));
            if (Resumed.TryGetValue(text, out var snapshot)) return snapshot;
            var resume = run.Resume(RunFixture.TrialWithoutPetsData);
            snapshot = resume.Succeeded ? Snapshot(resume.Session) : null;
            Resumed[text] = snapshot;
            return snapshot;
        }

        /// <summary>
        /// 지금 파일을 읽으면 나와야 하는 것(<see cref="Key"/> 와 같은 모양). 저장소의 읽기 규칙을 부르지 않고 규칙 문장대로 따로 구한다:
        /// 온전한 칸 가운데 순번이 가장 큰 것(같으면 이름 순서)의 런 밖 상태, 거기서 순번이 큰 것부터 같은 런(런 순서, 시드)을 찾다 다른 런을 만나면 멈추고, 처음 이어지는 런.
        /// </summary>
        private static readonly Dictionary<string, string> ExpectedByFiles = new Dictionary<string, string>();

        private static string Expected(MemoryStorage storage)
        {
            var files = string.Join("\n", Slots.Select(name => storage.Files.TryGetValue(name, out var bytes) ? Convert.ToBase64String(bytes) : "-"));
            if (!ExpectedByFiles.TryGetValue(files, out var expected)) ExpectedByFiles[files] = expected = Compute(storage);
            return expected;
        }

        private static string Compute(MemoryStorage storage)
        {
            var readable = new List<(string Name, SavedFile File)>();
            foreach (var name in Slots)
            {
                if (!storage.Files.TryGetValue(name, out var bytes) || bytes.Length == 0) continue;
                try
                {
                    readable.Add((name, SaveFormat.Current.ReadFile(bytes)));
                }
                catch (SaveFormatException)
                {
                }
            }

            if (readable.Count == 0) return "null|none";
            readable = readable.OrderByDescending(slot => slot.File.Seq).ThenBy(slot => slot.Name, StringComparer.Ordinal).ToList();
            var newest = readable[0].File.Data;
            if (newest.Run == null) return Json(newest) + "|none";
            foreach (var (_, file) in readable)
            {
                var run = file.Data.Run;
                if (run == null || run.RunId != newest.Run.RunId || run.State.RunSeed != newest.Run.State.RunSeed) break;
                var snapshot = Resumes(run);
                if (snapshot != null) return Json(newest.WithRun(run)) + "|" + snapshot;
            }

            return Json(newest.WithRun(null)) + "|none";
        }

        /// <summary>그 자료를 저장했다면 읽을 때 나와야 하는 것.</summary>
        private static string ExpectedAfter(SaveData data) => Json(data) + "|" + (data.Run == null ? "none" : Resumes(data.Run));

        /// <summary>
        /// 완료조건의 중심(전수): 칸 상태 여섯(없음, 온전, 깨짐, 런만 잇지 못함, 값이 바뀜, 다른 런) × 순번 배치 셋 ×
        /// 읽은 뒤 저장 전에 깨지는 칸(없음, 칸 셋) × 저장의 모든 동작에서 꺼짐·실패·일부만 쓰임·값이 바뀐 채 쓰임 × 그 뒤 한 번 더 저장.
        /// 매번 다시 읽은 것이 "시도 직전에 읽었다면 나왔을 것" 이거나 새로 저장한 것이다. 기대값은 저장소의 읽기 규칙을 부르지 않고 따로 구한다.
        /// 새로 읽은 것으로 하는 저장이 쓸 칸을 찾지 못하는 경우도 센다(없어야 한다).
        /// </summary>
        [Test]
        public void SaveAttempt_EveryCellAndBreakAndFault_NeverGoesBehindALoad()
        {
#if UNITY_EDITOR
            // 유니티 EditMode 에서는 수십 분이 걸린다. 저장 규칙은 엔진을 쓰지 않으므로 같은 파일을 Tools/save-check.sh(.NET, CI 의 Battle .NET Tests)가 돌린다.
            Assert.Ignore("the exhaustive save matrix runs in Tools/save-check.sh");
#endif
            var scenarios = 0;
            var stuck = new List<string>();
            foreach (var shift in new[] { 0, 1, 2 })
            foreach (var a in Cells)
            foreach (var b in Cells)
            foreach (var c in Cells)
            {
                var cells = new[] { a, b, c };
                for (var breakAt = -1; breakAt < Slots.Length; breakAt++)
                {
                    var name = string.Join(",", cells) + " shift " + shift + " break " + breakAt;
                    MemoryStorage Start(out SaveLoad load)
                    {
                        var storage = Filled(cells, shift);
                        load = LoadTrial(storage);
                        if (breakAt >= 0) storage.Files[Slots[breakAt]] = Encoding.UTF8.GetBytes("{broken after the load");
                        return storage;
                    }

                    var baseline = Start(out var baselineLoad);
                    var next = (baselineLoad.Data ?? Meta()).WithSettings(new GameSettings(9, true));
                    var begin = baseline.Operations;
                    var baselineResult = baselineLoad.Save(next);
                    var count = Math.Max(baseline.Operations - begin, 4);

                    foreach (var fault in new[] { Fault.Crash, Fault.Fail, Fault.Torn, Fault.Corrupt })
                    {
                        for (var at = 0; at <= count; at++)
                        {
                            var where = name + " " + fault + " at " + at;
                            var storage = Start(out var load);
                            var before = Expected(storage);
                            var after = ExpectedAfter(next);
                            if (at > 0)
                            {
                                storage.FaultAt = storage.Operations + at;
                                storage.FaultKind = fault;
                            }

                            SaveResult result = null;
                            try
                            {
                                result = load.Save(next);
                            }
                            catch (Crash)
                            {
                                load = null;
                            }

                            storage.FaultAt = null;
                            var reloaded = Key(LoadTrial(storage));
                            Assert.That(reloaded, Is.EqualTo(before).Or.EqualTo(after), where);
                            Assert.AreEqual(Expected(storage), reloaded, where + " reads as the rule says");
                            if (result != null && result.Succeeded) Assert.AreEqual(after, reloaded, where + " saved");

                            // 한 번 더: 꺼졌으면 다시 읽은 것으로, 아니면 같은 읽기 결과로.
                            var saver = load ?? LoadTrial(storage);
                            var before2 = Expected(storage);
                            var once = next.WithSettings(new GameSettings(8, false));
                            var after2 = ExpectedAfter(once);
                            var onceResult = saver.Save(once);
                            var reloaded2 = Key(LoadTrial(storage));
                            Assert.That(reloaded2, Is.EqualTo(before2).Or.EqualTo(after2), where + " then once");
                            if (onceResult.Succeeded) Assert.AreEqual(after2, reloaded2, where + " then once saved");
                            else if (load == null) stuck.Add(where + ": " + onceResult.Problem);

                            // 같은 읽기로 저장하지 못했으면, 새로 읽은 것으로는 저장할 수 있어야 한다.
                            if (!onceResult.Succeeded)
                            {
                                var fresh = LoadTrial(storage);
                                var last = (fresh.Data ?? Meta()).WithSettings(new GameSettings(7, true));
                                var lastResult = fresh.Save(last);
                                if (!lastResult.Succeeded) stuck.Add(where + " fresh: " + lastResult.Problem);
                                else Assert.AreEqual(ExpectedAfter(last), Key(LoadTrial(storage)), where + " fresh saved");
                            }
                            scenarios++;
                        }
                    }

                    if (baselineResult.Succeeded) Assert.AreEqual(ExpectedAfter(next), Key(LoadTrial(baseline)), name + " baseline");
                }
            }

            TestContext.WriteLine(scenarios + " scenarios, " + stuck.Count + " stuck");
            Assert.IsEmpty(stuck, string.Join("\n", stuck.Take(20)));
        }

        /// <summary>
        /// 완료조건의 중심: 저장을 시도한 뒤 어떤 일이 있어도 시도하기 전보다 오래된 상태로 돌아가지 않는다.
        /// 세 칸의 상태(없음, 온전, 깨짐, 런만 깨짐)와 순번 배치의 모든 조합에서, 저장의 모든 동작마다 꺼짐·실패·일부만 쓰임을 넣는다.
        /// 다시 읽으면 시도하기 전 상태이거나 새 상태이고, 그 뒤 저장 두 번도 제대로 된다.
        /// </summary>
        [Test]
        public void SaveAttempt_NeverGoesBackToAnOlderState()
        {
            var scenarios = 0;
            foreach (var (states, shift) in Combinations())
            {
                var name = string.Join(",", states) + " shift " + shift;
                var beforeLoad = LoadTrial(Prepared(states, shift));
                var before = Key(beforeLoad);
                var next = (beforeLoad.Data ?? Meta()).WithSettings(new GameSettings(9, true));

                var baseline = Prepared(states, shift);
                var baselineLoad = LoadTrial(baseline);
                var start = baseline.Operations;
                Assert.IsTrue(baselineLoad.Save(next).Succeeded, name);
                var count = baseline.Operations - start;
                var after = Key(LoadTrial(baseline));
                Assert.AreNotEqual(before, after, name);

                foreach (var fault in new[] { Fault.Crash, Fault.Fail, Fault.Torn })
                {
                    for (var at = 1; at <= count; at++)
                    {
                        var where = name + " " + fault + " at " + at;
                        var storage = Prepared(states, shift);
                        var load = LoadTrial(storage);
                        storage.FaultAt = storage.Operations + at;
                        storage.FaultKind = fault;
                        SaveResult result = null;
                        try
                        {
                            result = load.Save(next);
                        }
                        catch (Crash)
                        {
                            load = null;
                        }

                        storage.FaultAt = null;
                        var reloaded = Key(LoadTrial(storage));
                        Assert.That(reloaded, Is.EqualTo(before).Or.EqualTo(after), where);
                        if (result != null && result.Succeeded) Assert.AreEqual(after, reloaded, where);

                        // 다시 켰거나 실패 뒤 같은 것으로, 저장을 두 번 더 한다. 확인하지 못한 시도가 지키는 칸을 풀지 않아
                        // 같은 읽기로는 쓸 칸이 없을 수 있다. 그때는 실패를 돌려주고, 다시 읽으면 저장된다.
                        var saver = load ?? LoadTrial(storage);
                        var once = next.WithSettings(new GameSettings(8, false));
                        var onceResult = saver.Save(once);
                        if (!onceResult.Succeeded)
                        {
                            Assert.IsNotNull(load, where + " a fresh load must be able to save");
                            Assert.That(Key(LoadTrial(storage)), Is.EqualTo(before).Or.EqualTo(after), where + " failed retry");
                            saver = LoadTrial(storage);
                            onceResult = saver.Save(once);
                        }

                        Assert.IsTrue(onceResult.Succeeded, where + " then once: " + onceResult.Problem);
                        Assert.AreEqual(Json(once), Json(LoadTrial(storage).Data), where + " then once");
                        var twice = next.WithSettings(new GameSettings(7, true));
                        Assert.IsTrue(saver.Save(twice).Succeeded, where + " then twice");
                        var last = LoadTrial(storage);
                        Assert.AreEqual(Json(twice), Json(last.Data), where + " then twice");
                        Assert.AreEqual(after.Split('|')[1], Key(last).Split('|')[1], where + " keeps the run");
                        Assert.LessOrEqual(storage.Files.Keys.Count(file => file.StartsWith(SaveStore.CopyPrefix, StringComparison.Ordinal)), SaveStore.KeptCopies, where);
                        scenarios++;
                    }
                }
            }

            Assert.Greater(scenarios, 1000);
        }

        /// <summary>
        /// 읽을 때 저장소가 한 칸을 잠깐 읽지 못했다면, 그 읽기로는 어느 칸을 지켜야 하는지 알 수 없다. 그 뒤의 저장은 칸이 읽은 때와 달라졌으므로
        /// 쓰지 않고 실패를 돌려준다. 모든 조합과 읽기의 모든 동작에서, 다시 읽으면 시도하기 전 상태 그대로다.
        /// </summary>
        [Test]
        public void FaultWhileLoading_ThenSaving_NeverGoesBack()
        {
            foreach (var (states, shift) in Combinations())
            {
                var before = Key(LoadTrial(Prepared(states, shift)));
                for (var at = 1; at <= Slots.Length; at++)
                {
                    var where = string.Join(",", states) + " shift " + shift + " read " + at;
                    var storage = Prepared(states, shift);
                    storage.FaultAt = at;
                    storage.FaultKind = Fault.Fail;
                    var load = LoadTrial(storage);
                    storage.FaultAt = null;
                    var dump = storage.Dump();
                    var result = load.Save((load.Data ?? Meta()).WithSettings(new GameSettings(9, true)));
                    Assert.IsFalse(result.Succeeded, where);
                    Assert.AreEqual(dump, storage.Dump(), where);
                    Assert.AreEqual(before, Key(LoadTrial(storage)), where);
                }
            }
        }

        /// <summary>읽은 뒤 다른 읽기가 저장해 칸이 바뀌었으면, 먼저 읽은 것으로는 저장하지 않는다.</summary>
        [Test]
        public void SlotChangedSinceTheLoad_StopsSaving()
        {
            var storage = new MemoryStorage();
            SaveOnce(storage, First);
            var stale = LoadTrial(storage);
            SaveOnce(storage, Second);
            var dump = storage.Dump();
            var result = stale.Save(Third);
            Assert.IsFalse(result.Succeeded);
            StringAssert.Contains("load again", result.Problem);
            Assert.AreEqual(dump, storage.Dump());
        }

        /// <summary>런 데이터 없이 읽은 것으로는 저장하지 않는다. 어느 칸의 런을 지켜야 하는지 모른다.</summary>
        [Test]
        public void LoadWithoutRunData_CannotSave()
        {
            var storage = new MemoryStorage();
            SaveOnce(storage, Third);
            var dump = storage.Dump();
            Assert.IsFalse(new SaveStore(storage).Load(null).Save(First).Succeeded);
            Assert.AreEqual(dump, storage.Dump());
        }

        /// <summary>순번이 끝에 닿으면 더 작은 순번으로 쓰지 않고 실패를 돌려준다.</summary>
        [Test]
        public void SaveNumberAtItsLimit_StopsSaving()
        {
            var storage = new MemoryStorage();
            Put(storage, Slots[0], First, int.MaxValue);
            var dump = storage.Dump();
            var result = LoadTrial(storage).Save(Second);
            Assert.IsFalse(result.Succeeded);
            Assert.AreEqual(dump, storage.Dump());
        }

        /// <summary>
        /// 순번이 큰 것부터 같은 런을 찾다가 다른 런을 만나면 멈춘다. 그보다 오래된 칸의 같은 이름·시드의 런은 앞서 끝낸 다른 판이라 되살리지 않는다(AI 결정).
        /// </summary>
        [Test]
        public void AnotherRunInBetween_StopsTheSearch()
        {
            var storage = new MemoryStorage();
            Put(storage, Slots[0], Third, 1);
            Put(storage, Slots[1], Meta().WithRun(SavedRun.Of(RunFixture.WinAll(RunFixture.TrialWithoutPetsData, 11, untilBattle: 1))), 2);
            storage.Files[Slots[2]] = Encoding.UTF8.GetBytes(WithHpMinusOne(Encoding.UTF8.GetString(SaveFormat.Current.Write(Third, 3))));
            var load = LoadTrial(storage);
            Assert.IsNull(load.Run);
            Assert.AreEqual(SaveNoticeKind.RunDiscarded, load.Notices.Single().Kind);
        }

        // ---- 6회차 지적 재현 ----

        /// <summary>
        /// 한 읽기(A)의 저장이 실패한 뒤 다른 읽기(B)가 그 칸에 정상 저장했다. A 가 다시 저장하면 B 의 더 새 저장을 보고 거절해야 한다.
        /// 옛 상태(A)를 더 큰 순번으로 써서 B 의 저장을 묻으면 안 된다.
        /// </summary>
        [Test]
        public void AnotherLoadSavedInBetween_StopsTheOlderLoad()
        {
            var storage = new MemoryStorage();
            Put(storage, Slots[0], First, 2);
            Put(storage, Slots[2], Second, 1);
            var a = LoadTrial(storage);
            // A 의 저장: 세 칸을 읽고(1~3) 빈 save-1 에 쓰다가(4) 실패한다.
            storage.FaultAt = storage.Operations + 4;
            storage.FaultKind = Fault.Fail;
            Assert.IsFalse(a.Save(Second).Succeeded, "A's first save fails while writing");
            storage.FaultAt = null;

            // B 는 반쯤 쓰인 save-1 을 읽지 못하는 칸으로 보고, 가장 오래된 save-2 보다 먼저 그 칸에 쓴다.
            var b = LoadTrial(storage);
            var newer = First.WithSettings(new GameSettings(8, true));
            Assert.AreEqual(Slots[1], b.Save(newer).Slot);

            var result = a.Save(Second);
            Assert.IsFalse(result.Succeeded, "A must not bury B's newer save");
            Assert.AreEqual(Json(newer), Json(LoadTrial(storage).Data));
        }

        /// <summary>
        /// 값만 깨지고 JSON 으로는 읽히는 칸(HP 가 세 배)은 온전한 저장이 아니다. 런 밖 상태도 그 칸에서 가져오지 않는다.
        /// </summary>
        [Test]
        public void SlotWithAChangedValue_IsNotTrusted()
        {
            var storage = new MemoryStorage();
            var good = Third.WithSettings(new GameSettings(2, false));
            Put(storage, Slots[0], good, 1);
            storage.Files[Slots[1]] = Encoding.UTF8.GetBytes(MemoryStorage.TripleHp(Encoding.UTF8.GetString(SaveFormat.Current.Write(good.WithSettings(new GameSettings(5, true)), 2))));
            var load = LoadTrial(storage);
            Assert.AreEqual(Json(good), Json(load.Data));
            Assert.IsNotNull(load.Run);
            Assert.AreEqual(Slots[0], load.Source);
        }

        /// <summary>
        /// 쓰기 확인에서 값이 깨진 채 읽힌 칸(HP 세 배)이 생겨도 지키던 칸을 풀지 않는다. 다음 시도가 일부만 쓰여도 런을 되살릴 칸이 남는다.
        /// </summary>
        [Test]
        public void CorruptWriteThenTornRetry_KeepsTheOnlyRunSource()
        {
            var storage = new MemoryStorage();
            Put(storage, Slots[0], Third, 1);
            storage.Files[Slots[1]] = Encoding.UTF8.GetBytes(WithHpMinusOne(Encoding.UTF8.GetString(SaveFormat.Current.Write(Third.WithSettings(new GameSettings(2, false)), 2))));
            var load = LoadTrial(storage);
            Assert.IsNotNull(load.Run);
            var before = Key(load);
            var next = load.Data.WithSettings(new GameSettings(9, true));

            // 세 칸을 읽고(1~3) 빈 save-2 에 쓸 때(4) HP 가 세 배로 바뀐 채 쓰인다.
            storage.FaultAt = storage.Operations + 4;
            storage.FaultKind = Fault.Corrupt;
            Assert.IsFalse(load.Save(next).Succeeded, "the corrupted write is caught by the check");
            // 다시 저장할 때, 세 칸을 읽은(1~3) 뒤 첫 쓰기(4)가 일부만 된다.
            storage.FaultAt = storage.Operations + 4;
            storage.FaultKind = Fault.Torn;
            load.Save(next);
            storage.FaultAt = null;
            var reloaded = LoadTrial(storage);
            Assert.IsNotNull(reloaded.Run, "the only run source survives");
            Assert.AreEqual(before.Split('|')[1], Key(reloaded).Split('|')[1], "the run is the one before the attempts");
        }

        /// <summary>저장소가 <see cref="System.Security.SecurityException"/> 을 던져도 읽기는 예외를 내지 않고, 저장은 실패를 돌려준다.</summary>
        [Test]
        public void SecurityException_IsAStorageFailure()
        {
            var storage = new MemoryStorage();
            SaveOnce(storage, First);
            storage.ReadsThrowSecurity = true;
            SaveLoad load = null;
            Assert.DoesNotThrow(() => load = LoadTrial(storage));
            Assert.IsNull(load.Data);
            Assert.DoesNotThrow(() => Assert.IsFalse(load.Save(Second).Succeeded));
        }

        /// <summary>남긴 파일 번호는 표준 모양(앞에 0 이 없는 수)만 읽는다. save-unreadable-01.json 같은 것은 이 저장소가 남긴 것이 아니다.</summary>
        [Test]
        public void CopyNumbers_AreReadOnlyInTheStandardForm()
        {
            var storage = new MemoryStorage();
            Put(storage, Slots[0], First, 1);
            storage.Files[Slots[1]] = Encoding.UTF8.GetBytes("{one");
            storage.Files[Slots[2]] = Encoding.UTF8.GetBytes("{two");
            foreach (var odd in new[] { "01", "02", "03", "04", "05", "+7", "8 " }) storage.Files[SaveStore.CopyPrefix + odd + SaveStore.CopySuffix] = Encoding.UTF8.GetBytes("someone " + odd);
            var result = LoadTrial(storage).Save(Second);
            Assert.AreEqual(SaveStore.CopyPrefix + "1" + SaveStore.CopySuffix, result.KeptCopies.Single());
            foreach (var odd in new[] { "01", "02", "03", "04", "05", "+7", "8 " }) Assert.AreEqual("someone " + odd, storage.Text(SaveStore.CopyPrefix + odd + SaveStore.CopySuffix));
        }

        /// <summary>같은 저장소에서 다시 읽으면 앞서 돌려준 읽기 결과로는 저장할 수 없다. 살아 있는 읽기 결과는 하나다.</summary>
        [Test]
        public void LoadingAgain_RetiresTheOlderLoad()
        {
            var storage = new MemoryStorage();
            Put(storage, Slots[0], First, 1);
            var store = new SaveStore(storage);
            var older = store.Load(RunFixture.TrialWithoutPetsData);
            var newer = store.Load(RunFixture.TrialWithoutPetsData);
            var before = storage.Dump();
            var result = older.Save(Second);
            Assert.IsFalse(result.Succeeded, "the older load cannot save");
            StringAssert.Contains("load again", result.Problem);
            Assert.AreEqual(before, storage.Dump(), "the older load writes nothing");
            Assert.IsTrue(newer.Save(Second).Succeeded, "the newest load saves");
        }

        /// <summary>다른 칸의 글자 값이 짝 없는 서로게이트(`\\ud800`)여도 읽기는 예외를 내지 않고 온전한 칸으로 잇는다.</summary>
        [Test]
        public void LoneSurrogateInAnotherSlot_DoesNotStopTheLoad()
        {
            var storage = new MemoryStorage();
            Put(storage, Slots[0], First, 1);
            var text = Encoding.UTF8.GetString(SaveFormat.Current.Write(Second, 2)).Replace("char_elf", "\\ud800");
            storage.Files[Slots[1]] = Encoding.UTF8.GetBytes(text);
            SaveLoad load = null;
            Assert.DoesNotThrow(() => load = LoadTrial(storage));
            Assert.AreEqual(Json(First), Json(load.Data));
        }

        /// <summary>확인 읽기에 실패한 칸을 다음 저장 때 읽지 못해도, 그 칸의 순번을 다시 쓰지 않는다. 성공을 돌려준 저장이 다시 켰을 때 나온다.</summary>
        [Test]
        public void RetryWhileTheUnconfirmedSlotCannotBeRead_DoesNotReuseItsNumber()
        {
            var storage = new MemoryStorage();
            Put(storage, Slots[0], First, 1);
            var load = LoadTrial(storage);
            // 세 칸을 읽고(1~3) 빈 save-1 에 쓴 뒤(4) 확인 읽기(5)가 실패한다.
            storage.FaultAt = storage.Operations + 5;
            storage.FaultKind = Fault.Fail;
            Assert.IsFalse(load.Save(Second).Succeeded);
            storage.FaultAt = null;
            storage.CannotRead.Add(Slots[1]);
            var latest = First.WithSettings(new GameSettings(9, true));
            var result = load.Save(latest);
            storage.CannotRead.Clear();
            if (result.Succeeded) Assert.AreEqual(Json(latest), Json(LoadTrial(storage).Data), "a save that succeeded comes back after a restart");
        }

        /// <summary>다른 읽기가 남긴 더 새 저장을 이 읽기가 저장할 때 읽지 못해도, 그 순번으로 오래된 상태를 쓰지 않는다.</summary>
        [Test]
        public void NewerSaveThatCannotBeReadWhileSaving_IsNotBuried()
        {
            var storage = new MemoryStorage();
            Put(storage, Slots[0], First, 1);
            storage.Files[Slots[1]] = Encoding.UTF8.GetBytes("{broken");
            var a = LoadTrial(storage);
            var b = LoadTrial(storage);
            var newer = First.WithSettings(new GameSettings(6, true));
            Assert.AreEqual(Slots[2], b.Save(newer).Slot);
            storage.CannotRead.Add(Slots[2]);
            a.Save(First.WithSettings(new GameSettings(5, true)));
            storage.CannotRead.Clear();
            Assert.AreEqual(Json(newer), Json(LoadTrial(storage).Data), "the newer save of the other load survives");
        }

        /// <summary>다른 읽기가 이 읽기의 실패한 시도와 같은 바이트를 다른 칸에 저장했으면, 그것은 이 읽기의 시도가 아니다.</summary>
        [Test]
        public void SameBytesSavedByAnotherLoad_AreNotTakenForOwnAttempt()
        {
            var storage = new MemoryStorage();
            Put(storage, Slots[0], First, 1);
            var a = LoadTrial(storage);
            var b = LoadTrial(storage);
            // A: 세 칸을 읽고(1~3) 빈 save-1 에 쓰다가(4) 반만 쓰고 실패한다.
            storage.FaultAt = storage.Operations + 4;
            storage.FaultKind = Fault.Fail;
            Assert.IsFalse(a.Save(Second).Succeeded);
            storage.FaultAt = null;
            // B: 같은 상태를 같은 순번으로 빈 save-2 에 저장한다.
            Assert.AreEqual(Slots[2], b.Save(Second).Slot);
            Assert.IsFalse(a.Save(First.WithSettings(new GameSettings(9, true))).Succeeded, "A has not seen B's save; load again");
        }

        /// <summary>
        /// 그 읽기의 런 데이터로 잇지 못하는 런은 저장하지 않고 이유를 돌려준다. 그래서 그런 런을 거듭 저장해도 이어지는 런이 든 칸이 밀려나지 않는다.
        /// </summary>
        [Test]
        public void SavingARunThatDoesNotFitTwice_KeepsTheRunThatFits()
        {
            var storage = new MemoryStorage();
            Put(storage, Slots[0], Third, 1);
            var load = LoadTrial(storage);
            Assert.IsNotNull(load.Run);
            var misfit = SaveFormat.Current.Read(Encoding.UTF8.GetBytes(WithHpMinusOne(Json(Third))));
            var before = storage.Dump();
            for (var i = 0; i < 2; i++)
            {
                var result = load.Save(misfit.WithSettings(new GameSettings(i + 1, false)));
                Assert.IsFalse(result.Succeeded, "a run that does not resume is refused");
                StringAssert.Contains("does not resume", result.Problem);
            }

            Assert.AreEqual(before, storage.Dump(), "nothing is written");
            // 세 칸을 읽고(1~3) 빈 save-1 에 쓸 때(4) 일부만 쓰여도 이어지는 런이 남는다.
            storage.FaultAt = storage.Operations + 4;
            storage.FaultKind = Fault.Torn;
            load.Save(load.Data.WithSettings(new GameSettings(4, false)));
            storage.FaultAt = null;
            Assert.IsNotNull(LoadTrial(storage).Run, "the run that fits survives");
        }

        /// <summary>남긴 파일의 번호가 정수 끝에 닿아도 남긴 파일을 덮어쓰지 않는다.</summary>
        [Test]
        public void CopyNumberAtItsLimit_DoesNotOverwriteACopy()
        {
            var storage = new MemoryStorage();
            Put(storage, Slots[0], First, 1);
            storage.Files[Slots[1]] = Encoding.UTF8.GetBytes("{one");
            storage.Files[Slots[2]] = Encoding.UTF8.GetBytes("{two");
            storage.Files[SaveStore.CopyPrefix + int.MaxValue + SaveStore.CopySuffix] = Encoding.UTF8.GetBytes("{last");
            var result = LoadTrial(storage).Save(Second);
            Assert.IsFalse(result.Succeeded, "no copy can be kept, so no unreadable slot is overwritten");
            Assert.AreEqual("{one", storage.Text(Slots[1]));
            Assert.AreEqual("{two", storage.Text(Slots[2]));
            Assert.AreEqual("{last", storage.Text(SaveStore.CopyPrefix + int.MaxValue + SaveStore.CopySuffix));
            Assert.AreEqual(1, storage.Files.Keys.Count(name => name.StartsWith(SaveStore.CopyPrefix, StringComparison.Ordinal)));
        }

        /// <summary>
        /// 읽은 뒤 런을 되살린 가장 새 칸이 깨져, 지금 디스크에서 이어지는 런이 가장 오래된 칸에만 남았다. 그 뒤 쓰기가 일부만 되어도 그 런을 잃지 않는다.
        /// </summary>
        [Test]
        public void NewestBrokenAfterTheLoad_ThenTornWrite_KeepsTheRunThatFits()
        {
            var storage = new MemoryStorage();
            Put(storage, Slots[0], Third, 1);
            storage.Files[Slots[1]] = Encoding.UTF8.GetBytes(WithHpMinusOne(Encoding.UTF8.GetString(SaveFormat.Current.Write(Third.WithSettings(new GameSettings(2, false)), 2))));
            Put(storage, Slots[2], Third.WithSettings(new GameSettings(5, false)), 3);
            var load = LoadTrial(storage);
            Assert.AreEqual(Slots[2], load.Source);
            storage.Files[Slots[2]] = Encoding.UTF8.GetBytes("{broken");
            Assert.IsNotNull(LoadTrial(storage).Run, "before the attempt the run still resumes from save-0");
            // 세 칸을 읽고(1~3) 쓸 칸에 쓸 때(4) 일부만 쓰인다.
            storage.FaultAt = storage.Operations + 4;
            storage.FaultKind = Fault.Torn;
            load.Save(load.Data.WithSettings(new GameSettings(9, true)));
            storage.FaultAt = null;
            Assert.IsNotNull(LoadTrial(storage).Run, "the run that fits survives the attempt");
        }

        /// <summary>남긴 파일 번호가 끝에 닿아 새로 남길 수 없으면, 오래된 것을 지우지도 않는다.</summary>
        [Test]
        public void CopyNumberAtItsLimit_DeletesNoOldCopy()
        {
            var storage = new MemoryStorage();
            Put(storage, Slots[0], First, 1);
            storage.Files[Slots[1]] = Encoding.UTF8.GetBytes("{one");
            storage.Files[Slots[2]] = Encoding.UTF8.GetBytes("{two");
            foreach (var n in new[] { 1, 2, 3, 4, int.MaxValue }) storage.Files[SaveStore.CopyPrefix + n + SaveStore.CopySuffix] = Encoding.UTF8.GetBytes("copy " + n);
            Assert.IsFalse(LoadTrial(storage).Save(Second).Succeeded);
            foreach (var n in new[] { 1, 2, 3, 4, int.MaxValue }) Assert.AreEqual("copy " + n, storage.Text(SaveStore.CopyPrefix + n + SaveStore.CopySuffix));
        }

        /// <summary>읽기의 모든 동작에서 저장소가 실패해도 읽기는 예외를 내지 않고, 읽지 못한 칸을 알린다.</summary>
        [Test]
        public void LoadWithAFailingStorage_NeverThrows()
        {
            foreach (var (states, shift) in Combinations())
            {
                for (var at = 1; at <= Slots.Length; at++)
                {
                    var storage = Prepared(states, shift);
                    storage.FaultAt = at;
                    storage.FaultKind = Fault.Fail;
                    var load = LoadTrial(storage);
                    Assert.IsTrue(load.Unreadable.Any(file => file.Problem == SaveProblem.CannotRead), string.Join(",", states) + " at " + at);
                    Assert.IsNotEmpty(load.Notices, string.Join(",", states) + " at " + at);
                }
            }
        }

        // ---- 읽지 못하는 칸 ----

        /// <summary>읽지 못하는 칸은 읽을 때 건드리지 않고, 그 칸에 새로 쓰기 직전에만 옆에 한 벌 남긴다. 여러 번 읽어도 쌓이지 않는다.</summary>
        [Test]
        public void UnreadableSlot_IsKeptOnlyWhenOverwritten()
        {
            var storage = new MemoryStorage();
            Put(storage, Slots[0], First, 1);
            Put(storage, Slots[1], Second, 2);
            storage.Files[Slots[2]] = Encoding.UTF8.GetBytes("{broken");

            for (var i = 0; i < 3; i++)
            {
                var load = LoadTrial(storage);
                Assert.AreEqual(Json(Second), Json(load.Data));
                Assert.AreEqual(SaveNoticeKind.RestoredPrevious, load.Notices.Single().Kind);
                Assert.AreEqual(SaveProblem.NotJson, load.Unreadable.Single().Problem);
            }

            Assert.AreEqual(3, storage.Files.Count);
            var result = LoadTrial(storage).Save(Third);
            Assert.AreEqual(Slots[2], result.Slot);
            Assert.AreEqual("{broken", storage.Text(result.KeptCopies.Single()));
            var again = LoadTrial(storage);
            Assert.AreEqual(Json(Third), Json(again.Data));
            CollectionAssert.IsEmpty(again.Notices);
        }

        /// <summary>옆에 남긴 파일은 가장 새 다섯 벌까지만 둔다.</summary>
        [Test]
        public void KeptCopies_AreTheNewestFive()
        {
            var storage = new MemoryStorage();
            for (var i = 0; i < 8; i++)
            {
                foreach (var slot in Slots) storage.Files[slot] = Encoding.UTF8.GetBytes("broken " + i + " " + slot);
                Put(storage, Slots[0], First, 1);
                Assert.IsTrue(LoadTrial(storage).Save(Second).Succeeded);
            }

            var copies = storage.Files.Keys.Where(name => name.StartsWith(SaveStore.CopyPrefix, StringComparison.Ordinal)).ToList();
            CollectionAssert.AreEquivalent(new[] { 4, 5, 6, 7, 8 }.Select(n => SaveStore.CopyPrefix + n + SaveStore.CopySuffix), copies);
            Assert.AreEqual("broken 7 " + Slots[1], storage.Text(SaveStore.CopyPrefix + "8" + SaveStore.CopySuffix));
        }

        /// <summary>옆에 남기지 못한 칸에는 쓰지 않고 다른 칸을 찾는다. 쓸 칸이 없으면 저장 실패이고 파일은 그대로다.</summary>
        [Test]
        public void SlotThatCannotBeKept_IsNotOverwritten()
        {
            var storage = new MemoryStorage();
            Put(storage, Slots[0], First, 1);
            storage.Files[Slots[1]] = Encoding.UTF8.GetBytes("{one");
            storage.Files[Slots[2]] = Encoding.UTF8.GetBytes("{two");
            var load = LoadTrial(storage);
            var before = storage.Dump();
            storage.WritesFail = true;
            var failed = load.Save(Second);
            Assert.IsFalse(failed.Succeeded);
            StringAssert.Contains("no slot", failed.Problem);
            Assert.AreEqual(before, storage.Dump());

            storage.WritesFail = false;
            Assert.IsTrue(load.Save(Second).Succeeded);
            Assert.AreEqual(Json(Second), Json(LoadTrial(storage).Data));
        }

        /// <summary>
        /// 남긴 파일이 이미 다섯 벌인데 새것을 남긴 뒤 가장 오래된 것을 지우지 못하면, 남기지 못한 것으로 보고 그 칸에 쓰지 않는다.
        /// 옛것은 모두 그대로다. 지우기가 되면 다시 다섯 벌이 된다.
        /// </summary>
        [Test]
        public void CopiesThatCannotBePruned_StopTheOverwrite()
        {
            var storage = new MemoryStorage();
            Put(storage, Slots[0], First, 1);
            storage.Files[Slots[1]] = Encoding.UTF8.GetBytes("{one");
            storage.Files[Slots[2]] = Encoding.UTF8.GetBytes("{two");
            for (var n = 1; n <= SaveStore.KeptCopies; n++) storage.Files[SaveStore.CopyPrefix + n + SaveStore.CopySuffix] = Encoding.UTF8.GetBytes("old " + n);
            var load = LoadTrial(storage);
            storage.DeletesFail = true;
            Assert.IsFalse(load.Save(Second).Succeeded);
            Assert.AreEqual("{one", storage.Text(Slots[1]));
            Assert.AreEqual("{two", storage.Text(Slots[2]));
            for (var n = 1; n <= SaveStore.KeptCopies; n++) Assert.AreEqual("old " + n, storage.Text(SaveStore.CopyPrefix + n + SaveStore.CopySuffix));

            storage.DeletesFail = false;
            var result = load.Save(Second);
            Assert.IsTrue(result.Succeeded);
            Assert.AreEqual(SaveStore.KeptCopies, storage.Files.Keys.Count(name => name.StartsWith(SaveStore.CopyPrefix, StringComparison.Ordinal)));
        }

        /// <summary>어느 칸을 읽을 수조차 없으면(권한) 그 칸의 순번을 몰라 저장하지 않는다. 읽기는 나머지로 된다.</summary>
        [Test]
        public void SlotThatCannotBeRead_StopsSaving()
        {
            var storage = new MemoryStorage();
            SaveOnce(storage, First);
            SaveOnce(storage, Second);
            storage.CannotRead.Add(Slots[1]);
            var load = LoadTrial(storage);
            Assert.AreEqual(Json(First), Json(load.Data));
            Assert.AreEqual(SaveProblem.CannotRead, load.Unreadable.Single().Problem);
            var before = storage.Dump();
            var result = load.Save(Third);
            Assert.IsFalse(result.Succeeded);
            Assert.AreEqual(before, storage.Dump());

            storage.CannotRead.Clear();
            Assert.AreEqual(Json(Second), Json(LoadTrial(storage).Data));
        }

        /// <summary>쓰기 전에 만든 글을 메모리에서 다시 읽어 보고, 읽히지 않거나 같은 것이 아니면 저장을 거절한다(짝 없는 서로게이트).</summary>
        /// <remarks>짝 없는 서로게이트는 특성의 문자열에 담으면 U+FFFD 로 바뀌므로 글자 번호로 받는다. 0 이면 그 캐릭터가 없다.</remarks>
        [TestCase(0xD800, 0xD801)]
        [TestCase(0xD800, 0)]
        [TestCase(0xDC00, 0)]
        public void TextThatDoesNotReadBack_IsRefused(int first, int second)
        {
            var storage = new MemoryStorage();
            SaveOnce(storage, First);
            var owned = new Dictionary<string, int> { ["a" + (char)first + "b"] = 1 };
            if (second != 0) owned["a" + (char)second + "b"] = 1;
            var data = Meta().WithCharacters(new CharacterCollection(owned, null));
            var before = storage.Dump();
            var result = LoadTrial(storage).Save(data);
            Assert.IsFalse(result.Succeeded);
            Assert.AreEqual(before, storage.Dump());
            Assert.AreEqual(Json(First), Json(LoadTrial(storage).Data));
        }

        /// <summary>더 새 버전의 칸은 읽지 못하는 칸이다. 지우지 않고, 그 칸에 쓰기 전에 옆에 남긴다.</summary>
        [Test]
        public void NewerVersionSlot_IsKeptBeforeItIsOverwritten()
        {
            var storage = new MemoryStorage();
            Put(storage, Slots[0], First, 1);
            Put(storage, Slots[1], Second, 2);
            var newer = Encoding.UTF8.GetString(SaveFormat.Current.Write(Third, 3))
                .Replace("\"version\": " + SaveFormat.LatestVersion + ",", "\"version\": " + (SaveFormat.LatestVersion + 1) + ",");
            storage.Files[Slots[2]] = Encoding.UTF8.GetBytes(newer);

            var load = LoadTrial(storage);
            Assert.AreEqual(Json(Second), Json(load.Data));
            Assert.AreEqual(SaveProblem.NewerVersion, load.Unreadable.Single().Problem);
            var result = load.Save(First);
            Assert.AreEqual(Slots[2], result.Slot);
            Assert.AreEqual(newer, storage.Text(result.KeptCopies.Single()));
        }

        /// <summary>옛 버전의 칸은 옮겨 읽고, 저장은 새 형식으로 다른 칸에 쓴다. 옛 칸은 그대로 남는다.</summary>
        [Test]
        public void OldVersionSlot_IsMigratedAndLeftInPlace()
        {
            var storage = new MemoryStorage();
            var old = "{\"format\": \"dungeongo2-save\", \"version\": 0, \"settings\": {\"speed\": 2, \"autoBattle\": false}, " +
                      "\"characters\": {\"owned\": [], \"selectedId\": null}, \"pets\": {\"owned\": [], \"slots\": [null, null, null]}, \"run\": null}";
            storage.Files[Slots[0]] = Encoding.UTF8.GetBytes(old);
            var format = new SaveFormat(1, new[]
            {
                new SaveMigration(0, root =>
                {
                    root.Add(new System.Xml.Linq.XElement("seq", new System.Xml.Linq.XAttribute("type", "number"), "0"));
                    root.Add(new System.Xml.Linq.XElement("checksum", new System.Xml.Linq.XAttribute("type", "string"), "migrated"));
                    return root;
                })
            });

            var load = new SaveStore(storage, format).Load(RunFixture.TrialWithoutPetsData);
            Assert.AreEqual(2, load.Data.Settings.Speed);
            CollectionAssert.IsEmpty(load.Notices);
            var result = load.Save(load.Data);
            Assert.AreEqual(Slots[1], result.Slot);
            Assert.AreEqual(old, storage.Text(Slots[0]));
            StringAssert.Contains("\"version\": 1,", storage.Text(Slots[1]));
        }

        // ---- 런을 잇지 못하는 칸 ----

        /// <summary>
        /// 가장 새 칸은 읽히지만 그 런이 런 규칙에 맞지 않고(HP -1) 그 앞 칸의 같은 런은 이어지면, 런만 앞 것으로 돌아간다.
        /// 런 밖 상태는 가장 새 칸의 것이다. 두 칸 모두 건드리지 않고 남은 칸에 쓴다.
        /// </summary>
        [Test]
        public void RunThatDoesNotFitInTheNewest_TakesTheRunFromAnOlderSlot()
        {
            var storage = new MemoryStorage();
            Put(storage, Slots[0], Third, 1);
            var merged = Third.WithSettings(new GameSettings(2, false));
            storage.Files[Slots[1]] = Encoding.UTF8.GetBytes(WithHpMinusOne(Encoding.UTF8.GetString(SaveFormat.Current.Write(merged, 2))));
            var broken = storage.Text(Slots[1]);

            var load = LoadTrial(storage);
            Assert.IsNotNull(load.Run);
            Assert.AreEqual(Json(merged), Json(load.Data));
            Assert.AreEqual(Slots[1], load.Source);
            Assert.AreEqual(SaveNoticeKind.RestoredPrevious, load.Notices.Single().Kind);
            Assert.AreEqual(SaveProblem.RunDoesNotFit, load.Unreadable.Single().Problem);

            Assert.AreEqual(Slots[2], load.Save(load.Data).Slot);
            Assert.AreEqual(broken, storage.Text(Slots[1]));
            Assert.AreEqual(Json(merged), Json(LoadTrial(storage).Data));
            CollectionAssert.IsEmpty(LoadTrial(storage).Notices);
        }

        /// <summary>어느 칸의 런도 잇지 못하면 가장 새 칸의 런 밖 상태만 쓰고 런을 버린다. 다음 저장에는 런이 없다.</summary>
        [Test]
        public void RunThatFitsNowhere_IsDiscarded()
        {
            var storage = new MemoryStorage();
            var old = Third.WithRun(new SavedRun("old_run", Third.Run.State));
            Put(storage, Slots[0], old, 1);
            Put(storage, Slots[1], old.WithSettings(new GameSettings(2, false)), 2);

            var load = LoadTrial(storage);
            Assert.IsNull(load.Run);
            Assert.IsNull(load.Data.Run);
            Assert.AreEqual(2, load.Data.Settings.Speed);
            Assert.AreEqual(SaveNoticeKind.RunDiscarded, load.Notices.Single().Kind);
            Assert.IsTrue(load.Unreadable.All(file => file.Problem == SaveProblem.RunDoesNotFit));

            Assert.IsTrue(load.Save(load.Data).Succeeded);
            var again = LoadTrial(storage);
            Assert.IsNull(again.Data.Run);
            CollectionAssert.IsEmpty(again.Notices);
        }

        /// <summary>
        /// 가장 새 칸의 런이 데이터에서 빠진 카드를 가졌고 그 앞 칸(첫 전투 전)의 런은 이어지면, 런만 앞 것으로 돌아가고
        /// 가장 새 칸의 캐릭터·펫·설정은 그대로다.
        /// </summary>
        [Test]
        public void RemovedCardInTheLatestRun_KeepsTheLatestMeta()
        {
            var run = new RunSession(RunFixture.TrialWithoutPetsData, 7);
            var before = SavedRun.Of(run);
            Step(run);
            Step(run);
            var picked = run.Owned.Single().AugmentId;
            var storage = new MemoryStorage();
            SaveOnce(storage, SaveData.Empty.WithRun(before));
            SaveOnce(storage, Meta().WithRun(SavedRun.Of(run)));

            var fewer = new RunFixture { Run = RunFixture.TrialWithoutPets, Augments = new RunFixture().Augments.Replace("\"id\": \"" + picked + "\"", "\"id\": \"" + picked + "_gone\"") }.Read();
            var load = new SaveStore(storage).Load(fewer);
            Assert.IsNotNull(load.Run);
            Assert.AreEqual(RunPhase.Battle, load.Run.Phase);
            Assert.AreEqual(0, load.Run.State.BattleIndex);
            Assert.AreEqual(Json(Meta()), Json(load.Data.WithRun(null)));
            Assert.AreEqual(SaveNoticeKind.RestoredPrevious, load.Notices.Single().Kind);
        }

        /// <summary>더 오래된 칸의 런이 다른 런(앞서 끝낸 런)이면 되살리지 않고 런을 버린다.</summary>
        [Test]
        public void OlderSaveOfAnotherRun_IsNotRevived()
        {
            var storage = new MemoryStorage();
            Put(storage, Slots[0], Meta().WithRun(SavedRun.Of(RunFixture.WinAll(RunFixture.TrialWithoutPetsData, 11, untilBattle: 1))), 1);
            Put(storage, Slots[1], Third.WithRun(new SavedRun("old_run", Third.Run.State)), 2);

            var load = LoadTrial(storage);
            Assert.IsNull(load.Run);
            Assert.AreEqual(SaveNoticeKind.RunDiscarded, load.Notices.Single().Kind);
        }

        /// <summary>런 데이터 없이 읽으면 런을 잇지 않고 저장한 그대로 둔다.</summary>
        [Test]
        public void WithoutRunData_KeepsTheSavedRun()
        {
            var storage = new MemoryStorage();
            SaveOnce(storage, Third);
            var load = new SaveStore(storage).Load(null);
            Assert.IsNull(load.Run);
            Assert.AreEqual(Json(Third), Json(load.Data));
            CollectionAssert.IsEmpty(load.Notices);
        }

        // ---- 실제 폴더 ----

        /// <summary>기기에서 쓰는 파일 저장소로 실제 폴더에 쓰고 읽는다.</summary>
        [Test]
        public void FileStorage_SavesAndLoadsInAFolder()
        {
            var folder = NewFolder();
            try
            {
                var load = new SaveStore(new FileSaveStorage(folder)).Load(RunFixture.TrialWithoutPetsData);
                Assert.IsTrue(load.Save(First).Succeeded);
                Assert.IsTrue(load.Save(Second).Succeeded);
                Assert.IsTrue(load.Save(Third).Succeeded);
                CollectionAssert.AreEquivalent(Slots, Directory.GetFiles(folder).Select(Path.GetFileName));
                var again = new SaveStore(new FileSaveStorage(folder)).Load(RunFixture.TrialWithoutPetsData);
                Assert.AreEqual(Json(Third), Json(again.Data));
                Assert.IsNotNull(again.Run);

                File.WriteAllText(Path.Combine(folder, Slots[2]), "{\"format\"");
                again = new SaveStore(new FileSaveStorage(folder)).Load(RunFixture.TrialWithoutPetsData);
                Assert.AreEqual(Json(Second), Json(again.Data));
                var result = again.Save(First);
                Assert.AreEqual(Slots[2], result.Slot);
                Assert.AreEqual("{\"format\"", File.ReadAllText(Path.Combine(folder, result.KeptCopies.Single())));
                Assert.Throws<ArgumentException>(() => new FileSaveStorage(folder).Read("../outside.json"));
            }
            finally
            {
                DeleteFolder(folder);
            }
        }

        /// <summary>쓸 수 없는 폴더(권한)에서는 저장이 실패를 돌려주고 파일은 그대로다. 읽기는 된다.</summary>
        [Test]
        public void FileStorage_ReadOnlyFolder_FailsToSaveAndStillLoads()
        {
            if (Environment.OSVersion.Platform != PlatformID.Unix && Environment.OSVersion.Platform != PlatformID.MacOSX) Assert.Ignore("uses chmod");
            var folder = NewFolder();
            try
            {
                SaveOnce(new FileSaveStorage(folder), First);
                var before = File.ReadAllText(Path.Combine(folder, Slots[0]));
                Chmod("555", folder);
                if (CanWrite(folder)) Assert.Ignore("this user can write to a read-only folder (root)");

                var load = new SaveStore(new FileSaveStorage(folder)).Load(RunFixture.TrialWithoutPetsData);
                Assert.AreEqual(Json(First), Json(load.Data));
                var result = load.Save(Second);
                Assert.IsFalse(result.Succeeded);
                Assert.AreEqual(before, File.ReadAllText(Path.Combine(folder, Slots[0])));
                CollectionAssert.AreEqual(new[] { Slots[0] }, Directory.GetFiles(folder).Select(Path.GetFileName));
            }
            finally
            {
                Chmod("755", folder);
                DeleteFolder(folder);
            }
        }

        /// <summary>저장 자리가 폴더가 아니라 파일이면 읽기는 빈 것으로, 저장은 실패로 돌아온다. 예외가 나가지 않는다.</summary>
        [Test]
        public void FileStorage_FolderThatIsAFile_FailsToSave()
        {
            var path = Path.Combine(Path.GetTempPath(), "dungeongo2-save-" + Guid.NewGuid().ToString("N"));
            File.WriteAllText(path, "not a folder");
            try
            {
                var load = new SaveStore(new FileSaveStorage(path)).Load(RunFixture.TrialWithoutPetsData);
                Assert.IsNull(load.Data);
                Assert.IsFalse(load.Save(First).Succeeded);
                Assert.AreEqual("not a folder", File.ReadAllText(path));
            }
            finally
            {
                File.Delete(path);
            }
        }

        private static string NewFolder()
        {
            var folder = Path.Combine(Path.GetTempPath(), "dungeongo2-save-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            return folder;
        }

        private static void DeleteFolder(string folder)
        {
            if (Directory.Exists(folder)) Directory.Delete(folder, true);
        }

        private static bool CanWrite(string folder)
        {
            try
            {
                var probe = Path.Combine(folder, "probe");
                File.WriteAllText(probe, "x");
                File.Delete(probe);
                return true;
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                return false;
            }
        }

        private static void Chmod(string mode, string folder)
        {
            using (var process = Process.Start(new ProcessStartInfo("/bin/chmod", mode + " \"" + folder + "\"") { UseShellExecute = false }))
            {
                process.WaitForExit();
                Assert.AreEqual(0, process.ExitCode, "chmod " + mode);
            }
        }
    }
}
