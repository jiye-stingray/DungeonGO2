using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using DungeonGO2.Battle;
using DungeonGO2.Hero;
using DungeonGO2.Adventure;
using DungeonGO2.Run;

namespace DungeonGO2.Save
{
    /// <summary>
    /// 저장 파일 하나의 내용. 런 밖 상태(설정, 캐릭터, 펫, 모험 기록)와 진행 중인 런 하나다. 만든 뒤 바뀌지 않는다.
    /// 개인 정보, 계정, 기기 번호, 시각은 담지 않는다.
    /// </summary>
    public sealed class SaveData
    {
        /// <param name="progress">모험 기록(깬 도전 단계). null 이면 아무 챕터도 깨지 않은 기록이다.</param>
        public SaveData(GameSettings settings, CharacterCollection characters, PetCollection pets, SavedRun run, AdventureProgress progress = null)
        {
            Settings = settings ?? throw new ArgumentException("settings is null");
            Characters = characters ?? throw new ArgumentException("characters is null");
            Pets = pets ?? throw new ArgumentException("pets is null");
            Progress = progress ?? AdventureProgress.Empty;
            if (run != null && run.RaisedRecord && !(Progress.ClearedOf(run.RunId) >= run.Adventure.Challenge))
            {
                throw new ArgumentException("the run raised the record of " + run.RunId + " but the progress does not hold it");
            }

            Run = run;
        }

        /// <summary>아무것도 가지지 않은 새 저장. 처음 주는 캐릭터와 펫은 부르는 쪽이 얹는다.</summary>
        public static SaveData Empty { get; } = new SaveData(GameSettings.Default, CharacterCollection.Empty, PetCollection.Empty, null);

        public GameSettings Settings { get; }
        public CharacterCollection Characters { get; }
        public PetCollection Pets { get; }
        /// <summary>이어할 런. 없으면 null 이다. 하나만 둔다(11 규칙 7-5).</summary>
        public SavedRun Run { get; }
        /// <summary>런 밖에 남는 모험 기록: 챕터마다 깬 가장 높은 도전 단계(11 규칙 9-1).</summary>
        public AdventureProgress Progress { get; }

        public SaveData WithSettings(GameSettings settings) => new SaveData(settings, Characters, Pets, Run, Progress);
        public SaveData WithCharacters(CharacterCollection characters) => new SaveData(Settings, characters, Pets, Run, Progress);
        public SaveData WithPets(PetCollection pets) => new SaveData(Settings, Characters, pets, Run, Progress);
        /// <summary>런을 바꾼다. null 이면 런을 비운다. 모험 기록은 그대로다. 이긴 모험을 기록하려면 <see cref="WithAdventure"/> 를 쓴다.</summary>
        public SaveData WithRun(SavedRun run) => new SaveData(Settings, Characters, Pets, run, Progress);

        /// <summary>
        /// 모험을 런으로 담는다. null 이면 런을 비운다. 이긴 모험이 처음 들어올 때 한 번만 그 챕터의 깬 단계를 기록하고(더 높은 단계로 이겼을 때만 올린다),
        /// 기록을 올렸는지를 런에 남긴다. 지금 든 런이 이미 이긴 같은 모험이면(결과 창에서 다시 저장, 껐다 켠 뒤) 기록을 다시 보지 않고 남긴 것을 그대로 둔다.
        /// </summary>
        public SaveData WithAdventure(AdventureState adventure)
        {
            if (adventure == null) return WithRun(null);
            if (adventure.Phase != AdventurePhase.Won) return WithRun(new SavedRun(adventure.ChapterId, adventure));
            var fresh = new SavedRun(adventure.ChapterId, adventure);
            if (Run != null && Run.SameRunAs(fresh) && Run.Adventure.Phase == AdventurePhase.Won) return WithRun(new SavedRun(adventure.ChapterId, adventure, Run.RaisedRecord));
            var before = Progress.ClearedOf(adventure.ChapterId);
            var raised = before == null || adventure.Challenge > before.Value;
            return new SaveData(Settings, Characters, Pets, new SavedRun(adventure.ChapterId, adventure, raised), Progress.WithWin(adventure.ChapterId, adventure.Challenge));
        }
    }

