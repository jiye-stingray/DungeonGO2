using System;
using System.Collections.Generic;
using System.Linq;
using DungeonGO2.Adventure;
using DungeonGO2.Battle;
using DungeonGO2.Battle.View;
using DungeonGO2.Battle.View.Screen;
using DungeonGO2.CardScreen;
using DungeonGO2.Hero;
using DungeonGO2.Run;
using DungeonGO2.Save;
using UnityEngine;
using UnityEngine.InputSystem;
using ScreenNotice = DungeonGO2.AdventureScreen.SaveNotice;

namespace DungeonGO2.AdventureScreen
{
    /// <summary>
    /// 게임 한 판: 시작 화면 → 갈림길과 방들 → 결과 → 시작 화면. 모험 규칙은 <see cref="AdventureSession"/> 의 창구로만 부르고,
    /// 전투는 <see cref="RunBattleHost"/>, 카드 3택과 칸 교체는 카드 화면(<see cref="CardFlow"/>), 나머지 방은 <see cref="AdventureScreen"/> 이 보인다.
    /// 차례가 바뀔 때마다(판은 승패가 난 때, 카드 화면은 3택·교체·고른 뒤마다) 저장하고, 저장이 실패하면 막지 않고 띠로 알린다. 같은 런 시드와 같은 선택이면 화면 없이 돌린 모험과 결과가 같다.
    /// </summary>
    public sealed class AdventureGame : MonoBehaviour
    {
        public AdventureScreen screen;
        public CardScreenSettings settings;
        public RunBattleHost battleHost;
        [Tooltip("그림 렌더러의 재질. 전투 화면과 같은 것")]
        public Material spriteMaterial;

        [Header("데이터")]
        public TextAsset skills;
        public TextAsset statuses;
        public TextAsset battleConfig;
        public TextAsset characters;
        public TextAsset pets;
        public TextAsset augments;
        public TextAsset augmentTexts;
        [Tooltip("시작 구성(trial-run.json). 저장이 처음이면 이 구성을 가진 것으로 만들고, 무기도 여기서 정한다")]
        public TextAsset runPlan;
        public TextAsset monsters;
        public TextAsset patterns;
        public TextAsset encounters;
        public TextAsset traits;
        public TextAsset relics;
        public TextAsset chapter;
        public TextAsset events;
        [Tooltip("모험 전투의 틀(adventure-battle.json)")]
        public TextAsset adventureBattle;
        [Tooltip("도전 단계(challenges.json)")]
        public TextAsset challenges;

        /// <summary>저장 실패 띠를 보이는 시간(초).</summary>
        public float warningSeconds = 4f;

        /// <summary>저장 실패 띠의 글.</summary>
        public const string SaveFailedText = "저장하지 못했습니다. 게임은 이어지고 다음 차례에 다시 저장합니다.";

        private AdventureData _data;
        private RunStart _planStart;
        private AugmentTexts _texts;
        private AdventureViewBuilder _views;
        private SaveStore _store;
        private SaveLoad _load;
        private ScreenNotice _notice;
        private CardScreenPainter _cards;
        private CardTarget? _down;
        private bool _started;

        /// <summary>연출 시간(초). 모험 화면의 시계를 따른다.</summary>
        public Func<float> Clock => screen.Clock;

        /// <summary>저장소. 시작하기 전에 바꾸면 기기 폴더 대신 그것을 쓴다(시험).</summary>
        public ISaveStorage Storage { get; set; }

        /// <summary>새 모험의 런 시드. 시작하기 전에 바꾸면 그것을 쓴다(시험).</summary>
        public Func<int> NewSeed { get; set; } = () => Environment.TickCount & int.MaxValue;

        /// <summary>데이터를 읽은 뒤 손볼 곳(시험용 데이터). 시작하기 전에 정한다.</summary>
        public Func<AdventureFiles, AdventureFiles> EditFiles { get; set; }

