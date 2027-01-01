using System;
using System.Collections.Generic;
using System.Linq;
using DungeonGO2.Battle.Playback;
using UnityEngine;

namespace DungeonGO2.Battle.View
{
    /// <summary>
    /// 재생할 것을 받아 화면에서 차례로 보여 준다. 전투 규칙은 부르지 않고 재생할 것만 읽는다.
    /// 화면은 재생 위치 하나에서 정해지므로 배속을 바꾸거나 건너뛰어도 어긋나지 않는다.
    /// </summary>
    public sealed class BattlePlaybackDirector : MonoBehaviour
    {
        private const int NumberSortingOrder = 3000;
        private const int EffectSortingOrder = 2000;

        public BattlePlaybackSettings settings;
        public BattlePlaybackArt art;
        public BattleStageLayout layout;
        [Tooltip("켜면 Update 마다 실제 시간만큼 간다. 끄면 Tick 을 부르는 쪽이 시간을 준다")]
        public bool tickOnUpdate = true;
        [Tooltip("켜면 layout 의 칸 수만큼 바닥을 깐다. 전투 화면은 바닥과 벽을 스스로 그린다")]
        public bool buildFloor = true;

        private readonly Dictionary<int, UnitView> _views = new Dictionary<int, UnitView>();
        /// <summary>companionId → 펫 그림.</summary>
        private readonly Dictionary<int, UnitView> _companions = new Dictionary<int, UnitView>();
        private readonly List<Active> _active = new List<Active>();
        private PlaybackScript _script;
        private PlaybackCursor _cursor;
        private Transform _stage;
        /// <summary>토막이 바뀌어도 이어 갈 배속. 아직 정하지 않았으면 null 이라 토막의 배속을 쓴다.</summary>
        private int? _speed;

        public PlaybackScript Script => _script;
        /// <summary>재생 위치. 화면을 거치지 않고 진행하면 화면과 어긋나므로 테스트에만 보인다.</summary>
        internal PlaybackCursor Cursor => _cursor;
        /// <summary>유닛마다의 그림. 순서는 unitId 순이다.</summary>
        public IEnumerable<UnitView> Views => _views.Values.OrderBy(view => view.UnitId).Select(view => view);

        public UnitView ViewOf(int unitId) => _views[unitId];
        /// <summary>펫마다의 그림. 순서는 companionId 순이다.</summary>
        public IEnumerable<UnitView> CompanionViews => _companions.OrderBy(pair => pair.Key).Select(pair => pair.Value);

        /// <summary>Begin 뒤에 펫 하나를 세운다. 펫의 스킬이 낸 돌진은 주인 대신 이 그림이 한다.</summary>
        public void AddCompanion(int companionId, UnitSprites sprites, Vector2Int home)
        {
            if (_stage == null) throw new InvalidOperationException("Begin 으로 유닛을 먼저 세운다");
            if (_companions.ContainsKey(companionId)) throw new ArgumentException("companion " + companionId + " is already standing");
            var view = new GameObject($"Companion {companionId}").AddComponent<UnitView>();
            view.transform.SetParent(_stage, false);
            view.InitCompanion(companionId, sprites, settings, art.spriteMaterial, art.flashMaterial, home);
            _companions[companionId] = view;
        }
        public bool IsFinished => _cursor != null && _cursor.IsFinished && _active.Count == 0;
        /// <summary>끝까지 재생했거나 건너뛰었을 때 한 번.</summary>
        public event Action Finished;
        /// <summary>묶음 하나가 시작됐다. 건너뛰기로 한꺼번에 시작한 묶음도 차례로 알린다. HUD 는 이것을 따라 값을 바꾼다.</summary>
        public event Action<PlaybackGroup> GroupStarted;
        /// <summary>동작이 띄울 숫자를 정한다. 비우면 BattlePlaybackArt 의 숫자 그림을 쓴다.</summary>
        public IPlaybackNumbers Numbers { get; set; }
        /// <summary>유닛이 설 자리. 비우면 layout 을 쓴다.</summary>
        public Func<UnitSnapshot, IReadOnlyList<UnitSnapshot>, Vector2Int> Placement { get; set; }
        /// <summary>유닛과 떠 있는 그림이 놓이는 곳. 재생을 시작하기 전이면 null 이다.</summary>
        public Transform Stage => _stage;

