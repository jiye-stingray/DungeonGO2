using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using DungeonGO2.Run;

namespace DungeonGO2.Save
{
    /// <summary>
    /// 저장 파일이 놓이는 곳. 이름은 한 폴더 안의 파일 이름이다. 기기에서는 파일 시스템이고, 테스트는 메모리로 갈아 끼워 도중에 꺼지거나 실패하는 경우를 만든다.
    /// </summary>
    public interface ISaveStorage
    {
        /// <summary>파일 내용. 없으면 null 이다.</summary>
        byte[] Read(string name);

        /// <summary>새 파일을 만들거나 덮어써 끝까지 쓰고, 돌아오기 전에 디스크에 내린다.</summary>
        void WriteDurably(string name, byte[] bytes);

        /// <summary>파일을 지운다. 없으면 아무 일도 없다.</summary>
        void Delete(string name);

        /// <summary>폴더 안 파일 이름들. 폴더가 없으면 비어 있다.</summary>
        IReadOnlyList<string> Names();
    }

    /// <summary>플레이어에게 알릴 일.</summary>
    public enum SaveNoticeKind
    {
        /// <summary>읽지 못한 칸이 있거나 가장 새 저장의 런을 잇지 못해, 그 앞 저장(의 런)으로 이어 간다.</summary>
        RestoredPrevious,
        /// <summary>저장을 하나도 읽지 못해 처음부터 시작한다. 읽지 못한 칸은 그대로 있다.</summary>
        StartedOver,
        /// <summary>어느 저장의 런도 잇지 못해(게임 데이터가 바뀜, 손상) 진행 중이던 런을 버렸다. 런 밖 상태는 그대로다.</summary>
        RunDiscarded
    }

    public sealed class SaveNotice
    {
        internal SaveNotice(SaveNoticeKind kind, string detail)
        {
            Kind = kind;
            Detail = detail;
        }

        public SaveNoticeKind Kind { get; }
        /// <summary>왜 그렇게 되었는지. 개발자용 영어 문장이고 화면에는 그대로 띄우지 않는다.</summary>
        public string Detail { get; }

        public override string ToString() => Kind + ": " + Detail;
    }

    /// <summary>읽지 못한 칸(또는 런을 잇지 못한 칸) 하나와 그 이유.</summary>
    public sealed class UnreadableSave
    {
        internal UnreadableSave(string name, SaveProblem problem, string detail)
        {
            Name = name;
            Problem = problem;
            Detail = detail;
        }

        public string Name { get; }
        public SaveProblem Problem { get; }
        public string Detail { get; }
    }

    /// <summary>저장 한 번의 결과. 실패해도 앞의 저장은 그대로다.</summary>
    public sealed class SaveResult
    {
        private SaveResult(string slot, string problem, IEnumerable<string> keptCopies)
        {
            Slot = slot;
            Problem = problem;
            KeptCopies = new ReadOnlyCollection<string>(keptCopies.ToList());
        }

        internal static SaveResult Saved(string slot, IEnumerable<string> keptCopies) => new SaveResult(slot, null, keptCopies);
        internal static SaveResult Failed(string problem, IEnumerable<string> keptCopies) => new SaveResult(null, problem, keptCopies);

        public bool Succeeded => Problem == null;
        /// <summary>새 저장이 된 칸. 실패했으면 null 이다.</summary>
        public string Slot { get; }
        /// <summary>실패한 이유(디스크가 참, 권한 없음, 다시 읽히지 않음). 개발자용 영어 문장이다. 성공했으면 null 이다.</summary>
        public string Problem { get; }
        /// <summary>읽지 못하는 칸에 새로 쓰기 전에 옆에 남긴 파일.</summary>
        public IReadOnlyList<string> KeptCopies { get; }
    }

