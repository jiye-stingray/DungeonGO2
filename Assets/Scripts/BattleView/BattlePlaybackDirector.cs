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

        private readonly Dictionary<int, UnitView> _views = new Dictionary<int, UnitView>();
        private readonly List<Active> _active = new List<Active>();
        private PlaybackScript _script;
        private PlaybackCursor _cursor;
        private Transform _stage;

        public PlaybackScript Script => _script;
        public PlaybackCursor Cursor => _cursor;
        public IReadOnlyDictionary<int, UnitView> Views => _views;
        public bool IsFinished => _cursor != null && _cursor.IsFinished && _active.Count == 0;
        public event Action Finished;

        /// <summary>앞의 재생을 치우고 처음부터 재생한다.</summary>
        public void Play(PlaybackScript script)
        {
            if (script == null) throw new ArgumentNullException(nameof(script));
            Clear();

            _script = script;
            _cursor = new PlaybackCursor(script, settings.ToTiming());
            _stage = new GameObject("Stage").transform;
            _stage.SetParent(transform, false);
            BuildFloor();

            foreach (var unit in script.Start)
            {
                var view = new GameObject($"Unit {unit.UnitId} {unit.SourceId}").AddComponent<UnitView>();
                view.transform.SetParent(_stage, false);
                view.Init(unit, art.For(unit.SourceId, unit.Side), settings, art.spriteMaterial, art.flashMaterial, layout.HomeOf(unit.Side, unit.SlotIndex));
                _views[unit.UnitId] = view;
            }

            if (script.Skipped.Count > 0) Debug.LogWarning("재생이 모르는 이벤트를 건너뛰었다: " + string.Join(", ", script.Skipped));
            Render();
        }

        public bool SetSpeed(int speed) => _cursor != null && _cursor.SetSpeed(speed);

        public int CycleSpeed() => _cursor?.CycleSpeed() ?? 0;

        /// <summary>남은 동작을 보여 주지 않고 전투가 끝난 모습으로 맞춘다.</summary>
        public void Skip()
        {
            if (_cursor == null || IsFinished) return;
            _cursor.SkipToEnd();
            foreach (var active in _active) active.Destroy();
            _active.Clear();
            Render();
            Finished?.Invoke();
        }

        /// <summary>실제로 흐른 초만큼 간다. 배속은 커서가 곱한다.</summary>
        public void Tick(double seconds)
        {
            if (_cursor == null || IsFinished) return;

            foreach (var group in _cursor.Advance(seconds)) Begin(group);
            Render();
            if (IsFinished) Finished?.Invoke();
        }

        private void Update()
        {
            if (tickOnUpdate) Tick(Time.deltaTime);
        }

        private void Begin(int group)
        {
            foreach (var cue in _script.Groups[group].Cues)
            {
                _active.Add(new Active(group, cue, Spawn(cue)));
            }
        }

        /// <summary>동작이 띄우는 숫자와 이펙트.</summary>
        private List<Spawned> Spawn(PlaybackCue cue)
        {
            var spawned = new List<Spawned>();
            if (!cue.UnitId.HasValue || !_views.TryGetValue(cue.UnitId.Value, out var view)) return spawned;

            var head = view.Home + new Vector2Int(0, view.HeightPx + settings.numberGapPx);
            var middle = view.Home + new Vector2Int(0, view.HeightPx / 2);
            switch (cue.Kind)
            {
                case CueKind.Hit:
                    spawned.Add(new Spawned(FloatingSprites.Effect(_stage, "Hit Spark", art.hitEffect, middle, art.spriteMaterial, EffectSortingOrder), true));
                    AddHitNumbers(spawned, cue, view, head);
                    break;
                case CueKind.Miss:
                    spawned.Add(new Spawned(FloatingSprites.Word(_stage, "Miss", new[] { art.miss }, head, art.spriteMaterial, NumberSortingOrder), false));
                    break;
                case CueKind.ShieldBreak:
                    spawned.Add(new Spawned(FloatingSprites.Effect(_stage, "Shield Break", art.shieldBreakEffect, middle, art.spriteMaterial, EffectSortingOrder), true));
                    break;
            }

            return spawned;
        }

        /// <summary>
        /// HP 로 간 피해를 띄운다. 플레이어가 맞으면 빨강, 치명타는 큰 노랑, 나머지는 흰색이다.
        /// 쉴드가 막은 양은 청록으로 그 위에 띄운다.
        /// </summary>
        private void AddHitNumbers(List<Spawned> spawned, PlaybackCue cue, UnitView view, Vector2Int head)
        {
            var showHp = cue.HpDamage > 0 || cue.ShieldAbsorbed == 0;
            if (showHp)
            {
                var digits = cue.IsCrit ? art.bigYellow : view.Side == Side.Ally ? art.smallRed : art.smallWhite;
                spawned.Add(new Spawned(FloatingSprites.Number(_stage, cue.HpDamage, digits, head, art.spriteMaterial, NumberSortingOrder), false));
                head.y += PixelSnap.Height(digits[0]) - 1;
            }

            if (cue.ShieldAbsorbed > 0)
            {
                spawned.Add(new Spawned(FloatingSprites.Number(_stage, cue.ShieldAbsorbed, art.smallTeal, head, art.spriteMaterial, NumberSortingOrder), false));
            }
        }

        private void Render()
        {
            var position = _cursor.PositionMs;
            var timing = settings.ToTiming();

            for (var i = _active.Count - 1; i >= 0; i--)
            {
                var active = _active[i];
                var progress = _cursor.Progress(active.Group, active.Cue.Kind);
                var cueMs = timing.Of(active.Cue.Kind);
                var elapsed = position - _cursor.StartMs(active.Group);

                foreach (var spawned in active.Spawned)
                {
                    if (spawned.Frames) spawned.Sprites.RenderFrames(elapsed, settings.effectFrameMs);
                    else spawned.Sprites.RenderRise(progress, settings.numberRisePx, cueMs, settings.blinkMs);
                }

                if (progress >= 1)
                {
                    active.Destroy();
                    _active.RemoveAt(i);
                }
            }

            foreach (var view in _views.Values)
            {
                var alive = _cursor.Model.Units[view.UnitId].IsAlive;
                var current = _active.LastOrDefault(active => active.Cue.UnitId == view.UnitId && active.Cue.Kind != CueKind.ShieldBreak && active.Cue.Kind != CueKind.HpSet);
                if (current == null)
                {
                    view.Render(position, alive, null, 0, 0, 0);
                    continue;
                }

                var cue = current.Cue;
                var dying = cue.Kind == CueKind.Death;
                view.Render(position, alive || dying, cue, _cursor.Progress(current.Group, cue.Kind), timing.Of(cue.Kind), Direction(view, cue));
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
                    // 대부분 첫 타일이고 여섯 칸에 하나쯤 다른 타일이 섞인다. 자리마다 정해져 있어 다시 그려도 같다.
                    var hash = ((x * 73856093) ^ (y * 19349663)) & 0x7fffffff;
                    tile.sprite = hash % 6 == 0 && art.floor.Length > 1 ? art.floor[1 + hash / 6 % (art.floor.Length - 1)] : art.floor[0];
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
            if (_stage != null)
            {
                if (Application.isPlaying) Destroy(_stage.gameObject);
                else DestroyImmediate(_stage.gameObject);
            }

            _stage = null;
            _cursor = null;
            _script = null;
        }

        private void OnDestroy() => Clear();

        private sealed class Active
        {
            public Active(int group, PlaybackCue cue, List<Spawned> spawned)
            {
                Group = group;
                Cue = cue;
                Spawned = spawned;
            }

            public int Group { get; }
            public PlaybackCue Cue { get; }
            public List<Spawned> Spawned { get; }

            public void Destroy()
            {
                foreach (var spawned in Spawned) spawned.Sprites.Destroy();
                Spawned.Clear();
            }
        }

        /// <summary>띄운 그림. Frames 면 프레임을 넘기는 이펙트, 아니면 떠오르는 글자다.</summary>
        private readonly struct Spawned
        {
            public Spawned(FloatingSprites sprites, bool frames)
            {
                Sprites = sprites;
                Frames = frames;
            }

            public FloatingSprites Sprites { get; }
            public bool Frames { get; }
        }
    }
}