        /// <summary>
        /// 앞의 재생을 치우고 처음부터 재생한다. 동작의 시간은 이때의 설정으로 정해진다.
        /// 대기 프레임과 깜빡임의 빠르기, 움직임 크기는 그릴 때마다 설정을 읽는다.
        /// </summary>
        public void Play(PlaybackScript script)
        {
            if (script == null) throw new ArgumentNullException(nameof(script));
            Begin(script.Start);
            PlayPart(script);
        }

        /// <summary>앞의 재생을 치우고 유닛을 세운다. 재생할 것은 PlayPart 로 차례로 준다. 배속은 처음 토막의 것으로 돌아간다.</summary>
        public void Begin(IReadOnlyList<UnitSnapshot> units)
        {
            if (units == null) throw new ArgumentNullException(nameof(units));
            Clear();

            _stage = new GameObject("Stage").transform;
            _stage.SetParent(transform, false);
            if (buildFloor) BuildFloor();

            var enemyOrder = units.Where(unit => unit.Side == Side.Enemy).OrderBy(unit => unit.SlotIndex).Select(unit => unit.UnitId).ToList();
            foreach (var unit in units)
            {
                var view = new GameObject($"Unit {unit.UnitId} {unit.SourceId}").AddComponent<UnitView>();
                view.transform.SetParent(_stage, false);
                var home = Placement?.Invoke(unit, units) ?? layout.HomeOf(unit.Side, enemyOrder.IndexOf(unit.UnitId));
                view.Init(unit, art.For(unit.SourceId, unit.Side), settings, art.spriteMaterial, art.flashMaterial, home);
                _views[unit.UnitId] = view;
            }
        }

        /// <summary>
        /// 세워 둔 유닛으로 다음 토막을 재생한다. 토막의 처음 값은 앞 토막이 끝난 값이어야 한다(직접 조작하는 전투는 한 번 나아갈 때마다 토막 하나다).
        /// 남은 동작이 있으면 치우고 시작한다. 배속은 앞 토막에서 고른 것을 잇는다.
        /// </summary>
        public void PlayPart(PlaybackScript part)
        {
            if (part == null) throw new ArgumentNullException(nameof(part));
            if (_stage == null) throw new InvalidOperationException("Begin 으로 유닛을 먼저 세운다");
            if (part.Start.Count != _views.Count || part.Start.Any(unit => !_views.ContainsKey(unit.UnitId)))
            {
                throw new ArgumentException("토막의 유닛이 세워 둔 유닛과 다르다", nameof(part));
            }

            foreach (var active in _active) active.Destroy();
            _active.Clear();
            _script = part;
            _cursor = new PlaybackCursor(part, settings.ToTiming());
            if (_speed.HasValue && !_cursor.SetSpeed(_speed.Value)) _speed = null;

            if (part.Skipped.Count > 0) Debug.LogWarning("재생이 모르는 이벤트를 건너뛰었다: " + string.Join(", ", part.Skipped));
            Render();
        }

        /// <summary>지금 배속. 재생을 시작하기 전이면 null 이다.</summary>
        public int? Speed => _cursor?.Speed;

        public bool SetSpeed(int speed)
        {
            if (_cursor == null || !_cursor.SetSpeed(speed)) return false;
            _speed = speed;
            return true;
        }

        /// <summary>다음 배속. 재생을 시작하기 전이면 null 이다.</summary>
        public int? CycleSpeed()
        {
            if (_cursor == null) return null;
            _speed = _cursor.CycleSpeed();
            return _speed;
        }

        /// <summary>남은 동작을 보여 주지 않고 전투가 끝난 모습으로 맞춘다.</summary>
        public void Skip()
        {
            if (_cursor == null || IsFinished) return;
            foreach (var group in _cursor.SkipToEnd()) GroupStarted?.Invoke(_script.Groups[group]);
            foreach (var active in _active) active.Destroy();
            _active.Clear();
            Render();
            Finished?.Invoke();
        }

        /// <summary>실제로 흐른 초만큼 간다. 배속은 커서가 곱한다.</summary>
        public void Tick(double seconds)
        {
            if (_cursor == null || IsFinished) return;

            foreach (var group in _cursor.Advance(seconds)) BeginGroup(group);
            Render();
            if (IsFinished) Finished?.Invoke();
        }

        private void Update()
        {
            if (tickOnUpdate) Tick(Time.deltaTime);
        }

        private void BeginGroup(int group)
        {
            GroupStarted?.Invoke(_script.Groups[group]);
            var cues = _script.Groups[group].Cues;
            for (var i = 0; i < cues.Count; i++) _active.Add(new Active(group, i, cues[i], Spawn(cues[i])));
        }

