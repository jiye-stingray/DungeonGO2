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
        /// <summary>마지막 저장을 읽지 못해 바로 앞 저장으로 이어 간다.</summary>
        RestoredPrevious,
        /// <summary>저장을 하나도 읽지 못해 처음부터 시작한다. 읽지 못한 파일은 옆에 남겼다.</summary>
        StartedOver,
        /// <summary>게임 데이터가 바뀌어 진행 중이던 런을 잇지 못했다. 런 밖 상태는 그대로다.</summary>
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
        internal SaveLoad(SaveData data, RunSession run, string source, IEnumerable<SaveNotice> notices, IEnumerable<UnreadableSave> unreadable)
        {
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
        /// <summary>쓰지 못해 옆에 옮겨 남긴 파일.</summary>
        public IReadOnlyList<UnreadableSave> Unreadable { get; }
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

        public SaveStore(ISaveStorage storage) : this(storage, SaveFormat.Current) { }

        public SaveStore(ISaveStorage storage, SaveFormat format)
        {
            _storage = storage ?? throw new ArgumentException("storage is null");
            _format = format ?? throw new ArgumentException("format is null");
        }

        /// <summary>
        /// 저장한다. 1) 임시 파일에 끝까지 쓰고 디스크에 내린다. 2) 지금 저장을 바로 앞 저장으로 옮긴다. 3) 임시 파일을 지금 저장으로 옮긴다.
        /// 디스크가 찼을 때처럼 쓰지 못하면 저장소의 예외가 그대로 나가고, 앞의 저장은 그대로다.
        /// </summary>
        public void Save(SaveData data)
        {
            var bytes = _format.Write(data);
            _storage.WriteDurably(TempName, bytes);
            if (_storage.Exists(MainName))
            {
                _storage.Delete(PreviousName);
                _storage.Move(MainName, PreviousName);
            }

            _storage.Move(TempName, MainName);
        }

        /// <summary>
        /// 저장을 읽고 런을 잇는다. 지금 저장 → 임시 파일 → 바로 앞 저장 순으로, 온전히 읽히고 런까지 이어지는 첫 것을 쓴다.
        /// <list type="bullet">
        /// <item>임시 파일은 쓰기 1) 을 끝낸 뒤 3) 전에 꺼졌을 때만 온전히 남고, 그때는 지금 저장보다 새것이다. 지금 저장이 온전하면 그 쓰기는 없던 것으로 본다.
        /// 남은 임시 파일은 다음 저장이 덮어쓰므로 옆에 남기지 않는다. 읽지 못하는 임시 파일은 쓰다 끊긴 것이라 알리지 않는다.</item>
        /// <item>읽지 못한 지금 저장과 바로 앞 저장은 옆에 옮겨 남긴다. 그래야 다음 저장이 깨진 파일을 바로 앞 저장 자리에 밀어 넣지 않는다.</item>
        /// <item>읽혔지만 런을 잇지 못하는 저장은 뒤의 것을 본다. 뒤의 것이 이어지면 앞의 것도 옆에 옮겨 남기고 바로 앞 저장으로 돌아간다(런이 깨진 저장).
        /// 어느 것도 잇지 못하면 런을 잇지 못한 첫 저장에서 런만 비운다(게임 데이터가 바뀐 런). 런 밖 상태는 그 저장의 것이다.</item>
        /// </list>
        /// runData 가 null 이면 런을 잇지 않고 저장한 런을 그대로 둔다.
        /// </summary>
        public SaveLoad Load(RunData runData)
        {
            var notices = new List<SaveNotice>();
            var unreadable = new List<UnreadableSave>();
            (string Name, SaveData Data, string Problem)? runLess = null;
            var lostNewer = false;

            foreach (var name in new[] { MainName, TempName, PreviousName })
            {
                if (!_storage.Exists(name)) continue;
                var data = name == TempName ? TryReadQuietly(name) : TryRead(name, unreadable);
                if (data == null)
                {
                    lostNewer |= name != TempName;
                    continue;
                }

                var resume = runData == null || data.Run == null ? null : data.Run.Resume(runData);
                if (resume != null && !resume.Succeeded)
                {
                    runLess = runLess ?? (name, data, resume.Problem);
                    lostNewer = true;
                    continue;
                }

                // 런까지 이어지는 저장. 앞에서 런을 잇지 못한 지금 저장은 옆에 남긴다.
                if (runLess?.Name == MainName) SetAside(MainName, SaveProblem.RunDoesNotFit, runLess.Value.Problem, unreadable);
                if (name == TempName) _storage.Move(TempName, MainName);
                if (name == PreviousName && lostNewer) notices.Add(new SaveNotice(SaveNoticeKind.RestoredPrevious, Describe(unreadable)));
                return new SaveLoad(data, resume?.Session, name, notices, unreadable);
            }

            if (runLess.HasValue)
            {
                var (name, data, problem) = runLess.Value;
                if (name == TempName && !_storage.Exists(MainName)) _storage.Move(TempName, MainName);
                if (name == PreviousName && unreadable.Any(file => file.Name == MainName)) notices.Add(new SaveNotice(SaveNoticeKind.RestoredPrevious, Describe(unreadable)));
                notices.Add(new SaveNotice(SaveNoticeKind.RunDiscarded, problem));
                return new SaveLoad(data.WithRun(null), null, name, notices, unreadable);
            }

            if (unreadable.Count > 0) notices.Add(new SaveNotice(SaveNoticeKind.StartedOver, Describe(unreadable)));
            return new SaveLoad(null, null, null, notices, unreadable);
        }

        /// <summary>읽는다. 읽지 못하면 옆에 옮겨 남기고 null 이다.</summary>
        private SaveData TryRead(string name, List<UnreadableSave> unreadable)
        {
            try
            {
                return _format.Read(_storage.Read(name));
            }
            catch (SaveFormatException e)
            {
                SetAside(name, e.Problem, e.Message, unreadable);
                return null;
            }
        }

        /// <summary>쓰지 못하는 파일을 지우지 않고 save.unreadable-번호.json 으로 옮긴다.</summary>
        private void SetAside(string name, SaveProblem problem, string detail, List<UnreadableSave> unreadable)
        {
            var keptAs = FreeUnreadableName();
            _storage.Move(name, keptAs);
            unreadable.Add(new UnreadableSave(name, problem, detail, keptAs));
        }

        private SaveData TryReadQuietly(string name)
        {
            try
            {
                return _format.Read(_storage.Read(name));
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