        public AdventureData Data => _data;
        public AugmentTexts Texts => _texts;
        public AdventureViewBuilder Views => _views;
        /// <summary>진행 중인 모험. 시작 화면에서 이어할 것이 없으면 null.</summary>
        public AdventureSession Adventure { get; private set; }
        /// <summary>지금의 저장 내용(런 밖 상태와 모험). 저장이 실패해도 지금 상태를 들고 있어 다음 저장에 그대로 쓴다.</summary>
        public SaveData Saved { get; private set; }
        /// <summary>마지막 저장 결과. 저장하지 않았으면 null.</summary>
        public SaveResult LastSave { get; private set; }
        /// <summary>저장한 횟수(성공과 실패 모두).</summary>
        public int SaveCount { get; private set; }
        /// <summary>떠 있는 카드 화면. 없으면 null.</summary>
        public CardFlow Flow { get; private set; }
        public CardScreenPainter CardPainter => _cards;
        /// <summary>판이 떠 있다. 승패가 나 결과 창이 떠 있는 동안도 포함한다.</summary>
        public bool InBattle => Adventure != null && Flow == null && !ShowingStart && (_battleDecided || Adventure.Phase == AdventurePhase.Battle);
        /// <summary>시작 화면이 떠 있다.</summary>
        public bool ShowingStart { get; private set; }
        /// <summary>저장 실패 띠의 글. 보이지 않으면 null.</summary>
        public string Warning => _warningUntil > Clock() ? SaveFailedText : null;

        private float _warningUntil = float.NegativeInfinity;
        /// <summary>카드 화면에서 마지막으로 저장한 단계.</summary>
        private CardStage _savedStage;
        /// <summary>판의 승패를 모험에 넣었고 전투 결과 창이 떠 있다.</summary>
        private bool _battleDecided;

        /// <summary>판이 시작될 때.</summary>
        public event Action BattleStarted;
        /// <summary>모험 화면이든 카드 화면이든 새 차례가 뜰 때.</summary>
        public event Action TurnShown;

        private void Start()
        {
            if (_started) return;
            _started = true;
            var files = new AdventureFiles
            {
                Config = battleConfig.bytes,
                Statuses = statuses.bytes,
                Characters = characters.bytes,
                Pets = pets.bytes,
                Skills = new[] { skills.bytes },
                Augments = augments.bytes,
                Monsters = monsters.bytes,
                Patterns = patterns.bytes,
                Encounters = encounters.bytes,
                Traits = traits.bytes,
                Relics = relics.bytes,
                Chapter = chapter.bytes,
                Events = events.bytes,
                Battle = adventureBattle.bytes,
                Challenges = challenges.bytes
            };
            if (EditFiles != null) files = EditFiles(files);
            _data = AdventureData.Read(files);
            _planStart = RunPlan.Read(runPlan.bytes).Start;
            _texts = AugmentTexts.Read(augmentTexts.bytes, _data.Catalog);
            _views = new AdventureViewBuilder(screen.art, _texts);
            var root = new GameObject("Card Canvas");
            root.transform.SetParent(transform, false);
            root.transform.localPosition = PixelSnap.ToWorld(new Vector2Int(-ScreenLayout.Width / 2, ScreenLayout.Height / 2));
            _cards = new CardScreenPainter(root.transform, screen.art.card, spriteMaterial);
            screen.Picked += OnPicked;
            battleHost.Decided += OnBattleDecided;
            battleHost.Finished += OnBattleFinished;
            battleHost.SettingsChanged += OnSettingsChanged;
            _store = Storage == null ? DeviceSave.Open() : new SaveStore(Storage);
            Load();
        }

        private void OnDestroy()
        {
            if (!_started) return;
            if (screen != null) screen.Picked -= OnPicked;
            if (battleHost != null)
            {
                battleHost.Decided -= OnBattleDecided;
                battleHost.Finished -= OnBattleFinished;
                battleHost.SettingsChanged -= OnSettingsChanged;
            }

            _cards?.Dispose();
        }

        // ---------------------------------------------------------------- 저장

        private void Load()
        {
            _load = _store.Load(null, _data);
            _notice = NoticeOf(_load.Notices);
            var saved = _load.Data ?? SaveData.Empty;
            var fresh = saved.Characters.SelectedId == null;
            if (fresh) saved = WithStartCollections(saved);
            Saved = saved;
            Adventure = _load.Adventure;
            battleHost.UseSettings(Saved.Settings.Speed, Saved.Settings.AutoBattle);
            if (fresh) Save();
            ShowStart();
        }