    /// <summary>
    /// 저장을 읽은 결과이고, 저장하는 유일한 창구다. 그래서 읽기 없이는 저장할 수 없다.
    /// 지금 상태가 나온 칸(런 밖 상태를 읽은 칸, 런을 되살린 칸)과, 그 뒤로는 마지막으로 새 저장이 된 칸을 건드리지 않고 나머지 칸에 쓴다.
    /// 앱이 켜져 있는 동안 이것 하나로 저장한다. 같은 <see cref="SaveStore"/> 에서 다시 읽으면 이것으로는 더 저장할 수 없다.
    /// </summary>
    public sealed class SaveLoad
    {
        private readonly SaveStore _store;
        private readonly SaveStore.WriteState _state;

        internal SaveLoad(SaveStore store, SaveStore.WriteState state, SaveData data, RunSession run, string source,
            IEnumerable<SaveNotice> notices, IEnumerable<UnreadableSave> unreadable)
        {
            _store = store;
            _state = state;
            Data = data;
            Run = run;
            Source = source;
            Notices = new ReadOnlyCollection<SaveNotice>(notices.ToList());
            Unreadable = new ReadOnlyCollection<UnreadableSave>(unreadable.ToList());
        }

        /// <summary>읽은 저장. 읽을 것이 없었거나 모두 읽지 못했으면 null 이고, 부르는 쪽이 새 저장을 만든다. 잇지 못한 런은 비워져 있다.</summary>
        public SaveData Data { get; }
        /// <summary>이은 런. 저장에 런이 없었거나, 잇지 못했거나, 런 데이터 없이 읽었으면 null 이다.</summary>
        public RunSession Run { get; }
        /// <summary>런 밖 상태를 읽은 칸. 없으면 null 이다.</summary>
        public string Source { get; }
        /// <summary>플레이어에게 알릴 일. 없으면 비어 있다.</summary>
        public IReadOnlyList<SaveNotice> Notices { get; }
        /// <summary>읽지 못한 칸과 런을 잇지 못한 칸. 어느 것도 지우거나 옮기지 않았다.</summary>
        public IReadOnlyList<UnreadableSave> Unreadable { get; }

        /// <summary>
        /// 저장한다. 건드리지 않을 칸을 뺀 칸 가운데 빈칸, 읽지 못하는 칸, 가장 오래된 칸 순서로 하나를 골라 끝까지 쓰고 디스크에 내린 뒤 다시 읽어 확인한다.
        /// 확인이 끝나야 그 칸이 새 저장이 된다. 어디서 실패해도 앞의 저장은 그대로이고 실패한 이유를 돌려준다.
        /// 쓰기 직전에 세 칸을 다시 훑어 판단한다. 이 읽기가 아는 것보다 새 저장이 있거나, 런 데이터 없이 읽었거나, 읽을 때 저장소가 읽지 못한 칸이 있었으면
        /// 저장하지 않는다(다시 읽어야 한다). 실패한 뒤에도 다음 저장은 같은 절차를 밟는다.
        /// </summary>
        public SaveResult Save(SaveData data)
        {
            if (data == null) throw new ArgumentException("data is null");
            return _store.Write(data, _state);
        }
    }

    /// <summary>
    /// 저장 칸 셋(save-0.json, save-1.json, save-2.json)을 돌려 쓴다. 엔진을 쓰지 않는다. 이름 바꾸기와 임시 파일을 쓰지 않는다.
    /// 칸마다 늘어나는 순번이 있고, 온전히 읽히는 칸 가운데 순번이 가장 큰 것이 가장 새 저장이다.
    /// 읽기는 읽기만 하고 아무것도 쓰지 않는다. 쓰기는 지금 상태가 나온 칸을 건드리지 않으므로, 쓰다 꺼지거나 실패해도 시도하기 전의 저장이 남는다.
    /// 한 앱에 하나만 만든다. 살아 있는 읽기 결과는 마지막 <see cref="Load"/> 가 돌려준 것 하나이고, 그 앞의 것으로는 저장할 수 없다.
    /// 두 앱이나 두 SaveStore 가 같은 폴더에 함께 쓰는 것은 지키지 않는다.
    /// </summary>
    public sealed class SaveStore
    {
        public static readonly IReadOnlyList<string> SlotNames = new ReadOnlyCollection<string>(new[] { "save-0.json", "save-1.json", "save-2.json" });
        public const string CopyPrefix = "save-unreadable-";
        public const string CopySuffix = ".json";
        /// <summary>옆에 남긴 파일은 가장 새 것부터 이만큼만 둔다.</summary>
        public const int KeptCopies = 5;

