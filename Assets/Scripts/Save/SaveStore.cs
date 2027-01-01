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
    /// 앱이 켜져 있는 동안 이것 하나로 저장한다.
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
        /// 런 데이터 없이 읽었으면 어느 칸의 런을 지켜야 하는지 몰라 저장하지 않는다. 읽은 뒤 칸들이 이 저장 말고 다른 일로 바뀌었으면 저장하지 않는다(다시 읽어야 한다).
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
                return new SaveLoad(this, new WriteState(runData != null, slots, Array.Empty<string>(), 1), null, null, null, notices, unreadable);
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
            var state = new WriteState(runData != null, slots, keep, newest.File.Seq == int.MaxValue ? int.MaxValue : newest.File.Seq + 1);
            return new SaveLoad(this, state, data, session, newest.Name, notices, unreadable.Concat(misfits));
        }

        /// <summary>읽은 뒤 저장이 알아야 하는 것. 읽기 하나에 하나이고, 저장할 때마다 바뀐다.</summary>
        internal sealed class WriteState
        {
            internal WriteState(bool canSave, IEnumerable<Slot> slots, IEnumerable<string> keep, int nextSeq)
            {
                CanSave = canSave;
                Expected = slots.ToDictionary(slot => slot.Name, Fingerprint);
                Keep = new HashSet<string>(keep);
                NextSeq = nextSeq;
            }

            /// <summary>런 데이터와 함께 읽었는가.</summary>
            public readonly bool CanSave;
            /// <summary>칸마다 있어야 할 모습(<see cref="Fingerprint"/>). 이 저장소가 쓰다 실패한 칸은 <see cref="AnyContent"/> 다.</summary>
            public readonly Dictionary<string, string> Expected;
            /// <summary>칸마다 이 저장소가 마지막으로 쓰려 한 순번.</summary>
            public readonly Dictionary<string, int> Attempts = new Dictionary<string, int>();
            /// <summary>지금 상태가 나온 칸. 건드리지 않는다.</summary>
            public HashSet<string> Keep;
            public int NextSeq;
        }

        private const string AnyContent = "any";

        /// <summary>칸의 모습: 없음, 읽지 못함, 저장소가 읽지 못함, 순번.</summary>
        private static string Fingerprint(Slot slot) =>
            slot.Unreadable?.Problem == SaveProblem.CannotRead ? "cannot-read"
            : slot.File != null ? "seq:" + slot.File.Seq.ToString(CultureInfo.InvariantCulture)
            : IsEmpty(slot) ? "empty"
            : "unreadable";

        /// <summary>
        /// 쓴다. 지금 상태가 나온 칸과 지금 디스크에서 가장 새 칸은 건드리지 않는다. 순번은 지금 디스크에서 읽히는 어느 칸보다 크다.
        /// 가장 새 칸이 이 저장소가 쓰다 확인에서 실패한 그 순번이면, 온전히 읽히는 지금 상태이므로 그 칸 하나만 지킨다.
        /// 읽은 뒤 칸의 모습이 이 저장소가 쓴 것 말고 달라졌거나(잠깐 읽지 못했던 칸이 읽힘, 다른 곳의 저장) 어느 칸을 읽을 수조차 없으면,
        /// 지킬 칸을 알 수 없어 쓰지 않는다.
        /// </summary>
        internal SaveResult Write(SaveData data, WriteState state)
        {
            var kept = new List<string>();
            if (!state.CanSave) return SaveResult.Failed("the save was loaded without run data, so the slot holding the run to keep is unknown", kept);
            var slots = ReadSlots();
            var cannotRead = slots.FirstOrDefault(slot => slot.Unreadable != null && slot.Unreadable.Problem == SaveProblem.CannotRead);
            if (cannotRead != null) return SaveResult.Failed("cannot read " + cannotRead.Name + ": " + cannotRead.Unreadable.Detail, kept);
            var changed = slots.FirstOrDefault(slot => state.Expected[slot.Name] != AnyContent && state.Expected[slot.Name] != Fingerprint(slot));
            if (changed != null) return SaveResult.Failed(changed.Name + " changed since the load (" + state.Expected[changed.Name] + " -> " + Fingerprint(changed) + "); load again", kept);

            var readable = Newest(slots);
            if (state.NextSeq == int.MaxValue || (readable.Count > 0 && readable[0].File.Seq == int.MaxValue)) return SaveResult.Failed("the save number is at its limit", kept);
            var seq = Math.Max(state.NextSeq, readable.Count == 0 ? 1 : readable[0].File.Seq + 1);
            // 실패한 시도도 순번을 하나 쓴다. 다 쓰고 확인에서 실패한 칸과 다음 시도가 같은 순번을 갖지 않게 한다.
            state.NextSeq = seq + 1;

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

            var ownNewest = readable.Count > 0 && state.Attempts.TryGetValue(readable[0].Name, out var attempted) && attempted == readable[0].File.Seq;
            var untouchable = ownNewest ? new HashSet<string>() : new HashSet<string>(state.Keep);
            if (readable.Count > 0) untouchable.Add(readable[0].Name);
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

                state.Expected[slot.Name] = AnyContent;
                state.Attempts[slot.Name] = seq;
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

                state.Expected[slot.Name] = "seq:" + seq.ToString(CultureInfo.InvariantCulture);
                state.Keep = new HashSet<string> { slot.Name };
                return SaveResult.Saved(slot.Name, kept);
            }

            return SaveResult.Failed("no slot can be written: every other slot is in use or could not be kept aside", kept);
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

                if (slot.Bytes == null) continue;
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
                var numbers = Copies();
                foreach (var old in numbers.OrderByDescending(n => n).Skip(KeptCopies - 1)) _storage.Delete(CopyName(old));
                var name = CopyName((numbers.Count == 0 ? 0 : numbers.Max()) + 1);
                _storage.WriteDurably(name, bytes);
                var written = _storage.Read(name);
                return written != null && written.SequenceEqual(bytes) ? name : null;
            }
            catch (Exception e) when (IsStorageFailure(e))
            {
                return null;
            }
        }

        private List<int> Copies()
        {
            var numbers = new List<int>();
            foreach (var name in _storage.Names())
            {
                if (!name.StartsWith(CopyPrefix, StringComparison.Ordinal) || !name.EndsWith(CopySuffix, StringComparison.Ordinal)) continue;
                var number = name.Substring(CopyPrefix.Length, name.Length - CopyPrefix.Length - CopySuffix.Length);
                if (int.TryParse(number, NumberStyles.None, CultureInfo.InvariantCulture, out var n)) numbers.Add(n);
            }

            return numbers;
        }

        private static string CopyName(int number) => CopyPrefix + number.ToString(CultureInfo.InvariantCulture) + CopySuffix;

        private static bool IsStorageFailure(Exception e) => e is System.IO.IOException || e is UnauthorizedAccessException;

        private static string Describe(IEnumerable<UnreadableSave> unreadable) =>
            string.Join("; ", unreadable.Select(file => file.Name + " (" + file.Problem + ": " + file.Detail + ")"));
    }
}
