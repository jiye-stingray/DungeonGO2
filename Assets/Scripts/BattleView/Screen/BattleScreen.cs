using System;
using System.Collections.Generic;
using System.Linq;
using DungeonGO2.Battle.Data;
using DungeonGO2.Battle.Playback;
using DungeonGO2.Hero;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering.Universal;

namespace DungeonGO2.Battle.View.Screen
{
    /// <summary>
    /// 사람이 버튼으로 하는 전투 화면(시안 A). 규칙은 LiveBattle 로만 부르고, 한 번 나아갈 때마다 나온 토막을 재생한 뒤 다음 입력을 받는다.
    /// HUD 는 재생이 보여 준 이벤트까지만 바뀐다. 자동전투는 규칙의 자동전투를 그대로 켠다(화면에서 다시 고르지 않는다).
    /// 건너뛰기는 재생 중 전장을 누르거나 S 키다. 지금 토막을 끝 값으로 맞추고, 자동전투 중이면 입력이 필요하거나 전투가 끝날 때까지 건너뛴다.
    /// </summary>
    public sealed class BattleScreen : MonoBehaviour
    {
        public BattlePlaybackDirector director;
        public BattleScreenArt screenArt;
        public Camera screenCamera;
        public PixelPerfectCamera pixelPerfect;

        [Header("데이터")]
        public TextAsset skills;
        public TextAsset statuses;
        public TextAsset battleConfig;
        [Tooltip("pets.json. 판의 펫(petId)이 어느 그림으로 서는지 읽는다")]
        public TextAsset pets;
        [Tooltip("판 고르기에 보일 판. Assets/Data/Battle 의 판 JSON")]
        public TextAsset[] battles = new TextAsset[0];
        public int seed = 918273;
        [Tooltip("켜면 처음에 판 고르기를 보인다. 끄면 첫 판을 바로 시작한다")]
        public bool showPicker = true;

        [Header("화면")]
        [Tooltip("에너지 부족 알림이 떠 있는 시간(초)")]
        public float toastSeconds = 1.4f;
        [Tooltip("패시브 칸이 밝게 빛나는 시간(초)")]
        public float passiveFlashSeconds = 0.4f;
        [Tooltip("유물의 패시브가 발동할 때 그 유물 칸이 반짝이는 시간(초, 1배속 기준)")]
        public float relicFlashSeconds = 0.3f;
        [Tooltip("유닛 위 '행동 불가' 글자가 떠 있는 시간(초)")]
        public float noticeSeconds = 0.8f;
        [Tooltip("승리 보상. 보상 시스템이 생기기 전의 임시 값이다")]
        public int temporaryReward = 120;

        private BattleDataReader _reader;
        /// <summary>petId → 펫 정의. pets 가 없으면 비어 있고 펫은 petId 의 그림을 찾는다.</summary>
        private Dictionary<string, PetDef> _pets = new Dictionary<string, PetDef>();
        private readonly List<CompanionView> _companions = new List<CompanionView>();
        /// <summary>companionId → 패시브 칸에 그릴 펫 그림.</summary>
        private readonly Dictionary<int, Sprite> _companionSprites = new Dictionary<int, Sprite>();
        private BattleHudPainter _hud;
        private Transform _canvasRoot;
        private LiveBattle _live;
        private HudTracker _tracker;
        private BattlePart _part;
        private int _battleIndex = -1;
        /// <summary>StartBattle(Func) 로 받은 판 만들기. 다시 하기에 쓴다.</summary>
        private Func<BattleSetup> _external;
        /// <summary>이 판의 Closed 를 이미 알렸다.</summary>
        private bool _closedSent;
        private int _speed;
        private bool _autoBattle;
        private bool _skipAll;
        private bool _picking;
        private ResultView _result;
        private ScreenFit _fit;
        private bool _fitPinned;
        private Vector2Int _lastScreen;
        private Rect _lastSafe;

        private readonly Dictionary<int, Vector2Int> _feet = new Dictionary<int, Vector2Int>();
        private readonly Dictionary<int, Sprite> _sprites = new Dictionary<int, Sprite>();
        private readonly Dictionary<int, SpriteBox> _boxes = new Dictionary<int, SpriteBox>();
        private PickView[] _picks;
        private int _speedAt;
        private readonly Dictionary<int, string> _statusOfInstance = new Dictionary<int, string>();
        private readonly Dictionary<int, float> _passiveLitUntil = new Dictionary<int, float>();
        private IReadOnlyList<RelicBadge> _relics = new RelicBadge[0];
        private readonly Dictionary<int, float> _relicLitUntil = new Dictionary<int, float>();
        private int _openRelic = -1;
        private readonly Dictionary<int, (string Text, float Until)> _notices = new Dictionary<int, (string, float)>();
        private string[] _toast;
        private float _toastUntil;