        private readonly ISaveStorage _storage;
        private readonly SaveFormat _format;
        /// <summary>마지막 읽기의 상태. 이것만 저장할 수 있다.</summary>
        private WriteState _live;

        public SaveStore(ISaveStorage storage) : this(storage, SaveFormat.Current) { }

        public SaveStore(ISaveStorage storage, SaveFormat format)
        {
            _storage = storage ?? throw new ArgumentException("storage is null");
            _format = format ?? throw new ArgumentException("format is null");
        }

        /// <summary>
        /// 저장을 읽고 런을 잇는다. 파일을 쓰거나 지우지 않으며, 저장소가 실패해도 예외를 내지 않는다(그 칸을 읽지 못한 것으로 본다).
        /// <list type="bullet">
        /// <item>런 밖 상태(설정, 캐릭터, 펫)는 온전히 읽히는 칸 가운데 순번이 가장 큰 것에서 온다.</item>
        /// <item>그 칸의 런을 잇지 못하면(손상, 게임 데이터 변경) 순번이 큰 것부터 같은 런(같은 런 순서, 같은 런 시드)을 찾아 이어지는 것을 쓴다.
        /// 런만 앞으로 돌아가고 런 밖 상태는 새것 그대로다. 어느 것도 잇지 못하면 런만 버린다.</item>
        /// </list>
        /// runData 가 null 이면 런을 잇지 않고 저장한 런을 그대로 둔다.
        /// </summary>
        public SaveLoad Load(RunData runData)
        {
            var notices = new List<SaveNotice>();
            var slots = ReadSlots();
            var unreadable = slots.Where(slot => slot.Unreadable != null).Select(slot => slot.Unreadable).ToList();
            var readable = Newest(slots);
            if (readable.Count == 0)
            {
                if (unreadable.Count > 0) notices.Add(new SaveNotice(SaveNoticeKind.StartedOver, Describe(unreadable)));
                _live = new WriteState(CanSaveAfter(runData, slots), runData, Array.Empty<string>(), 0);
                return new SaveLoad(this, _live, null, null, null, notices, unreadable);
            }

            var newest = readable[0];
            RunSession session = null;
            SavedRun fitting = null;
            string runFrom = null;
            string misfit = null;
            var misfits = new List<UnreadableSave>();
            if (runData != null && newest.File.Data.Run != null)
            {
                var run = newest.File.Data.Run;
                foreach (var slot in readable)
                {
                    var candidate = slot.File.Data.Run;
                    // 더 오래된 저장에 같은 런이 없다. 다른 런(앞서 끝낸 런)을 되살리지 않는다.
                    if (candidate == null || candidate.RunId != run.RunId || candidate.State.RunSeed != run.State.RunSeed) break;
                    var resume = candidate.Resume(runData);
                    if (resume.Succeeded)
                    {
                        session = resume.Session;
                        fitting = candidate;
                        runFrom = slot.Name;
                        break;
                    }

                    misfit = misfit ?? resume.Problem;
                    misfits.Add(new UnreadableSave(slot.Name, SaveProblem.RunDoesNotFit, resume.Problem));
                }
            }

            // 읽지 못한 칸은 순번을 모르므로, 그것이 더 새 저장이었을 수 있다.
            if (unreadable.Count > 0 || (runFrom != null && runFrom != newest.Name))
                notices.Add(new SaveNotice(SaveNoticeKind.RestoredPrevious, Describe(unreadable.Concat(misfits))));
            if (misfit != null && session == null) notices.Add(new SaveNotice(SaveNoticeKind.RunDiscarded, misfit));

            var data = misfit == null ? newest.File.Data : newest.File.Data.WithRun(fitting);
            var keep = new List<string> { newest.Name };
            if (runFrom != null) keep.Add(runFrom);
            _live = new WriteState(CanSaveAfter(runData, slots), runData, keep, newest.File.Seq);
            return new SaveLoad(this, _live, data, session, newest.Name, notices, unreadable.Concat(misfits));
        }