        /// <summary>
        /// 고른 캐릭터가 없는 저장을 채운다. 가진 캐릭터가 없으면 시작 구성(지금은 기사)을 주고, 가진 것 가운데 시작 캐릭터(없으면 첫째)를 고른다.
        /// 가진 펫이 없으면 시작 구성의 펫 셋을 주고 장착한다. 이미 가진 캐릭터와 펫은 그대로 둔다.
        /// </summary>
        private SaveData WithStartCollections(SaveData saved)
        {
            var owned = saved.Characters.Owned.Count > 0
                ? saved.Characters.Owned.ToList()
                : new List<KeyValuePair<string, int>> { new KeyValuePair<string, int>(_planStart.CharacterId, _planStart.Level) };
            var selected = owned.Any(pair => pair.Key == _planStart.CharacterId) ? _planStart.CharacterId : owned[0].Key;
            saved = saved.WithCharacters(new CharacterCollection(owned, selected));
            if (saved.Pets.Owned.Count > 0) return saved;
            var slots = _planStart.PetIds.Concat(Enumerable.Repeat<string>(null, BattleSetup.MaxCompanions)).Take(BattleSetup.MaxCompanions).ToArray();
            return saved.WithPets(new PetCollection(_planStart.PetIds.Select(id => new OwnedPet(id, 1, 0)), slots));
        }

        /// <summary>
        /// 런 밖 상태의 고른 캐릭터와 장착한 펫으로 새 모험의 시작 구성. 무기는 시작 구성 파일의 것이다.
        /// 게임 데이터에 없는 캐릭터나 펫이 들어 있어 조립되지 않으면 시작 구성 파일의 구성으로 시작한다.
        /// </summary>
        public AdventureStart StartOf(SaveData saved)
        {
            var id = saved.Characters.SelectedId;
            var weapon = id == _planStart.CharacterId ? _planStart.WeaponSkillId : null;
            var pets = saved.Pets.Slots.Select(petId => petId == null ? null : new StartPet(petId, saved.Pets.Owned.First(pet => pet.PetId == petId).Level));
            var start = new AdventureStart(id, saved.Characters.Owned[id], weapon, pets);
            try
            {
                _data.CheckStart(start);
                return start;
            }
            catch (ArgumentException problem)
            {
                Debug.LogWarning("the saved party does not fit the game data, starting with the trial party: " + problem.Message);
                return AdventureStart.Of(_planStart);
            }
        }

        /// <summary>
        /// 지금 상태를 저장한다. 실패하면 띠를 띄우고 게임은 이어 간다.
        /// 이긴 모험은 처음 담길 때 한 번만 런 밖 기록(깬 도전 단계)에 들어간다. 저장이 실패해도 지금 상태(기록 포함)를 들고 있다가 다음 저장에 쓴다.
        /// </summary>
        private void Save()
        {
            var data = Saved.WithAdventure(Adventure?.State);
            SaveCount++;
            try
            {
                LastSave = _load.Save(data);
            }
            catch (Exception error)
            {
                Debug.LogException(error);
                LastSave = null;
            }

            if (LastSave != null && LastSave.Succeeded)
            {
                Saved = data;
                return;
            }

            if (LastSave != null) Debug.LogWarning("save failed: " + LastSave.Problem);
            Saved = data;
            _warningUntil = Clock() + warningSeconds;
        }

        private void OnSettingsChanged(int speed, bool autoBattle)
        {
            Saved = Saved.WithSettings(new GameSettings(speed, autoBattle));
            Save();
        }

        private static ScreenNotice NoticeOf(IReadOnlyList<DungeonGO2.Save.SaveNotice> notices)
        {
            if (notices.Any(n => n.Kind == SaveNoticeKind.StartedOver)) return ScreenNotice.StartedOver;
            if (notices.Any(n => n.Kind == SaveNoticeKind.RunDiscarded)) return ScreenNotice.RunDiscarded;
            if (notices.Any(n => n.Kind == SaveNoticeKind.RestoredPrevious)) return ScreenNotice.RestoredPrevious;
            return ScreenNotice.None;
        }

        // ---------------------------------------------------------------- 차례

        private void ShowStart()
        {
            Flow = null;
            _cards.Clear();
            battleHost.Hide();
            ShowingStart = true;
            var start = StartOf(Saved);
            var petDefs = _data.Loadout(start).Pets.Where(pet => pet != null).Select(pet => pet.Def);
            screen.Show(_views.Start(Adventure, _notice, start.CharacterId, petDefs, _data.Challenges, Saved.Progress.ClearedOf(_data.Chapter.Id)));
            TurnShown?.Invoke();
        }