        private HudTarget? _down;
        private bool _downOnField;
        /// <summary>누른 때 유물 설명 창이 열려 있었다. 그 누름은 떼어도 창을 닫는 일만 한다.</summary>
        private bool _downWhileOpen;

        /// <summary>지금 판. 판 고르기 중이면 null 이다.</summary>
        public LiveBattle Battle => _live;
        public HudTracker Tracker => _tracker;
        public BattleHudPainter Hud => _hud;
        public ScreenFit Fit => _fit;
        public bool Picking => _picking;
        public ResultView Result => _result;
        /// <summary>내 입력을 기다리고, 재생할 것도 남지 않았다.</summary>
        public bool AwaitingInput => _live != null && _part == null && _result == null && _live.WaitingForInput && !_live.HasSubmitted && !_live.State.AutoBattle;
        /// <summary>재생 중인 토막이 있다.</summary>
        public bool Playing => _part != null;
        public string[] Toast => _toast;
        public int Speed => _speed;
        public bool AutoBattle => _live != null && _live.State.AutoBattle;
        /// <summary>다음 판이 이어받을 자동전투. 판 안에서 켜고 끈 것이 남는다.</summary>
        public bool AutoBattleSetting => _autoBattle;
        /// <summary>플레이어가 배속이나 자동전투를 바꿨다. 저장하는 쪽이 듣는다.</summary>
        public event Action SettingsChanged;
        /// <summary>마지막으로 그린 장면. 테스트와 캡처가 읽는다.</summary>
        public HudScene LastScene { get; private set; }
        /// <summary>위 막대 아래 벽 위에 보이는 유물(얻은 순서).</summary>
        public IReadOnlyList<RelicBadge> Relics => _relics;
        /// <summary>설명 창을 연 유물 칸. 없으면 -1.</summary>
        public int OpenRelic => _openRelic;

        /// <summary>결과 창이 떴다.</summary>
        public event Action<ResultView> Ended;
        /// <summary>밖에서 시작한 판(StartBattle(Func))의 결과 창에서 계속이나 나가기를 눌렀다. 판마다 한 번만 알리고, 판 고르기를 열지 않는다.</summary>
        public event Action<ResultView> Closed;
        /// <summary>진 판을 결과 창의 "다시"로 되돌릴 수 있다. 런 도중에는 끈다(지면 런이 끝난다).</summary>
        public bool AllowRetry { get; set; } = true;

        private void Start()
        {
            Prepare();
            // 다른 컴포넌트가 먼저 판을 시작했으면 그 판을 둔다.
            if (_live != null || _picking) return;
            if (showPicker && battles.Length > 1) ShowPicker();
            else if (battles.Length > 0) StartBattle(0);
        }

        /// <summary>읽기와 HUD 를 한 번 준비한다. Start 보다 먼저 판을 시작해도 된다.</summary>
        private void Prepare()
        {
            if (_hud != null) return;
            _reader = new BattleDataReader(skills.bytes, statuses.bytes, battleConfig.bytes);
            if (pets != null) _pets = _reader.Pets(pets.bytes).ToDictionary(pet => pet.Id);
            var root = new GameObject("HUD Canvas");
            root.transform.SetParent(transform, false);
            root.transform.localPosition = PixelSnap.ToWorld(new Vector2Int(-ScreenLayout.Width / 2, ScreenLayout.Height / 2));
            _canvasRoot = root.transform;
            _hud = new BattleHudPainter(_canvasRoot, screenArt, director.art.spriteMaterial);
            director.buildFloor = false;
            director.Placement = (unit, all) => ScreenLayout.ToWorldPx(FeetOf(unit, all));
            director.Numbers = new ScreenNumbers(_hud, screenArt, HeadTop, TickStatus);
            director.GroupStarted += OnGroupStarted;
            _autoBattle = false;
        }

        private void OnDestroy()
        {
            if (director != null) director.GroupStarted -= OnGroupStarted;
            _hud?.Dispose();
        }

        // ---------------------------------------------------------------- 흐름

        /// <summary>battles 의 index 번째 판을 처음부터 시작한다. 자동전투와 배속은 앞 판의 것을 잇는다(01 규칙 7-4).</summary>
        public void StartBattle(int index)
        {
            if (index < 0 || index >= battles.Length) throw new ArgumentOutOfRangeException(nameof(index));
            Prepare();
            Begin(_reader.Battle(battles[index].bytes, seed));
            _battleIndex = index;
            _external = null;
        }

