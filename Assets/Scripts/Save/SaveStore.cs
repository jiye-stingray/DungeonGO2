using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using DungeonGO2.Run;

namespace DungeonGO2.Save
{
    /// <summary>
    /// 저장 파일이 놓이는 곳. 이름은 한 폴더 안의 파일 이름이다. 기기에서는 파일 시스템이고, 테스트는 메모리로 갈아 끼워 도중에 꺼지는 경우를 만든다.
    /// </summary>
    public interface ISaveStorage
    {
        /// <summary>파일 내용. 없으면 null 이다.</summary>
        byte[] Read(string name);

        /// <summary>새 파일을 만들거나 덮어써 끝까지 쓰고, 돌아오기 전에 디스크에 내린다.</summary>
        void WriteDurably(string name, byte[] bytes);

        /// <summary>파일 이름을 바꾼다. to 는 없어야 한다.</summary>
        void Move(string from, string to);

        /// <summary>파일을 지운다. 없으면 아무 일도 없다.</summary>
        void Delete(string name);

        bool Exists(string name);
    }

    /// <summary>플레이어에게 알릴 일.</summary>
    public enum SaveNoticeKind
    {
        /// <summary>마지막 저장을 읽지 못했거나 그 런을 잇지 못해, 바로 앞 저장(의 런)으로 이어 간다.</summary>
        RestoredPrevious,
        /// <summary>저장을 하나도 읽지 못해 처음부터 시작한다. 읽지 못한 파일은 옆에 남겼다.</summary>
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

    /// <summary>읽지 못한 파일 하나와 그 이유, 옆에 남긴 이름.</summary>
    public sealed class UnreadableSave
    {
        internal UnreadableSave(string name, SaveProblem problem, string detail, string keptAs)
        {
            Name = name;
            Problem = problem;
            Detail = detail;
            KeptAs = keptAs;
        }

        public string Name { get; }
        public SaveProblem Problem { get; }
        public string Detail { get; }
        /// <summary>지우지 않고 옮겨 둔 이름.</summary>
        public string KeptAs { get; }
    }

    /// <summary>저장을 읽은 결과.</summary>
    public sealed class SaveLoad
    {
        internal SaveLoad(SaveData data, RunSession run, string source, IEnumerable<SaveNotice> notices, IEnumerable<UnreadableSave> unreadable, string repairProblem)
        {
            RepairProblem = repairProblem;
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
        /// <summary>읽은 파일 이름. 없으면 null 이다.</summary>
        public string Source { get; }
        /// <summary>플레이어에게 알릴 일. 없으면 비어 있다.</summary>
        public IReadOnlyList<SaveNotice> Notices { get; }
        /// <summary>읽지 못했거나 런을 잇지 못해 옆에 옮긴 파일.</summary>
        public IReadOnlyList<UnreadableSave> Unreadable { get; }
        /// <summary>
        /// 런을 잇지 못한 저장을 합친 결과로 고쳐 쓰지 못한 이유(디스크가 참 등). 고쳐 썼거나 고칠 것이 없었으면 null 이다.
        /// 읽은 내용은 그대로 쓸 수 있다. 다음 저장 전에 고쳐지지 않았으면 그 저장이 런을 잇지 못하는 파일을 바로 앞 저장으로 밀어낸다.
        /// </summary>
        public string RepairProblem { get; }
    }

    /// <summary>
    /// 저장 파일 하나(save.json)와 바로 앞 저장 한 벌(save.json.bak)을 다룬다. 엔진을 쓰지 않는다.
    /// 쓰기는 임시 파일에 끝까지 쓴 뒤 이름을 바꾸므로, 어느 단계에서 꺼져도 새 저장이나 바로 앞 저장 중 하나는 온전하다.
    /// 읽지 못한 파일은 지우지 않고 save.unreadable-번호.json 으로 옆에 남긴다.
    /// </summary>
    public sealed class SaveStore
    {
        public const string MainName = "save.json";
        public const string TempName = "save.json.tmp";
        public const string PreviousName = "save.json.bak";
        private const string UnreadablePrefix = "save.unreadable-";

        private readonly ISaveStorage _storage;
        private readonly SaveFormat _format;
        /// <summary>읽을 때 런을 잇지 못한 지금 저장을 고쳐 쓰지 못했다. 다음 저장은 그 파일을 바로 앞 저장으로 밀지 않고 옆에 옮긴다.</summary>
        private bool _mainDoesNotFit;

        public SaveStore(ISaveStorage storage) : this(storage, SaveFormat.Current) { }

        public SaveStore(ISaveStorage storage, SaveFormat format)
        {
            _storage = storage ?? throw new ArgumentException("storage is null");
            _format = format ?? throw new ArgumentException("format is null");
        }