    /// <summary>
    /// 런 밖에 남는 모험 기록(11 규칙 9-1, 11-1). 챕터 키마다 깬 가장 높은 도전 단계(보통으로 깼으면 0)를 든다. 깬 적이 없는 챕터는 없다.
    /// 어느 단계까지 고를 수 있는지는 도전 단계 정의가 이 값으로 정한다.
    /// </summary>
    public sealed class AdventureProgress
    {
        public AdventureProgress(IEnumerable<KeyValuePair<string, int>> cleared)
        {
            var map = new SortedDictionary<string, int>(StringComparer.Ordinal);
            foreach (var pair in cleared ?? throw new ArgumentException("cleared is null"))
            {
                if (string.IsNullOrEmpty(pair.Key)) throw new ArgumentException("a chapter id is empty");
                if (pair.Value < 0) throw new ArgumentException("chapter " + pair.Key + ": cleared must be 0 or more");
                if (map.ContainsKey(pair.Key)) throw new ArgumentException("chapter " + pair.Key + " is cleared twice");
                map.Add(pair.Key, pair.Value);
            }

            Cleared = new ReadOnlyDictionary<string, int>(map);
        }

        public static AdventureProgress Empty { get; } = new AdventureProgress(Enumerable.Empty<KeyValuePair<string, int>>());

        /// <summary>챕터 키와 깬 가장 높은 도전 단계. 키 순서로 늘어놓는다.</summary>
        public IReadOnlyDictionary<string, int> Cleared { get; }

        /// <summary>그 챕터에서 깬 가장 높은 단계. 깬 적이 없으면 null 이다.</summary>
        public int? ClearedOf(string chapterId) => chapterId != null && Cleared.TryGetValue(chapterId, out var level) ? level : (int?)null;

        /// <summary>그 챕터를 그 단계로 이긴 기록. 깬 단계는 내려가지 않는다.</summary>
        public AdventureProgress WithWin(string chapterId, int challenge)
        {
            if (challenge < 0) throw new ArgumentException("challenge is negative");
            var map = Cleared.ToDictionary(pair => pair.Key, pair => pair.Value);
            map[chapterId ?? throw new ArgumentException("chapterId is null")] = Math.Max(challenge, ClearedOf(chapterId) ?? 0);
            return new AdventureProgress(map);
        }
    }

    /// <summary>전투 사이에 남는 설정(01 규칙 7-4).</summary>
    public sealed class GameSettings
    {
        public GameSettings(int speed, bool autoBattle)
        {
            if (speed < 1) throw new ArgumentException("speed must be 1 or more");
            Speed = speed;
            AutoBattle = autoBattle;
        }

        public static GameSettings Default { get; } = new GameSettings(1, false);

        /// <summary>연출 배속. 판의 배속 목록에 없으면 쓰는 쪽이 목록의 첫 값을 쓴다.</summary>
        public int Speed { get; }
        public bool AutoBattle { get; }
    }

    /// <summary>플레이어가 가진 캐릭터(08 CharacterCollection).</summary>
    public sealed class CharacterCollection
    {
        public CharacterCollection(IEnumerable<KeyValuePair<string, int>> owned, string selectedId)
        {
            var list = (owned ?? throw new ArgumentException("owned is null")).ToList();
            var map = new SortedDictionary<string, int>(StringComparer.Ordinal);
            foreach (var pair in list)
            {
                if (string.IsNullOrEmpty(pair.Key)) throw new ArgumentException("a character id is empty");
                if (pair.Value < 1) throw new ArgumentException("character " + pair.Key + ": level must be 1 or more");
                if (map.ContainsKey(pair.Key)) throw new ArgumentException("character " + pair.Key + " is owned twice");
                map.Add(pair.Key, pair.Value);
            }

            if (selectedId != null && !map.ContainsKey(selectedId)) throw new ArgumentException("selectedId " + selectedId + " is not owned");
            Owned = new ReadOnlyDictionary<string, int>(map);
            SelectedId = selectedId;
        }

        public static CharacterCollection Empty { get; } = new CharacterCollection(Enumerable.Empty<KeyValuePair<string, int>>(), null);