        /// <summary>
        /// 이 읽기로 저장할 수 있는가. 런 데이터 없이 읽었으면 어느 칸의 런을 지켜야 하는지 모른다.
        /// 읽을 때 저장소가 읽지 못한 칸이 있었으면, 그 칸이 런을 되살릴 칸이었는지 몰라 지킬 칸을 잘못 알 수 있다. 둘 다 다시 읽어야 한다.
        /// </summary>
        private static bool CanSaveAfter(RunData runData, IEnumerable<Slot> slots) =>
            runData != null && slots.All(slot => slot.Unreadable?.Problem != SaveProblem.CannotRead);

        /// <summary>읽은 뒤 저장이 알아야 하는 것. 읽기 하나에 하나다. 지키는 칸과 아는 순번은 확인까지 끝난 저장에서만 바뀐다.</summary>
        internal sealed class WriteState
        {
            internal WriteState(bool canSave, RunData runData, IEnumerable<string> keep, int knownSeq)
            {
                CanSave = canSave;
                RunData = runData;
                Keep = new HashSet<string>(keep);
                KnownSeq = knownSeq;
            }

            public readonly bool CanSave;
            /// <summary>읽을 때의 런 데이터. 저장할 런이 이것으로 이어지는지 본다.</summary>
            public readonly RunData RunData;
            /// <summary>지금 상태가 나온 칸(가장 새 온전한 저장, 런의 출처). 건드리지 않는다.</summary>
            public HashSet<string> Keep;
            /// <summary>이 읽기가 아는 가장 큰 순번. 디스크에 이보다 큰 남의 저장이 있으면 쓰지 않는다.</summary>
            public int KnownSeq;
            /// <summary>확인까지 끝내지 못한 이 읽기의 시도. 칸마다 마지막 것 하나다. 그 칸이 이 바이트 그대로면 남의 저장이 아니지만 믿지도 않는다.</summary>
            public readonly Dictionary<string, byte[]> Unconfirmed = new Dictionary<string, byte[]>();
        }