        /// <summary>
        /// 밖에서 만드는 판(런의 PrepareBattle 등)을 처음부터 시작한다. 판 고르기를 거치지 않는다.
        /// makeSetup 은 부를 때마다 같은 판을 새로 만들어야 한다. 시작할 때와 다시 하기 때 부르고, 받은 판은 화면이 자동전투·배속을 넣어 쓴다.
        /// 끝나면 <see cref="Ended"/> 가 결과를 알리고, 플레이어의 남은 HP 는 <see cref="Battle"/> 의 State 에서 읽는다. 결과 창의 계속·나가기는 <see cref="Closed"/> 가 알린다.
        /// 씬에 판 목록 없이 쓰려면 battles 를 비운다. 그러면 시작할 때 아무 판도 열지 않고 이 호출을 기다린다. Start 보다 먼저 불러도 된다.
        /// </summary>
        public void StartBattle(Func<BattleSetup> makeSetup)
        {
            if (makeSetup == null) throw new ArgumentNullException(nameof(makeSetup));
            Prepare();
            Begin(Made(makeSetup));
            _battleIndex = -1;
            _external = makeSetup;
        }

        private static BattleSetup Made(Func<BattleSetup> makeSetup) => makeSetup() ?? throw new InvalidOperationException("makeSetup returned null");

        /// <summary>새 판을 만든다. 규칙이나 화면 자리가 판을 거절하면(예외) 화면의 상태는 앞 판 그대로다.</summary>
        private void Begin(BattleSetup setup)
        {
            setup.AutoBattle = _autoBattle;
            if (_speed > 0 && setup.Config.SpeedOptions.Contains(_speed)) setup.Speed = _speed;
            var live = new LiveBattle(setup, new TemporaryBattleRules());
            var feetOf = live.Start.ToDictionary(unit => unit.UnitId, unit => FeetOf(unit, live.Start));
            var petFeet = live.State.Companions.ToDictionary(companion => companion.CompanionId, companion => ScreenLayout.PetFeet(companion.Slot));

            _live = live;
            _closedSent = false;
            _down = null;
            _downOnField = false;
            _downWhileOpen = false;
            _speed = _live.State.Speed;
            _speedAt = Math.Max(0, _live.SpeedOptions.ToList().IndexOf(_speed));
            _tracker = new HudTracker(_live.StartHud, _live.StatusDefs);
            _part = null;
            _result = null;
            _picking = false;
            _skipAll = false;
            _toast = null;
            _passiveLitUntil.Clear();
            _relicLitUntil.Clear();
            _openRelic = -1;
            _notices.Clear();
            _statusOfInstance.Clear();
            _feet.Clear();
            _sprites.Clear();
            _boxes.Clear();
            foreach (var unit in _live.Start)
            {
                _feet[unit.UnitId] = feetOf[unit.UnitId];
                var sprites = director.art.For(unit.SourceId, unit.Side);
                _sprites[unit.UnitId] = sprites.idle.Length > 0 ? sprites.idle[0] : null;
                _boxes[unit.UnitId] = _hud.Boxes.Union(sprites.idle.Concat(sprites.run).Append(sprites.hit));
            }

            director.Begin(_live.Start);
            _companions.Clear();
            _companionSprites.Clear();
            foreach (var companion in _live.State.Companions)
            {
                var feet = petFeet[companion.CompanionId];
                var key = companion.PetId != null && _pets.TryGetValue(companion.PetId, out var pet) && pet.SpriteKey != null ? pet.SpriteKey : companion.PetId;
                var sprites = director.art.For(key, Side.Ally);
                director.AddCompanion(companion.CompanionId, sprites, ScreenLayout.ToWorldPx(feet));
                _companions.Add(new CompanionView { CompanionId = companion.CompanionId, Slot = companion.Slot, Feet = feet, Tap = ScreenLayout.PetTapOf(feet, director.settings.lungePx) });
                _companionSprites[companion.CompanionId] = sprites.idle.Length > 0 ? sprites.idle[0] : null;
            }

            Debug.Log($"전투 화면: {setup.BattleId}");
        }

        /// <summary>
        /// 유물 줄을 바꾼다. 판 설정에는 유물이 없어 모험이 가진 유물을 따로 넘긴다. 다음 판에도 그대로 남는다.
        /// 유물이 붙인 패시브는 아래 판의 패시브 줄 대신 이 줄에서 반짝인다.
        /// </summary>
        public void SetRelics(IReadOnlyList<RelicBadge> relics)
        {
            _relics = relics ?? new RelicBadge[0];
            _relicLitUntil.Clear();
            _openRelic = -1;
        }

        /// <summary>유물 칸 하나를 반짝이게 한다(relicFlashSeconds, 배속만큼 짧게).</summary>
        public void FlashRelic(int index)
        {
            if (index < 0 || index >= _relics.Count) return;
            _relicLitUntil[index] = Time.unscaledTime + relicFlashSeconds / Math.Max(1, _speed);
        }