        /// <summary>
        /// 저장한다. 1) 임시 파일에 끝까지 쓰고 디스크에 내린다. 2) 지금 저장을 바로 앞 저장으로 옮긴다. 3) 임시 파일을 지금 저장으로 옮긴다.
        /// 디스크가 찼을 때처럼 쓰지 못하면 저장소의 예외가 그대로 나가고, 앞의 저장은 그대로다.
        /// 이 저장소로 읽을 때 런을 잇지 못한 지금 저장을 고쳐 쓰지 못했으면(<see cref="SaveLoad.RepairProblem"/>), 2) 에서 그 파일을 바로 앞 저장으로 밀지 않고 옆에 옮겨
        /// 좋은 바로 앞 저장을 그대로 둔다. 그래서 읽기와 저장은 같은 저장소로 한다.
        /// </summary>
        public void Save(SaveData data)
        {
            var bytes = _format.Write(data);
            _storage.WriteDurably(TempName, bytes);
            if (_storage.Exists(MainName))
            {
                if (_mainDoesNotFit)
                {
                    MoveAside(MainName, "the run did not fit and the load could not rewrite the save", null);
                }
                else
                {
                    _storage.Delete(PreviousName);
                    _storage.Move(MainName, PreviousName);
                }
            }

            _storage.Move(TempName, MainName);
            _mainDoesNotFit = false;
        }

        /// <summary>
        /// 저장을 읽고 런을 잇는다.
        /// <list type="bullet">
        /// <item>런 밖 상태(설정, 캐릭터, 펫)는 지금 저장 → 임시 파일 → 바로 앞 저장 순으로 처음 온전히 읽히는 것에서 온다.</item>
        /// <item>임시 파일은 쓰기 1) 을 끝낸 뒤 3) 전에 꺼졌을 때만 온전히 남고, 그때는 지금 저장보다 새것이다. 지금 저장이 온전하면 그 쓰기는 없던 것으로 본다.
        /// 남은 임시 파일은 다음 저장이 덮어쓰므로 옆에 남기지 않는다. 읽지 못하는 임시 파일은 쓰다 끊긴 것이라 알리지 않는다.</item>
        /// <item>읽지 못한 지금 저장과 바로 앞 저장은 옆에 옮겨 남긴다. 그래야 다음 저장이 깨진 파일을 바로 앞 저장 자리에 밀어 넣지 않는다.</item>
        /// <item>그 저장의 런을 잇지 못하면(손상, 게임 데이터 변경) 더 오래된 저장에서 같은 런(같은 런 순서, 같은 런 시드)을 찾아 이어지는 것을 쓴다.
        /// 런만 한 걸음 앞으로 돌아가고 런 밖 상태는 새것 그대로다. 어느 것도 잇지 못하면 런만 버린다.
        /// 그 합친 결과를 바로 지금 저장으로 고쳐 쓰고, 런을 잇지 못한 가장 새 파일은 옆에 옮긴다(<see cref="Repair"/>).</item>
        /// </list>
        /// runData 가 null 이면 런을 잇지 않고 저장한 런을 그대로 둔다.
        /// </summary>
        public SaveLoad Load(RunData runData)
        {
            var notices = new List<SaveNotice>();
            var unreadable = new List<UnreadableSave>();
            SaveData newest = null;
            string newestName = null;
            var lostNewer = false;
            RunSession session = null;
            SavedRun fitting = null;
            string runFrom = null;
            var misfits = new List<string>();

            foreach (var name in new[] { MainName, TempName, PreviousName })
            {
                if (!_storage.Exists(name)) continue;
                var bytes = _storage.Read(name);
                var data = name == TempName ? TryReadQuietly(bytes) : TryRead(name, bytes, unreadable);
                if (data == null)
                {
                    if (newest == null && name != TempName) lostNewer = true;
                    continue;
                }

                if (newest == null)
                {
                    newest = data;
                    newestName = name;
                    if (runData == null || data.Run == null) break;
                }
                else if (data.Run == null || data.Run.RunId != newest.Run.RunId || data.Run.State.RunSeed != newest.Run.State.RunSeed)
                {
                    // 임시 파일은 끝나지 않은 쓰기라 건너뛰고 바로 앞 저장을 본다.
                    if (name == TempName) continue;
                    // 더 오래된 저장에 같은 런이 없다. 다른 런(앞서 끝낸 런)을 되살리지 않는다.
                    break;
                }

                var resume = data.Run.Resume(runData);
                if (resume.Succeeded)
                {
                    session = resume.Session;
                    fitting = data.Run;
                    runFrom = name;
                    break;
                }

                misfits.Add(resume.Problem);
            }

            if (newest == null)
            {
                if (unreadable.Count > 0) notices.Add(new SaveNotice(SaveNoticeKind.StartedOver, Describe(unreadable)));
                return new SaveLoad(null, null, null, notices, unreadable, null);
            }

            var result = misfits.Count == 0 ? newest : newest.WithRun(fitting);
            string repairProblem = null;
            if (misfits.Count > 0)
            {
                repairProblem = Repair(result, newestName, misfits[0], unreadable);
            }
            else if (newestName == TempName)
            {
                // 지금 저장이 없거나 옆에 옮겨졌으므로 임시 파일이 지금 저장 자리로 간다.
                _storage.Move(TempName, MainName);
            }

            // 임시 파일은 지금 저장보다 새것이라, 지금 저장을 읽지 못했어도 잃은 것이 없다.
            var wentBack = (lostNewer && newestName != TempName) || (runFrom != null && runFrom != newestName);
            if (wentBack) notices.Add(new SaveNotice(SaveNoticeKind.RestoredPrevious, Describe(unreadable)));
            if (misfits.Count > 0 && session == null) notices.Add(new SaveNotice(SaveNoticeKind.RunDiscarded, misfits[0]));

            return new SaveLoad(result, session, newestName, notices, unreadable, repairProblem);
        }