        /// <summary>
        /// 쓴다. 쓰기 직전에 세 칸을 실제로 다시 훑어 판단한다.
        /// <list type="bullet">
        /// <item>이 읽기가 아는 것보다 큰 순번의 온전한 저장이 있고 그것이 이 읽기의 시도가 아니면, 다른 곳이 더 새 저장을 했으므로 쓰지 않는다(다시 읽어야 한다).</item>
        /// <item>지키는 칸, 지금 가장 새 온전한 칸, 확인하지 못한 이 읽기의 시도가 든 칸, 저장소가 읽지 못한 칸에는 쓰지 않는다.</item>
        /// <item>지키는 칸은 쓴 뒤 다시 읽어 확인에 성공했을 때만 그 칸으로 바뀐다. 실패한 시도는 지키는 칸을 풀지 않는다.</item>
        /// </list>
        /// </summary>
        internal SaveResult Write(SaveData data, WriteState state)
        {
            var kept = new List<string>();
            if (state != _live) return SaveResult.Failed("this store was loaded again after this load; save with the newest load, or load again", kept);
            if (!state.CanSave) return SaveResult.Failed("this load cannot save: it had no run data or a slot could not be read; load again", kept);
            if (data.Run != null)
            {
                var resume = data.Run.Resume(state.RunData);
                if (!resume.Succeeded) return SaveResult.Failed("the run to save does not resume with this load's run data: " + resume.Problem, kept);
            }

            var slots = ReadSlots();
            var lost = slots.FirstOrDefault(slot => slot.Unreadable?.Problem == SaveProblem.CannotRead);
            // 저장소가 읽지 못한 칸은 순번을 몰라, 그보다 작은 순번으로 쓰면 더 새 저장이 묻힐 수 있다.
            if (lost != null) return SaveResult.Failed("cannot read " + lost.Name + " now, so its save number is unknown: " + lost.Unreadable.Detail, kept);
            var readable = Newest(slots);
            bool Unconfirmed(Slot slot) => state.Unconfirmed.TryGetValue(slot.Name, out var attempt) && attempt.SequenceEqual(slot.Bytes);
            var foreign = readable.FirstOrDefault(slot => slot.File.Seq > state.KnownSeq && !Unconfirmed(slot));
            if (foreign != null) return SaveResult.Failed(foreign.Name + " holds a newer save (" + foreign.File.Seq + ") than this load knows (" + state.KnownSeq + "); load again", kept);

            var top = readable.Count == 0 ? state.KnownSeq : Math.Max(state.KnownSeq, readable[0].File.Seq);
            if (top == int.MaxValue) return SaveResult.Failed("the save number is at its limit", kept);
            var seq = top + 1;

            byte[] bytes;
            try
            {
                bytes = _format.Write(data, seq);
                var back = _format.ReadFile(bytes);
                if (!bytes.SequenceEqual(_format.Write(back.Data, back.Seq))) return SaveResult.Failed("the save does not read back the same", kept);
            }
            catch (SaveFormatException e)
            {
                return SaveResult.Failed("the save cannot be read back: " + e.Message, kept);
            }
            catch (ArgumentException e)
            {
                return SaveResult.Failed("the save cannot be written: " + e.Message, kept);
            }

            var untouchable = new HashSet<string>(state.Keep);
            if (readable.Count > 0) untouchable.Add(readable[0].Name);
            foreach (var slot in readable.Where(Unconfirmed)) untouchable.Add(slot.Name);
            var candidates = slots.Where(slot => !untouchable.Contains(slot.Name))
                .OrderBy(slot => IsEmpty(slot) ? 0 : slot.File == null ? 1 : 2)
                .ThenBy(slot => slot.File?.Seq ?? 0)
                .ToList();

            foreach (var slot in candidates)
            {
                if (!IsEmpty(slot) && slot.File == null)
                {
                    var copy = KeepCopy(slot.Bytes);
                    // 남기지 못한 칸에는 쓰지 않고 다른 칸을 본다.
                    if (copy == null) continue;
                    kept.Add(copy);
                }

                state.Unconfirmed[slot.Name] = bytes;
                try
                {
                    _storage.WriteDurably(slot.Name, bytes);
                    var written = _storage.Read(slot.Name);
                    if (written == null || !written.SequenceEqual(bytes)) return SaveResult.Failed(slot.Name + " does not read back what was written", kept);
                }
                catch (Exception e) when (IsStorageFailure(e))
                {
                    return SaveResult.Failed("cannot write " + slot.Name + ": " + e.Message, kept);
                }

                state.Keep = new HashSet<string> { slot.Name };
                state.KnownSeq = seq;
                state.Unconfirmed.Clear();
                return SaveResult.Saved(slot.Name, kept);
            }

            return SaveResult.Failed("no slot can be written: every other slot is kept, unconfirmed, or could not be kept aside; load again", kept);
        }

        internal sealed class Slot
        {
            public string Name;
            public byte[] Bytes;
            public SavedFile File;
            public UnreadableSave Unreadable;
        }