        /// <summary>유물 칸을 누른다. 행동이 아니라 내 턴의 대상과 버튼을 바꾸지 않고, 재생 중에도 연다. 연 칸을 다시 누르면 닫는다.</summary>
        public void TapRelic(int index)
        {
            if (index < 0 || index >= _relics.Count) return;
            _openRelic = _openRelic == index ? -1 : index;
        }

        public void ShowPicker()
        {
            _picking = true;
            _result = null;
            _picks = null;
        }

        /// <summary>내 턴에 일반 공격을 낸다. 입력을 기다리지 않으면 무시한다.</summary>
        public bool PressAttack()
        {
            if (!AwaitingInput || !_live.Submit(ActionType.BasicAttack)) return false;
            _toast = null;
            PlayNext();
            return true;
        }

        /// <summary>내 턴에 slot 칸의 스킬을 낸다. 코스트가 모자라면 알림을 띄우고 계속 기다린다(02 규칙 3-3).</summary>
        public bool PressSkill(int slot)
        {
            if (!AwaitingInput) return false;
            var id = _live.State.Slots.InstanceIds[slot];
            if (!id.HasValue) return false;
            var skill = _live.State.Units[0].Skills.First(owned => owned.InstanceId == id.Value);
            if (!_live.CanUse(id.Value))
            {
                _toast = new[] { "에너지가 모자라요", $"{skill.Def.Name} · 에너지 {skill.Def.Cost} 필요" };
                _toastUntil = Time.unscaledTime + toastSeconds;
                return false;
            }

            if (!_live.Submit(ActionType.Skill, id.Value)) return false;
            _toast = null;
            PlayNext();
            return true;
        }

        /// <summary>적을 탭해 마커를 옮긴다. 내 입력을 기다릴 때만 받는다(03 규칙 2-3).</summary>
        public bool TapEnemy(int unitId)
        {
            if (!AwaitingInput || !_live.SetFocus(unitId)) return false;
            _tracker.ShowFocus(unitId);
            return true;
        }

        /// <summary>자동전투를 켜고 끈다. 기다리던 턴에 켜면 그 턴부터 바로 고른다(01 규칙 7-3).</summary>
        public void ToggleAuto()
        {
            if (_live == null || _live.IsOver) return;
            _autoBattle = !_live.State.AutoBattle;
            _live.SetAutoBattle(_autoBattle);
            SettingsChanged?.Invoke();
        }

        /// <summary>
        /// 저장해 둔 배속과 자동전투를 다음 판부터 쓴다. 배속이 그 판의 배속 목록에 없으면 판의 기본 배속이다.
        /// 지금 떠 있는 판에는 넣지 않는다. 바꿨다고 <see cref="SettingsChanged"/> 를 알리지 않는다.
        /// </summary>
        public void UseSettings(int speed, bool autoBattle)
        {
            Prepare();
            _speed = speed;
            _autoBattle = autoBattle;
        }

        /// <summary>배속 목록의 다음 칸. 재생 시간만 바뀌고 결과는 같다.</summary>
        public int CycleSpeed()
        {
            if (_live == null) return _speed;
            var options = _live.SpeedOptions;
            _speedAt = (_speedAt + 1) % options.Count;
            _speed = options[_speedAt];
            _live.SetSpeed(_speed);
            director.SetSpeed(_speed);
            SettingsChanged?.Invoke();
            return _speed;
        }

        /// <summary>지금 토막의 남은 연출을 건너뛴다. 자동전투 중이면 입력이 필요하거나 전투가 끝날 때까지 건너뛴다.</summary>
        public void Skip()
        {
            if (_live == null || _result != null) return;
            _skipAll = _live.State.AutoBattle;
            if (_part != null) director.Skip();
        }

        /// <summary>결과 창의 "다시": 같은 판을 같은 시드로 처음부터. AllowRetry 가 꺼져 있으면 무시한다.</summary>
        public void Retry()
        {
            if (!AllowRetry) return;
            if (_external != null) Begin(Made(_external));
            else StartBattle(_battleIndex);
        }

        private void Update()
        {
            ApplyFit();
            HandleInput();
            Advance();
            Draw();
        }

        /// <summary>재생이 끝난 토막을 닫고, 다음 토막을 재생하거나 입력을 기다리거나 결과를 띄운다.</summary>
        private void Advance()
        {
            if (_live == null || _picking) return;
            for (var guard = 0; guard < 1000; guard++)
            {
                if (_part != null)
                {
                    if (!director.IsFinished) return;
                    OnShown(_tracker.FinishPart());
                    _part = null;
                }

                if (_result != null) return;
                if (_live.IsOver)
                {
                    ShowResult();
                    return;
                }

                if (!_live.CanAdvance)
                {
                    _skipAll = false;
                    return;
                }

                PlayNext();
                if (!_skipAll || !_live.State.AutoBattle) return;
                director.Skip();
            }
        }