        /// <summary>모험의 지금 차례를 띄운다.</summary>
        private void Enter()
        {
            Flow = null;
            _down = null;
            _cards.Clear();
            ShowingStart = false;
            _battleDecided = false;
            var a = Adventure;
            switch (a.Phase)
            {
                case AdventurePhase.Battle:
                    screen.Hide();
                    battleHost.SetRelics(_views.Relics(a));
                    battleHost.SetReward(WinCoins(a));
                    battleHost.UseSettings(Saved.Settings.Speed, Saved.Settings.AutoBattle);
                    battleHost.Play(a.PrepareBattle);
                    BattleStarted?.Invoke();
                    return;
                case AdventurePhase.Offer:
                case AdventurePhase.Replace:
                    screen.Hide();
                    Flow = new CardFlow(new AdventureCardRun(a, PetsOf(a)), _texts, settings.ToTimings(), Clock());
                    _savedStage = Flow.Stage;
                    break;
                case AdventurePhase.Crossroad: screen.Show(_views.Crossroad(a)); break;
                case AdventurePhase.Relic: screen.Show(_views.RelicPick(a)); break;
                case AdventurePhase.Event:
                case AdventurePhase.EventResult: screen.Show(_views.Event(a)); break;
                case AdventurePhase.Treasure:
                case AdventurePhase.Rest: screen.Show(_views.Camp(a)); break;
                case AdventurePhase.Won:
                case AdventurePhase.Lost: screen.Show(_views.Result(a, Saved.Run != null && Saved.Run.RaisedRecord)); break;
                default: throw new InvalidOperationException("no screen for " + a.Phase);
            }

            TurnShown?.Invoke();
        }

        /// <summary>이 판을 이기면 모험이 주는 코인. 같은 상태의 모험 사본에 승리를 넣어 본 차이다(유물이 남지 않은 엘리트의 코인 포함).</summary>
        private int WinCoins(AdventureSession a)
        {
            var copy = AdventureSession.Restore(_data, a.State);
            copy.FinishBattle(Result.Win, Math.Max(1, a.Hp));
            return copy.Coins - a.Coins;
        }

        private IReadOnlyDictionary<string, PetDef> PetsOf(AdventureSession a) =>
            _data.Loadout(a.State.Start).Pets.Where(pet => pet != null).ToDictionary(pet => pet.Def.Id, pet => pet.Def);

        /// <summary>
        /// 새 모험을 그 도전 단계로 시작한다. 진행 중인 모험은 포기(패배)로 끝낸다. 열리지 않은 단계는 고를 수 없으므로, 열린 가장 높은 단계로 낮춘다.
        /// </summary>
        private void NewRun(int challenge)
        {
            var open = _data.Challenges.OpenUpTo(Saved.Progress.ClearedOf(_data.Chapter.Id));
            Adventure?.Abandon();
            Adventure = new AdventureSession(_data, StartOf(Saved), NewSeed(), Math.Max(0, Math.Min(open, challenge)));
            _notice = ScreenNotice.None;
            Save();
            Enter();
        }

        private void OnPicked(AdventurePick pick)
        {
            switch (pick.Kind)
            {
                case PickKind.NewRun:
                    NewRun(pick.Index);
                    return;
                case PickKind.ContinueRun:
                    if (Adventure == null) return;
                    _notice = ScreenNotice.None;
                    Enter();
                    return;
                case PickKind.Home:
                    Adventure = null;
                    _notice = ScreenNotice.None;
                    Save();
                    ShowStart();
                    return;
            }

            if (Adventure == null) return;
            var choice = ChoiceOf(pick);
            if (!Adventure.Submit(choice))
            {
                Debug.LogWarning("the adventure refused " + choice + " in " + Adventure.Phase);
                Enter();
                return;
            }

            Save();
            Enter();
        }