        /// <summary>동작이 띄우는 숫자와 이펙트.</summary>
        private List<FloatingSprites> Spawn(PlaybackCue cue)
        {
            var spawned = new List<FloatingSprites>();
            if (!cue.UnitId.HasValue || !_views.TryGetValue(cue.UnitId.Value, out var view)) return spawned;

            var head = view.Home + new Vector2Int(0, view.HeightPx + settings.numberGapPx);
            var middle = view.Home + new Vector2Int(0, view.HeightPx / 2);
            var numbers = new SpriteLayer(art.spriteMaterial, NumberSortingOrder);
            var effects = new SpriteLayer(art.spriteMaterial, EffectSortingOrder);
            if (Numbers != null)
            {
                if (cue.Kind == CueKind.Hit) spawned.Add(FloatingSprites.Effect(_stage, "Hit Spark", art.hitEffect, middle, effects));
                if (cue.Kind == CueKind.ShieldGain && cue.Applied != 0)
                {
                    spawned.Add(FloatingSprites.Effect(_stage, "Shield Gain", art.shieldBreakEffect.Reverse().ToArray(), middle, effects));
                }

                if (cue.Kind == CueKind.ShieldBreak || cue.Kind == CueKind.ShieldLoss)
                {
                    spawned.Add(FloatingSprites.Effect(_stage, "Shield Break", art.shieldBreakEffect, middle, effects));
                }

                spawned.AddRange(Numbers.Spawn(_stage, cue, view, numbers));
                return spawned;
            }

            switch (cue.Kind)
            {
                case CueKind.Hit:
                    spawned.Add(FloatingSprites.Effect(_stage, "Hit Spark", art.hitEffect, middle, effects));
                    AddHitNumbers(spawned, cue, view, head, numbers);
                    break;
                case CueKind.Miss:
                    spawned.Add(FloatingSprites.Word(_stage, "Miss", new[] { art.miss }, head, numbers));
                    break;
                case CueKind.ShieldBreak:
                case CueKind.ShieldLoss:
                    spawned.Add(FloatingSprites.Effect(_stage, "Shield Break", art.shieldBreakEffect, middle, effects));
                    break;
                case CueKind.Heal:
                    if (cue.Applied > 0) spawned.Add(FloatingSprites.Number(_stage, cue.Applied, art.smallGreen, head, numbers));
                    break;
                case CueKind.ShieldGain:
                    // 깨질 때 흩어지는 조각이 거꾸로 모인다. 상한에 막혀 더해진 것이 없으면 보이지 않는다.
                    if (cue.Applied == 0) break;
                    spawned.Add(FloatingSprites.Effect(_stage, "Shield Gain", art.shieldBreakEffect.Reverse().ToArray(), middle, effects));
                    spawned.Add(FloatingSprites.Number(_stage, cue.Applied, art.smallTeal, head, numbers));
                    break;
            }

            return spawned;
        }

        /// <summary>
        /// HP 로 간 피해를 띄운다. 플레이어가 맞으면 빨강, 치명타는 큰 노랑, 나머지는 흰색이다.
        /// 쉴드가 막은 양은 청록으로 그 위에 띄운다. 쉴드가 다 막으면 청록 하나다.
        /// </summary>
        private void AddHitNumbers(List<FloatingSprites> spawned, PlaybackCue cue, UnitView view, Vector2Int head, SpriteLayer layer)
        {
            if (cue.HpDamage > 0 || cue.ShieldAbsorbed == 0)
            {
                var digits = cue.IsCrit ? art.bigYellow : view.Side == Side.Ally ? art.smallRed : art.smallWhite;
                spawned.Add(FloatingSprites.Number(_stage, cue.HpDamage, digits, head, layer));
                head.y += PixelSnap.Height(digits[0]) - 1;
            }

            if (cue.ShieldAbsorbed > 0) spawned.Add(FloatingSprites.Number(_stage, cue.ShieldAbsorbed, art.smallTeal, head, layer));
        }

        private void Render()
        {
            for (var i = _active.Count - 1; i >= 0; i--)
            {
                var active = _active[i];
                var moment = _cursor.Moment(active.Group, active.Index);
                foreach (var floating in active.Spawned) floating.Render(moment, settings);
                if (!moment.IsOver) continue;

                active.Destroy();
                _active.RemoveAt(i);
            }

            foreach (var view in _views.Values)
            {
                var alive = _cursor.Model[view.UnitId].IsAlive;
                var current = _active.LastOrDefault(active => active.Cue.UnitId == view.UnitId && !DrawnByCompanion(active.Cue) && UnitView.Animates(active.Cue.Kind));
                if (current == null)
                {
                    view.Render(_cursor.PositionMs, alive, null, 0);
                    continue;
                }

                var dying = current.Cue.Kind == CueKind.Death;
                view.Render(_cursor.PositionMs, alive || dying, _cursor.Moment(current.Group, current.Index), Direction(view, current.Cue));
            }

            RenderCompanions();
        }