        private void PlayNext()
        {
            _part = _live.Next();
            foreach (var e in _part.Events.Where(e => e.Type == EventType.StatusApplied))
            {
                var applied = (StatusAppliedPayload)e.Payload;
                _statusOfInstance[applied.InstanceId] = applied.DefId;
            }

            _tracker.BeginPart(_part);
            director.PlayPart(_part.Script);
            if (_speed > 0) director.SetSpeed(_speed);
        }

        private void ShowResult()
        {
            var state = _live.State;
            _result = new ResultView
            {
                Result = state.Result,
                Reason = state.EndReason,
                Round = state.Round,
                EnemiesLeft = state.Units.Count(unit => unit.Side == Side.Enemy && unit.IsAlive),
                Reward = temporaryReward,
                CanRetry = AllowRetry
            };
            Ended?.Invoke(_result);
        }

        private void OnGroupStarted(PlaybackGroup group)
        {
            if (_tracker == null || group.Cues.Count == 0) return;
            OnShown(_tracker.ShowUpTo(group.Cues.Max(cue => cue.Seq)));
        }

        /// <summary>새로 보인 이벤트 가운데 HUD 가 따로 보이는 것: 패시브 발동(칸이 빛남), 기절로 거른 턴(행동 불가).</summary>
        private void OnShown(IReadOnlyList<BattleEvent> shown)
        {
            var now = Time.unscaledTime;
            var speed = Math.Max(1, _speed);
            foreach (var e in shown)
            {
                if (e.Type == EventType.PassiveTriggered && e.ActorId == 0)
                {
                    var instanceId = ((PassiveTriggeredPayload)e.Payload).SkillInstanceId;
                    _passiveLitUntil[instanceId] = now + passiveFlashSeconds / speed;
                    var relic = RelicOf(instanceId);
                    if (relic >= 0) _relicLitUntil[relic] = now + relicFlashSeconds / speed;
                }
                else if (e.Type == EventType.ActionSkipped && e.ActorId.HasValue)
                {
                    _notices[e.ActorId.Value] = ("행동 불가", now + noticeSeconds / speed);
                }
            }
        }

        /// <summary>플레이어 스킬 인스턴스가 어느 유물의 패시브인가(유물 줄의 순서). 유물의 것이 아니면 -1.</summary>
        private int RelicOf(int skillInstanceId)
        {
            var skill = _live?.State.Units[0].Skills.FirstOrDefault(owned => owned.InstanceId == skillInstanceId);
            if (skill == null) return -1;
            for (var i = 0; i < _relics.Count; i++)
            {
                if (_relics[i].PassiveSkillIds.Contains(skill.Def.Id)) return i;
            }

            return -1;
        }

        private bool IsRelicPassive(string skillId) => _relics.Any(relic => relic.PassiveSkillIds.Contains(skillId));

        // ---------------------------------------------------------------- 배치

        private Vector2Int FeetOf(UnitSnapshot unit, IReadOnlyList<UnitSnapshot> all)
        {
            if (unit.Side == Side.Ally) return ScreenLayout.PlayerFeet;
            var enemies = all.Where(other => other.Side == Side.Enemy).OrderBy(other => other.SlotIndex).ToList();
            var order = enemies.IndexOf(unit);
            var count = Math.Min(enemies.Count, ScreenLayout.MaxEnemies);
            if (order >= count) throw new ArgumentException($"적은 {ScreenLayout.MaxEnemies}마리까지 자리가 있다");
            if (enemies.Count(other => other.UnitType == UnitType.Boss) > 1) throw new ArgumentException("보스가 둘 이상인 판은 화면에 자리가 없다");
            var boss = enemies.FindIndex(other => other.UnitType == UnitType.Boss);
            return ScreenLayout.EnemyFeet(order, count, boss >= count ? -1 : boss);
        }