        /// <summary>
        /// 가장 새 저장의 런을 잇지 못했을 때, 합친 결과(런 밖 상태는 가장 새 저장, 런은 이어진 더 오래된 저장 또는 없음)를 바로 지금 저장으로 쓴다.
        /// 그래야 다음 저장이 런을 잇지 못하는 파일을 바로 앞 저장 자리로 밀어 넣어 좋은 바로 앞 저장을 지우지 않는다.
        /// <list type="bullet">
        /// <item>가장 새 것이 지금 저장: 임시 파일에 쓰고, 지금 저장을 옆에 옮기고, 임시 파일을 지금 저장으로 옮긴다.</item>
        /// <item>가장 새 것이 임시 파일: 지금 저장 자리가 비어 있으므로 거기에 바로 쓰고, 임시 파일을 옆에 옮긴다.
        /// 쓰다 끊긴 지금 저장은 다음에 읽을 때 옆에 옮겨지고 임시 파일이 그대로 남아 있다.</item>
        /// <item>가장 새 것이 바로 앞 저장: 지금 저장 자리가 비어 있으므로 임시 파일에 쓰고 지금 저장으로 옮긴다.</item>
        /// </list>
        /// 바로 앞 저장은 건드리지 않는다. 어느 단계에서 꺼져도 다음에 읽으면 같은 결과가 나온다.
        /// 디스크가 찼을 때처럼 쓰지 못하면 그 이유를 돌려주고, 읽은 내용은 그대로 쓴다. 파일은 다음 읽기나 이 저장소의 다음 저장이 고친다.
        /// 가장 새 것이 임시 파일일 때 지금 저장 자리에 쓰다 만 파일이 남으면, 그 파일도 다음 저장이 바로 앞 저장으로 밀지 않는다.
        /// </summary>
        private string Repair(SaveData result, string newestName, string problem, List<UnreadableSave> unreadable)
        {
            var bytes = _format.Write(result);
            // 지금 저장 자리에 합친 결과가 놓이기 전까지는, 그 자리의 파일(런을 잇지 못한 것, 쓰다 만 것)이 바로 앞 저장이 되면 안 된다.
            _mainDoesNotFit = true;
            try
            {
                if (newestName == TempName)
                {
                    _storage.WriteDurably(MainName, bytes);
                    _mainDoesNotFit = false;
                    MoveAside(TempName, problem, unreadable);
                    return null;
                }

                _storage.WriteDurably(TempName, bytes);
                if (newestName == MainName) MoveAside(MainName, problem, unreadable);
                _storage.Move(TempName, MainName);
                _mainDoesNotFit = false;
                return null;
            }
            catch (Exception e) when (e is System.IO.IOException || e is UnauthorizedAccessException)
            {
                return e.Message;
            }
        }

        /// <summary>런을 잇지 못한 파일을 지우지 않고 옆에 옮긴다.</summary>
        private void MoveAside(string name, string problem, List<UnreadableSave> unreadable)
        {
            var keptAs = FreeUnreadableName();
            _storage.Move(name, keptAs);
            unreadable?.Add(new UnreadableSave(name, SaveProblem.RunDoesNotFit, problem, keptAs));
        }

        /// <summary>읽는다. 읽지 못하면 옆에 옮겨 남기고 null 이다.</summary>
        private SaveData TryRead(string name, byte[] bytes, List<UnreadableSave> unreadable)
        {
            try
            {
                return _format.Read(bytes);
            }
            catch (SaveFormatException e)
            {
                var keptAs = FreeUnreadableName();
                _storage.Move(name, keptAs);
                unreadable.Add(new UnreadableSave(name, e.Problem, e.Message, keptAs));
                return null;
            }
        }

        private SaveData TryReadQuietly(byte[] bytes)
        {
            try
            {
                return _format.Read(bytes);
            }
            catch (SaveFormatException)
            {
                return null;
            }
        }

        private string FreeUnreadableName()
        {
            for (var n = 1; ; n++)
            {
                var name = UnreadablePrefix + n.ToString(CultureInfo.InvariantCulture) + ".json";
                if (!_storage.Exists(name)) return name;
            }
        }

        private static string Describe(IEnumerable<UnreadableSave> unreadable) =>
            string.Join("; ", unreadable.Select(file => file.Name + " (" + file.Problem + ": " + file.Detail + ") kept as " + file.KeptAs));
    }
}