        /// <summary>캐릭터 키와 그 캐릭터의 레벨. 키 순서로 늘어놓는다.</summary>
        public IReadOnlyDictionary<string, int> Owned { get; }
        /// <summary>마지막으로 고른 캐릭터. 가진 것 중 하나이거나 null 이다.</summary>
        public string SelectedId { get; }
    }

    /// <summary>플레이어가 가진 펫 하나(09 PetInstance). 정의 대신 키만 담는다.</summary>
    public sealed class OwnedPet
    {
        public OwnedPet(string petId, int level, int evolution)
        {
            if (string.IsNullOrEmpty(petId)) throw new ArgumentException("a pet id is empty");
            if (level < 1) throw new ArgumentException("pet " + petId + ": level must be 1 or more");
            if (evolution < 0 || evolution > PetDef.MaxEvolution) throw new ArgumentException("pet " + petId + ": evolution must be between 0 and " + PetDef.MaxEvolution);
            PetId = petId;
            Level = level;
            Evolution = evolution;
        }

        public string PetId { get; }
        public int Level { get; }
        public int Evolution { get; }
    }

    /// <summary>가진 펫과 장착 칸(09 PetInstance, PetLoadout).</summary>
    public sealed class PetCollection
    {
        public PetCollection(IEnumerable<OwnedPet> owned, IEnumerable<string> slots)
        {
            var pets = (owned ?? throw new ArgumentException("owned is null")).ToArray();
            if (pets.Contains(null)) throw new ArgumentException("owned has a null value");
            var twice = pets.GroupBy(pet => pet.PetId).FirstOrDefault(group => group.Count() > 1);
            if (twice != null) throw new ArgumentException("pet " + twice.Key + " is owned twice");

            var equipped = (slots ?? throw new ArgumentException("slots is null")).ToArray();
            // 장착 칸 수는 전투의 펫 자리 수와 같다(09 규칙 1-1).
            if (equipped.Length != BattleSetup.MaxCompanions) throw new ArgumentException("slots must have " + BattleSetup.MaxCompanions + " entries");
            var missing = equipped.FirstOrDefault(id => id != null && pets.All(pet => pet.PetId != id));
            if (missing != null) throw new ArgumentException("slot pet " + missing + " is not owned");
            var inTwo = equipped.Where(id => id != null).GroupBy(id => id).FirstOrDefault(group => group.Count() > 1);
            if (inTwo != null) throw new ArgumentException("pet " + inTwo.Key + " is in two slots");

            Owned = Array.AsReadOnly(pets);
            Slots = Array.AsReadOnly(equipped);
        }

        public static PetCollection Empty { get; } = new PetCollection(Enumerable.Empty<OwnedPet>(), new string[BattleSetup.MaxCompanions]);

        /// <summary>얻은 순서.</summary>
        public IReadOnlyList<OwnedPet> Owned { get; }
        /// <summary>칸 0 ~ 2 의 펫 키. 빈칸은 null 이다.</summary>
        public IReadOnlyList<string> Slots { get; }
    }

    /// <summary>
    /// 진행 중인 런 하나. 시험 런(<see cref="State"/>)이나 모험(<see cref="Adventure"/>) 가운데 하나를 그대로 든다. 전투 중에는 저장하지 않으므로,
    /// 전투 중에 꺼진 런은 "전투 전" 상태로 남아 같은 판을 같은 시드로 처음부터 다시 한다(11 규칙 7-4).
    /// </summary>
    public sealed class SavedRun
    {
        public SavedRun(string runId, RunState state)
        {
            if (string.IsNullOrEmpty(runId)) throw new ArgumentException("runId is empty");
            RunId = runId;
            State = state ?? throw new ArgumentException("state is null");
        }

        /// <summary>모험. runId 는 챕터 키다.</summary>
        /// <param name="raisedRecord">이 모험의 승리가 그 챕터의 깬 단계를 올렸다. 이긴 모험만 true 일 수 있다.</param>
        public SavedRun(string runId, AdventureState adventure, bool raisedRecord = false)
        {
            if (string.IsNullOrEmpty(runId)) throw new ArgumentException("runId is empty");
            Adventure = adventure ?? throw new ArgumentException("adventure is null");
            if (adventure.ChapterId != runId) throw new ArgumentException("an adventure's runId is its chapter " + adventure.ChapterId);
            if (raisedRecord && adventure.Phase != AdventurePhase.Won) throw new ArgumentException("only a won adventure raises the record");
            RunId = runId;
            RaisedRecord = raisedRecord;
        }