        /// <summary>데미지 숫자가 뜨는 곳: 머리 위에 쌓은 줄의 맨 위 가운데(캔버스).</summary>
        private Vector2Int HeadTop(int unitId)
        {
            if (!_feet.TryGetValue(unitId, out var feet) || !_boxes.ContainsKey(unitId)) return new Vector2Int(90, 160);
            var unit = director.Cursor != null ? director.Cursor.Model[unitId] : _live.Start[unitId];
            var hud = _tracker?.Current.Units[unitId];
            var statuses = hud?.Statuses.Count(status => screenArt.StatusIcon(status.IconKey) != null) ?? 0;
            var box = _boxes[unitId];
            if (unit.Side == Side.Ally) return ScreenLayout.PlayerBlockOf(box, hud?.MaxEnergy ?? 0, statuses).Top;

            var boss = unit.UnitType == UnitType.Boss;
            var maxEnergy = boss && hud?.Energy != null ? hud.MaxEnergy : 0;
            var textHeight = boss ? _hud.G7.Measure(unit.Hp.ToString(), outline: true).y : 0;
            return ScreenLayout.EnemyHeadOf(feet, box.Flipped, boss, unit.Shield > 0, maxEnergy, textHeight, statuses).Top;
        }

        private string TickStatus(PlaybackCue cue)
        {
            var e = _part?.Events.FirstOrDefault(candidate => candidate.Seq == cue.Seq);
            if (e == null || e.Type != EventType.StatusTicked) return null;
            return _statusOfInstance.TryGetValue(((StatusTickedPayload)e.Payload).InstanceId, out var def) ? def : "";
        }

        // ---------------------------------------------------------------- 화면 맞추기

        /// <summary>
        /// 기기 화면 대신 주어진 크기와 안전 영역에 맞춰 바로 다시 그린다. 이후로는 기기 화면을 따르지 않는다.
        /// 캡처와 테스트가 여러 해상도를 한 판에서 찍을 때 쓴다. 카메라를 그 크기의 렌더 텍스처로 그려야 같은 자리가 된다.
        /// </summary>
        public void FitTo(int width, int height, Rect safeArea)
        {
            _fitPinned = true;
            ApplyFit(new Vector2Int(width, height), safeArea);
            Draw();
        }

        private void ApplyFit()
        {
            if (_fitPinned) return;
            ApplyFit(new Vector2Int(UnityEngine.Screen.width, UnityEngine.Screen.height), UnityEngine.Screen.safeArea);
        }

        private void ApplyFit(Vector2Int size, Rect safe)
        {
            if (size == _lastScreen && safe == _lastSafe && _fit.Zoom > 0) return;
            _lastScreen = size;
            _lastSafe = safe;
            _fit = ScreenFit.For(size.x, size.y, safe);

            ScreenCamera.Apply(_fit, size, screenCamera, pixelPerfect);
        }

        /// <summary>기기 화면의 점(왼쪽 아래가 0)을 캔버스의 원본 px 로(<see cref="ScreenFit.ToCanvas"/>).</summary>
        public Vector2Int ToCanvas(Vector2 screenPoint) => _fit.ToCanvas(screenPoint);

        // ---------------------------------------------------------------- 입력

        private void HandleInput()
        {
            var keyboard = Keyboard.current;
            var keys = keyboard == null ? Array.Empty<Key>() : Keys.Where(key => keyboard[key].wasPressedThisFrame).ToArray();
            var pointer = Pointer.current;
            Vector2Int? down = null, up = null;
            if (pointer != null && pointer.press.wasPressedThisFrame) down = ToCanvas(pointer.position.ReadValue());
            if (pointer != null && pointer.press.wasReleasedThisFrame) up = ToCanvas(pointer.position.ReadValue());
            InputFrame(keys, down, up);
        }

        /// <summary>
        /// 한 프레임의 입력. 키, 누름, 뗌 순서로 처리한다. 유물 설명 창이 열려 있었는지는 프레임 처음에 한 번 읽어
        /// 키와 누름이 같이 쓴다. 그래서 같은 프레임의 키가 창을 닫아도 그 프레임의 누름은 창이 열린 때의 누름이다.
        /// </summary>
        public void InputFrame(IReadOnlyList<Key> keys, Vector2Int? down, Vector2Int? up)
        {
            var open = _openRelic >= 0;
            PressKeys(keys);
            if (down.HasValue) Down(down.Value, open);
            if (up.HasValue) PointerUp(up.Value);
        }

        private static readonly Key[] Keys = { Key.Space, Key.S, Key.A, Key.Q, Key.Digit1, Key.Digit2, Key.Digit3, Key.Digit4 };

        /// <summary>한 프레임에 누른 키들.</summary>
        public void PressKeys(IReadOnlyList<Key> keys)
        {
            if (keys.Count == 0) return;
            if (_openRelic >= 0)
            {
                // 설명 창이 열린 프레임의 키는 모두 창을 닫는 데만 쓴다.
                _openRelic = -1;
                return;
            }

            foreach (var key in keys) PressKey(key);
        }