        /// <summary>화면의 고르기를 모험의 선택으로. 단련 줄은 그 줄 카드의 얻은 순서로 바꾼다.</summary>
        public AdventureChoice ChoiceOf(AdventurePick pick)
        {
            switch (pick.Kind)
            {
                case PickKind.Door: return AdventureChoice.Door(pick.Index);
                case PickKind.Option: return AdventureChoice.EventOption(pick.Index);
                case PickKind.Continue: return AdventureChoice.Continue;
                case PickKind.RestHeal: return AdventureChoice.RestHeal;
                case PickKind.TakeCoins: return AdventureChoice.TakeCoins;
                case PickKind.TakeHeal: return AdventureChoice.TakeHeal;
                case PickKind.Train: return AdventureChoice.Train(AdventureViewBuilder.TrainOrder(Adventure)[pick.Index].Order);
                case PickKind.Relic: return AdventureChoice.Relic(pick.Index);
                case PickKind.SkipRelic: return AdventureChoice.SkipRelic;
                default: throw new ArgumentException("not an adventure choice: " + pick);
            }
        }

        /// <summary>승패가 나 결과 창이 뜬 때. 결과 창을 닫기 전에 꺼도 이 판을 다시 하지 않게 바로 모험에 넣고 저장한다(기획서 11 규칙 7-3).</summary>
        private void OnBattleDecided(Result result, int hpLeft)
        {
            if (_battleDecided || !InBattle) return;
            Adventure.FinishBattle(result, hpLeft);
            _battleDecided = true;
            Save();
        }

        /// <summary>결과 창을 닫았다. 승패를 알리지 않는 곳이면 여기서 넣는다.</summary>
        private void OnBattleFinished(Result result, int hpLeft)
        {
            if (!_battleDecided) OnBattleDecided(result, hpLeft);
            if (!_battleDecided) return;
            _battleDecided = false;
            battleHost.Hide();
            Enter();
        }

        // ---------------------------------------------------------------- 카드 화면

        private void Update()
        {
            if (!_started) return;
            if (Flow != null)
            {
                screen.KeepFit();
                Flow.Update(Clock());
                HandleInput();
                // 단계(3택, 교체, 고른 뒤)가 바뀌면 연출을 기다리지 않고 바로 저장한다.
                if (Flow.Stage != _savedStage)
                {
                    _savedStage = Flow.Stage;
                    Save();
                }

                if (Flow.Done)
                {
                    Flow = null;
                    _cards.Clear();
                    Enter();
                    return;
                }
            }

            DrawCards();
        }

        private void DrawCards()
        {
            var fit = screen.Fit.Zoom > 0 ? screen.Fit : ScreenFit.For(ScreenLayout.Width, ScreenLayout.Height, new Rect(0, 0, ScreenLayout.Width, ScreenLayout.Height));
            if (Flow != null) _cards.Draw(Flow, fit, _down?.Button ?? CardButton.None);
            else _cards.Clear();
            screen.Warning = Warning;
        }

        private void HandleInput()
        {
            var pointer = Pointer.current;
            if (pointer == null) return;
            if (pointer.press.wasPressedThisFrame) CardDown(screen.ToCanvas(pointer.position.ReadValue()));
            if (pointer.press.wasReleasedThisFrame) CardUp(screen.ToCanvas(pointer.position.ReadValue()));
        }

        /// <summary>카드 화면의 누름. 입력 막기 동안 누른 것은 기억하지 않아, 막기가 끝난 뒤 떼어도 눌리지 않는다.</summary>
        public void CardDown(Vector2Int canvas) => _down = Flow != null && Flow.AcceptsInput ? _cards.HitTest(canvas) : null;

        public void CardUp(Vector2Int canvas)
        {
            var down = _down;
            _down = null;
            var up = _cards.HitTest(canvas);
            if (Flow == null || !down.HasValue || !up.HasValue || down.Value.Button != up.Value.Button || down.Value.Index != up.Value.Index) return;
            switch (up.Value.Button)
            {
                case CardButton.Card: Flow.TapCard(up.Value.Index); break;
                case CardButton.Skip: Flow.TapSkip(); break;
                case CardButton.Slot: Flow.TapSlot(up.Value.Index); break;
                case CardButton.Cancel: Flow.TapCancel(); break;
                case CardButton.Replace: Flow.TapReplace(); break;
            }
        }

        /// <summary>카드 화면의 한 점을 눌렀다 뗀다.</summary>
        public void CardTap(Vector2Int canvas)
        {
            CardDown(canvas);
            CardUp(canvas);
        }
    }
}