        private static bool IsEmpty(Slot slot) => slot.Bytes == null || slot.Bytes.Length == 0;

        private List<Slot> ReadSlots()
        {
            var slots = new List<Slot>();
            foreach (var name in SlotNames)
            {
                var slot = new Slot { Name = name };
                slots.Add(slot);
                try
                {
                    slot.Bytes = _storage.Read(name);
                }
                catch (Exception e) when (IsStorageFailure(e))
                {
                    slot.Unreadable = new UnreadableSave(name, SaveProblem.CannotRead, e.Message);
                    continue;
                }

                // 0 바이트 칸은 잃을 내용이 없어 빈칸으로 본다.
                if (slot.Bytes == null || slot.Bytes.Length == 0) continue;
                try
                {
                    slot.File = _format.ReadFile(slot.Bytes);
                }
                catch (SaveFormatException e)
                {
                    slot.Unreadable = new UnreadableSave(name, e.Problem, e.Message);
                }
            }

            return slots;
        }

        /// <summary>온전히 읽힌 칸을 순번이 큰 것부터. 순번이 같으면 칸 이름 순서다.</summary>
        private static List<Slot> Newest(IEnumerable<Slot> slots) =>
            slots.Where(slot => slot.File != null).OrderByDescending(slot => slot.File.Seq).ThenBy(slot => slot.Name, StringComparer.Ordinal).ToList();

        /// <summary>
        /// 읽지 못하는 칸의 내용을 옆에 한 벌 남긴다. 남긴 것이 <see cref="KeptCopies"/> 벌을 넘지 않게 가장 오래된 것부터 먼저 지운다.
        /// 지우거나 남기지 못하면 null 이다.
        /// </summary>
        private string KeepCopy(byte[] bytes)
        {
            try
            {
                var copies = Copies();
                foreach (var old in copies.OrderByDescending(copy => copy.Number).Skip(KeptCopies - 1)) _storage.Delete(old.Name);
                var last = copies.Count == 0 ? 0 : copies.Max(copy => copy.Number);
                // 번호가 끝에 닿으면 남길 이름이 없다. 남기지 못한 것으로 본다.
                if (last == int.MaxValue) return null;
                var name = CopyName(last + 1);
                _storage.WriteDurably(name, bytes);
                var written = _storage.Read(name);
                return written != null && written.SequenceEqual(bytes) ? name : null;
            }
            catch (Exception e) when (IsStorageFailure(e))
            {
                return null;
            }
        }

        /// <summary>이 저장소가 남긴 파일. 번호가 표준 모양(앞에 0 이 없는 양의 정수)인 이름만 센다. 지울 때는 읽은 이름 그대로 지운다.</summary>
        private List<(int Number, string Name)> Copies()
        {
            var copies = new List<(int Number, string Name)>();
            foreach (var name in _storage.Names())
            {
                if (!name.StartsWith(CopyPrefix, StringComparison.Ordinal) || !name.EndsWith(CopySuffix, StringComparison.Ordinal)) continue;
                var number = name.Substring(CopyPrefix.Length, name.Length - CopyPrefix.Length - CopySuffix.Length);
                if (int.TryParse(number, NumberStyles.None, CultureInfo.InvariantCulture, out var n) && n > 0 && CopyName(n) == name) copies.Add((n, name));
            }

            return copies;
        }

        private static string CopyName(int number) => CopyPrefix + number.ToString(CultureInfo.InvariantCulture) + CopySuffix;

        private static bool IsStorageFailure(Exception e) =>
            e is System.IO.IOException || e is UnauthorizedAccessException || e is System.Security.SecurityException;

        private static string Describe(IEnumerable<UnreadableSave> unreadable) =>
            string.Join("; ", unreadable.Select(file => file.Name + " (" + file.Problem + ": " + file.Detail + ")"));
    }
}