        /// <summary>키 하나. Space 배속, S 건너뛰기, A 자동전투, Q 일반 공격, 1~4 스킬 칸.</summary>
        public void PressKey(Key key)
        {
            if (_openRelic >= 0)
            {
                // 설명 창이 열린 동안의 키는 창을 닫기만 한다.
                _openRelic = -1;
                return;
            }

            switch (key)
            {
                case Key.Space: CycleSpeed(); return;
                case Key.S: Skip(); return;
                case Key.A: ToggleAuto(); return;
                case Key.Q: PressAttack(); return;
            }

            if (key >= Key.Digit1 && key <= Key.Digit4) PressSkill(key - Key.Digit1);
        }

        /// <summary>누름. 버튼은 손을 뗄 때 같은 버튼 위면 눌린다. 누른 동안은 눌린 모양이다.</summary>
        public void PointerDown(Vector2Int canvas) => Down(canvas, _openRelic >= 0);

        private void Down(Vector2Int canvas, bool whileOpen)
        {
            _down = _hud.HitTest(canvas);
            _downOnField = !_down.HasValue && ScreenLayout.Field.Contains(canvas);
            _downWhileOpen = whileOpen;
        }

        public void PointerUp(Vector2Int canvas)
        {
            var down = _down;
            var onField = _downOnField;
            var whileOpen = _downWhileOpen;
            _down = null;
            _downOnField = false;
            _downWhileOpen = false;
            var up = _hud.HitTest(canvas);

            if (whileOpen && _openRelic < 0) return; // 누른 뒤 창이 다른 입력으로 닫혔다. 이 누름은 할 일이 없다.
            if (_openRelic >= 0 || whileOpen)
            {
                // 설명 창이 열린 동안의 탭은 창을 닫기만 한다. 다른 유물 칸이면 그 칸의 창으로 바꾼다.
                var other = down.HasValue && up.HasValue && Same(down.Value, up.Value) && up.Value.Button == HudButton.Relic && up.Value.Index != _openRelic;
                _openRelic = other ? up.Value.Index : -1;
                return;
            }

            if (down.HasValue && up.HasValue && Same(down.Value, up.Value))
            {
                Activate(up.Value);
                return;
            }

            if (onField && !up.HasValue && ScreenLayout.Field.Contains(canvas) && !OnAnyUnit(canvas) && Playing) Skip();
        }

        /// <summary>사망 연출 중이라 HUD 가 탭 자리를 지운 유닛도 그림이 남아 있으면 빈 전장이 아니다. 펫의 누를 자리(돌진해 나간 자리 포함)도 빈 전장이 아니다.</summary>
        private bool OnAnyUnit(Vector2Int canvas)
        {
            if (_companions.Any(companion => companion.Tap.Contains(canvas))) return true;
            foreach (var unit in _feet)
            {
                if (!_boxes.TryGetValue(unit.Key, out var box)) continue;
                var side = _live.State.Units[unit.Key].Side;
                if (ScreenLayout.InkRect(unit.Value, side == Side.Enemy ? box.Flipped : box).Contains(canvas)) return true;
            }

            return false;
        }

        private static bool Same(HudTarget a, HudTarget b) => a.Button == b.Button && a.Index == b.Index && a.UnitId == b.UnitId;

        private void Activate(HudTarget target)
        {
            if (target.UnitId.HasValue)
            {
                TapEnemy(target.UnitId.Value);
                return;
            }

            switch (target.Button)
            {
                case HudButton.Attack: PressAttack(); break;
                case HudButton.Skill0:
                case HudButton.Skill1:
                case HudButton.Skill2:
                case HudButton.Skill3: PressSkill(target.Button - HudButton.Skill0); break;
                case HudButton.Speed: CycleSpeed(); break;
                case HudButton.Auto: ToggleAuto(); break;
                case HudButton.Retry: Retry(); break;
                case HudButton.Continue:
                case HudButton.Exit:
                    if (_external == null) ShowPicker();
                    else if (_result != null && !_closedSent)
                    {
                        _closedSent = true;
                        Closed?.Invoke(_result);
                    }
                    break;
                case HudButton.Pick: StartBattle(target.Index); break;
                case HudButton.Relic: TapRelic(target.Index); break;
            }
        }

        // ---------------------------------------------------------------- 그리기