        /// <summary>지금 런의 상태를 담는다.</summary>
        public static SavedRun Of(RunSession run)
        {
            if (run == null) throw new ArgumentException("run is null");
            return new SavedRun(run.Data.Plan.RunId, run.State);
        }

        /// <summary>지금 모험의 상태를 담는다.</summary>
        public static SavedRun Of(AdventureSession adventure)
        {
            if (adventure == null) throw new ArgumentException("adventure is null");
            return new SavedRun(adventure.Chapter.Id, adventure.State);
        }

        /// <summary>시험 런은 런 순서 파일의 runId, 모험은 챕터 키.</summary>
        public string RunId { get; }
        /// <summary>시험 런의 상태. 모험이면 null 이다.</summary>
        public RunState State { get; }
        /// <summary>모험의 상태. 시험 런이면 null 이다.</summary>
        public AdventureState Adventure { get; }
        public bool IsAdventure => Adventure != null;
        /// <summary>
        /// 이긴 이 모험이 그 챕터의 깬 도전 단계를 올렸다(처음 깼거나 전보다 높은 단계로 깼다). 결과 화면이 새로 열린 단계를 알리는 데 쓴다. 시험 런과 끝나지 않은 모험은 false 다.
        /// </summary>
        public bool RaisedRecord { get; }
        public int RunSeed => IsAdventure ? Adventure.RunSeed : State.RunSeed;

        /// <summary>같은 런인가: 같은 종류, 같은 runId, 같은 런 시드. 저장소가 옛 칸에서 같은 런을 찾을 때 쓴다.</summary>
        public bool SameRunAs(SavedRun other) => other != null && IsAdventure == other.IsAdventure && RunId == other.RunId && RunSeed == other.RunSeed;

        /// <summary>
        /// 지금 데이터로 잇는다. 런의 종류에 맞는 데이터가 없거나, 런 순서(챕터)가 다르거나, 저장한 상태를 지금 데이터로 만들 수 없으면 잇지 못한다.
        /// 맞으면 바뀐 수치로 잇고, 떠 있던 3택·문·유물은 다시 뽑지 않는다(10 규칙 4-9).
        /// </summary>
        public RunResume Resume(RunData data, AdventureData adventure = null)
        {
            if (data == null && adventure == null) throw new ArgumentException("data is null");
            try
            {
                if (IsAdventure)
                {
                    if (adventure == null) return RunResume.Failed("the adventure " + RunId + " has no adventure data to resume with");
                    if (adventure.Chapter.Id != RunId) return RunResume.Failed("the adventure " + RunId + " is not the current chapter " + adventure.Chapter.Id);
                    return RunResume.Resumed(AdventureSession.Restore(adventure, Adventure));
                }

                if (data == null) return RunResume.Failed("the run " + RunId + " has no run data to resume with");
                if (data.Plan.RunId != RunId) return RunResume.Failed("the run " + RunId + " is not the current run " + data.Plan.RunId);
                return RunResume.Resumed(RunSession.Restore(data, State));
            }
            catch (ArgumentException e)
            {
                return RunResume.Failed(e.Message);
            }
        }
    }

    /// <summary>런을 이은 결과. 시험 런이면 Session, 모험이면 Adventure 에 있다. 잇지 못했으면 둘 다 null 이고 Problem 에 이유가 있다.</summary>
    public sealed class RunResume
    {
        private RunResume(RunSession session, AdventureSession adventure, string problem)
        {
            Session = session;
            Adventure = adventure;
            Problem = problem;
        }

        public RunSession Session { get; }
        public AdventureSession Adventure { get; }
        public string Problem { get; }
        public bool Succeeded => Session != null || Adventure != null;

        internal static RunResume Resumed(RunSession session) => new RunResume(session, null, null);
        internal static RunResume Resumed(AdventureSession adventure) => new RunResume(null, adventure, null);
        internal static RunResume Failed(string problem) => new RunResume(null, null, problem);
    }
}