        /// <summary>
        /// 주인이 그리지 않는 펫의 돌진. 펫 그림이 있으면 펫이 한다. 펫 그림을 세우지 않은 재생(데모 등)에서는 상대를 노린 돌진만 주인이 하고,
        /// 아군에게 쓴 펫 스킬의 돌진은 아무도 하지 않는다.
        /// </summary>
        private bool DrawnByCompanion(PlaybackCue cue)
        {
            if (!cue.CompanionId.HasValue) return false;
            if (_companions.ContainsKey(cue.CompanionId.Value)) return true;
            var owner = _views[cue.UnitId.Value];
            return !cue.TargetIds.Any(id => _views.TryGetValue(id, out var target) && target.Side != owner.Side);
        }

        private void RenderCompanions()
        {
            foreach (var pair in _companions)
            {
                var current = _active.LastOrDefault(active => active.Cue.Kind == CueKind.Lunge && active.Cue.CompanionId == pair.Key);
                if (current == null) pair.Value.Render(_cursor.PositionMs, true, null, 0);
                else pair.Value.Render(_cursor.PositionMs, true, _cursor.Moment(current.Group, current.Index), Direction(pair.Value, current.Cue));
            }
        }

        /// <summary>돌진은 상대 쪽, 맞거나 피하면 자기 진영 쪽이다.</summary>
        private int Direction(UnitView view, PlaybackCue cue)
        {
            if (cue.Kind == CueKind.Lunge && cue.TargetIds.Count > 0)
            {
                var targetX = cue.TargetIds.Where(_views.ContainsKey).Select(id => _views[id].Home.x).DefaultIfEmpty(view.Home.x).Average();
                return targetX >= view.Home.x ? 1 : -1;
            }

            return view.Side == Side.Ally ? -1 : 1;
        }

        private void BuildFloor()
        {
            if (art.floor.Length == 0) return;

            var floor = new GameObject("Floor").transform;
            floor.SetParent(_stage, false);
            var size = layout.floorTiles;
            for (var y = 0; y < size.y; y++)
            {
                for (var x = 0; x < size.x; x++)
                {
                    var tile = new GameObject($"Floor {x},{y}").AddComponent<SpriteRenderer>();
                    tile.transform.SetParent(floor, false);
                    // 대부분 첫 타일이고 열 칸에 하나쯤 다른 타일이 섞인다. 자리마다 정해져 있어 다시 그려도 같다.
                    var hash = ((x * 73856093) ^ (y * 19349663)) & 0x7fffffff;
                    tile.sprite = hash % 10 == 0 && art.floor.Length > 1 ? art.floor[1 + hash / 10 % (art.floor.Length - 1)] : art.floor[0];
                    tile.sortingOrder = -1000;
                    if (art.spriteMaterial != null) tile.sharedMaterial = art.spriteMaterial;
                    tile.transform.localPosition = PixelSnap.ToWorld(new Vector2Int((x - size.x / 2) * 16 + 8, (y - size.y / 2) * 16 + 8));
                }
            }
        }

        private void Clear()
        {
            foreach (var active in _active) active.Destroy();
            _active.Clear();
            _views.Clear();
            _companions.Clear();
            if (_stage != null)
            {
                if (Application.isPlaying) Destroy(_stage.gameObject);
                else DestroyImmediate(_stage.gameObject);
            }

            _stage = null;
            _cursor = null;
            _script = null;
            _speed = null;
        }

        private void OnDestroy() => Clear();

        /// <summary>시작한 동작과 그 동작이 띄운 그림.</summary>
        private sealed class Active
        {
            public Active(int group, int index, PlaybackCue cue, List<FloatingSprites> spawned)
            {
                Group = group;
                Index = index;
                Cue = cue;
                Spawned = spawned;
            }

            public int Group { get; }
            /// <summary>묶음 안에서 몇 번째 동작인지.</summary>
            public int Index { get; }
            public PlaybackCue Cue { get; }
            public List<FloatingSprites> Spawned { get; }

            public void Destroy()
            {
                foreach (var floating in Spawned) floating.Destroy();
                Spawned.Clear();
            }
        }
    }
}