        private void Draw()
        {
            var now = Time.unscaledTime;
            if (_toast != null && now >= _toastUntil) _toast = null;
            var scene = new HudScene
            {
                Speed = _speed > 0 ? _speed : 1,
                Toast = _toast,
                Result = _result,
                Pressed = _down?.Button ?? HudButton.None,
                PickPressed = _down?.Button == HudButton.Pick ? _down.Value.Index : -1,
                Relics = _relics,
                RelicLit = new HashSet<int>(_relicLitUntil.Where(item => item.Value > now).Select(item => item.Key)),
                OpenRelic = _openRelic
            };

            if (_live != null && director.Stage != null)
            {
                var model = director.Cursor?.Model;
                scene.Units = model != null ? model.Units : _live.Start;
                scene.Hud = _tracker.Current;
                scene.UnitSprites = _sprites;
                scene.UnitBoxes = _boxes;
                scene.Feet = _feet;
                scene.AutoBattle = _live.State.AutoBattle;
                scene.WaitingForInput = AwaitingInput;
                scene.Companions = _companions;
                FillPlayer(scene, now);
                scene.Hint = Hint(scene);
                foreach (var notice in _notices.Where(item => item.Value.Until > now)) scene.Notices[notice.Key] = notice.Value.Text;
            }

            if (_picking)
            {
                // 판 목록은 고르기를 열 때 한 번 읽는다(테스트가 판을 더하면 다시 읽는다).
                if (_picks == null || _picks.Length != battles.Length) _picks = battles.Select(PickOf).ToArray();
                scene.Picks = _picks;
            }

            LastScene = scene;
            _hud.Draw(scene, _fit.Zoom > 0 ? _fit : ScreenFit.For(ScreenLayout.Width, ScreenLayout.Height, new Rect(0, 0, ScreenLayout.Width, ScreenLayout.Height)));
        }

        private void FillPlayer(HudScene scene, float now)
        {
            var player = _live.State.Units[0];
            var energy = scene.Hud.Units[0].Energy ?? 0;
            scene.Slots = _live.State.Slots.InstanceIds.Select(id =>
            {
                var skill = id.HasValue ? player.Skills.First(owned => owned.InstanceId == id.Value) : null;
                return new SkillSlotView
                {
                    InstanceId = id,
                    SkillId = skill?.Def.Id,
                    Name = skill?.Def.Name,
                    Cost = skill?.Def.Cost ?? 0,
                    Locked = skill?.Locked ?? false,
                    AllEnemies = skill?.Def.TargetType == TargetType.AllEnemies,
                    Affordable = skill != null && energy >= skill.Def.Cost
                };
            }).ToArray();

            scene.Passives = player.Skills.Where(skill => skill.Def.Kind == SkillKind.Passive && !IsRelicPassive(skill.Def.Id)).Select(skill =>
            {
                var fromPet = skill.SourceRef.Kind == SourceKind.Companion;
                return new PassiveView
                {
                    InstanceId = skill.InstanceId,
                    SkillId = skill.Def.Id,
                    FromPet = fromPet,
                    PetSprite = fromPet && _companionSprites.TryGetValue(skill.SourceRef.Id, out var sprite) ? sprite : null,
                    RoundsLeft = fromPet && skill.Def.Trigger == SkillTrigger.OnEveryNRounds ? RoundsLeft(scene.Hud.Round, skill.Def.TriggerParam.Value) : (int?)null,
                    Lit = _passiveLitUntil.TryGetValue(skill.InstanceId, out var until) && until > now
                };
            }).ToList();
        }

        /// <summary>
        /// N 라운드마다 라운드 끝에 발동하는 펫 스킬이 다음에 발동할 때까지 남은 라운드. 이번 라운드 끝이면 1 이다.
        /// 첫 라운드 전(round 0)은 첫 라운드를 센다. 발동한 라운드가 끝나고 다음 라운드가 시작하면 다시 N 이다.
        /// </summary>
        internal static int RoundsLeft(int round, int period) => period - (Math.Max(round, 1) - 1) % period;

        /// <summary>아래 판의 안내 한 줄.</summary>
        private string Hint(HudScene scene)
        {
            if (_result != null) return "";
            if (scene.AutoBattle) return "자동 전투 중";
            if (AwaitingInput)
            {
                var energy = scene.Hud.Units[0].Energy ?? 0;
                return scene.Slots.Any(slot => slot.Affordable) || scene.Slots.All(slot => slot.InstanceId == null)
                    ? "내 턴 · 행동을 고르세요"
                    : $"에너지 {energy} · 공격으로 모으세요";
            }

            var actor = scene.Hud.ActorId;
            if (!actor.HasValue) return "";
            return _live.State.Units[actor.Value].Side == Side.Ally ? "내 턴" : "적의 턴 · 누르면 건너뛰기";
        }

        private PickView PickOf(TextAsset battle)
        {
            try
            {
                var setup = _reader.Battle(battle.bytes, seed);
                var boss = setup.Enemies.Any(enemy => enemy.UnitType == UnitType.Boss) ? " · 보스" : "";
                return new PickView { Label = battle.name, Detail = $"적 {setup.Enemies.Count}{boss} · 스킬 {setup.Player.Skills.Count}" };
            }
            catch (Exception e)
            {
                return new PickView { Label = battle.name, Detail = "읽지 못함: " + e.Message };
            }
        }

    }
}
