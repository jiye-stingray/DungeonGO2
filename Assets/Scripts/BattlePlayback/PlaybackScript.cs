using System;
using System.Collections.Generic;
using System.Linq;

namespace DungeonGO2.Battle.Playback
{
    /// <summary>
    /// 끝난 전투의 이벤트를 화면이 차례로 할 동작의 묶음으로 바꾼 것. 전투 규칙의 값을 바꾸지 않고 읽기만 한다.
    /// </summary>
    public sealed class PlaybackScript
    {
        private PlaybackScript(IReadOnlyList<UnitSnapshot> start, IReadOnlyList<UnitSnapshot> final, IReadOnlyList<PlaybackGroup> groups,
            IReadOnlyList<SkippedEvent> skipped, Result result, IReadOnlyList<int> speedOptions, int speed)
        {
            Start = start;
            Final = final;
            Groups = groups;
            Skipped = skipped;
            Result = result;
            SpeedOptions = speedOptions;
            Speed = speed;
        }

        /// <summary>첫 이벤트 전의 유닛. 인덱스가 unitId 다.</summary>
        public IReadOnlyList<UnitSnapshot> Start { get; }
        /// <summary>전투가 끝났을 때의 유닛. 재생이 끝나거나 건너뛰면 화면이 이 값이 된다.</summary>
        public IReadOnlyList<UnitSnapshot> Final { get; }
        public IReadOnlyList<PlaybackGroup> Groups { get; }
        /// <summary>알지 못해 건너뛴 이벤트. 재생은 멈추지 않는다.</summary>
        public IReadOnlyList<SkippedEvent> Skipped { get; }
        public Result Result { get; }
        /// <summary>고를 수 있는 배속. 전투 설정의 값이다.</summary>
        public IReadOnlyList<int> SpeedOptions { get; }
        /// <summary>처음 배속. 전투에 적힌 값이다.</summary>
        public int Speed { get; }

        /// <summary>
        /// 이벤트를 동작으로 바꾼다. start 는 전투가 첫 이벤트를 남기기 전에 찍어 둔 유닛이고, finished 는 끝난 전투다.
        /// 전투 설정이 없어 speedOptions 가 null 이면 전투의 배속 하나만 고를 수 있다.
        /// </summary>
        public static PlaybackScript Build(IReadOnlyList<UnitSnapshot> start, BattleState finished, IReadOnlyList<int> speedOptions)
        {
            if (finished == null) throw new ArgumentNullException(nameof(finished));
            return Build(start, finished.Events, finished.Units.Select(UnitSnapshot.Of).ToArray(), finished.Result,
                speedOptions ?? new[] { finished.Speed }, finished.Speed);
        }

        /// <summary>이벤트 목록과 끝 값으로 만든다. 순서는 이벤트 목록의 순서다.</summary>
        public static PlaybackScript Build(IReadOnlyList<UnitSnapshot> start, IEnumerable<BattleEvent> events, IReadOnlyList<UnitSnapshot> final,
            Result result, IReadOnlyList<int> speedOptions, int speed)
        {
            if (start == null) throw new ArgumentNullException(nameof(start));
            if (events == null) throw new ArgumentNullException(nameof(events));
            if (final == null) throw new ArgumentNullException(nameof(final));
            if (result == Result.None) throw new ArgumentException("the battle has not ended");
            if (start.Count != final.Count) throw new ArgumentException("start and final have a different number of units");
            if (start.Where((unit, i) => unit.UnitId != i || final[i].UnitId != i).Any()) throw new ArgumentException("unit ids must be the indices");
            if (speedOptions == null || speedOptions.Count == 0 || speedOptions.Any(option => option <= 0)) throw new ArgumentException("speedOptions must be positive");
            if (!speedOptions.Contains(speed)) throw new ArgumentException("speed is not in speedOptions");

            var builder = new Builder(start);
            foreach (var e in events) builder.Add(e);
            builder.Flush();

            return new PlaybackScript(ReadOnlyItems.Of(start), ReadOnlyItems.Of(final), ReadOnlyItems.Of(builder.Groups), ReadOnlyItems.Of(builder.Skipped),
                result, ReadOnlyItems.Of(speedOptions), speed);
        }

        private sealed class Builder
        {
            private readonly Dictionary<int, UnitSnapshot> _units;
            private readonly List<PlaybackCue> _strike = new List<PlaybackCue>();
            /// <summary>피격 묶음 다음에 함께 보일 사망.</summary>
            private readonly List<PlaybackCue> _deaths = new List<PlaybackCue>();
            /// <summary>피격을 모으는 도중 나온 회복·쉴드 얻음·HP 보정과, 그 뒤에 죽은 그 유닛의 사망. 사망 묶음 뒤에 하나씩 혼자인 묶음으로 낸다.</summary>
            private readonly List<PlaybackCue> _later = new List<PlaybackCue>();
            /// <summary>깨진 쉴드의 주인과 그 ShieldBroken 의 번호. 바로 뒤에 오는 그 유닛의 Damaged 와 함께 내보낸다.</summary>
            private readonly Dictionary<int, int> _brokenShields = new Dictionary<int, int>();
            private int? _strikeActor;
            /// <summary>유닛마다 마지막으로 상대를 고른 대상. 효과마다 새로 고르면 바뀐다.</summary>
            private readonly Dictionary<int, Selection> _latest = new Dictionary<int, Selection>();
            /// <summary>유닛마다 이번 행동이 고른 대상. ActionChosen 바로 뒤의 TargetsResolved 다. 대상을 따로 고르지 않는 효과가 쓴다.</summary>
            private readonly Dictionary<int, Selection> _action = new Dictionary<int, Selection>();
            /// <summary>행동을 골랐고 그 대상의 TargetsResolved 를 아직 받지 않은 유닛과 고른 대상. 그사이 패시브가 고른 것과 가린다.</summary>
            private readonly Dictionary<int, IReadOnlyList<int>> _choosing = new Dictionary<int, IReadOnlyList<int>>();
            /// <summary>모으는 피격이 맞히는 대상과 마지막으로 맞힌 슬롯.</summary>
            private Selection _strikeSelection;
            private int _lastSlot;
            /// <summary>피격을 모으는 도중 다른 유닛이 상대를 대상으로 잡은 것. 그 유닛이 실제로 때릴 때 돌진으로 낸다.</summary>
            private PlaybackCue _pendingLunge;

            public Builder(IReadOnlyList<UnitSnapshot> start)
            {
                _units = start.ToDictionary(unit => unit.UnitId);
            }

            public List<PlaybackGroup> Groups { get; } = new List<PlaybackGroup>();
            public List<SkippedEvent> Skipped { get; } = new List<SkippedEvent>();

            public void Add(BattleEvent e)
            {
                switch (e.Type)
                {
                    case EventType.RoundStarted:
                        Single(PlaybackCue.RoundStart(e.Seq, ((RoundStartedPayload)e.Payload).Round));
                        break;
                    case EventType.TurnStarted:
                        _latest.Clear();
                        _action.Clear();
                        Single(PlaybackCue.TurnStart(e.Seq, e.ActorId.Value));
                        break;
                    case EventType.TargetsResolved:
                        AddLunge(e);
                        break;
                    case EventType.ShieldBroken:
                        _brokenShields[e.TargetId.Value] = e.Seq;
                        break;
                    case EventType.Damaged:
                        var damage = (DamageResult)e.Payload;
                        StartHit(e.ActorId, e.TargetId.Value);
                        if (_brokenShields.TryGetValue(e.TargetId.Value, out var brokenSeq))
                        {
                            _brokenShields.Remove(e.TargetId.Value);
                            Strike(PlaybackCue.ShieldBreak(brokenSeq, e.TargetId.Value));
                        }

                        Strike(PlaybackCue.Hit(e.Seq, e.TargetId.Value, damage, Math.Max(0, _units[e.TargetId.Value].Shield - damage.ShieldAbsorbed)));
                        break;
                    case EventType.Miss:
                        StartHit(e.ActorId, e.TargetId.Value);
                        Strike(PlaybackCue.Miss(e.Seq, e.TargetId.Value));
                        break;
                    case EventType.UnitDied:
                        var death = Applied(PlaybackCue.Death(e.Seq, e.TargetId.Value));
                        if (_later.Any(cue => cue.UnitId == death.UnitId)) _later.Add(death);
                        else _deaths.Add(death);
                        break;
                    case EventType.StatChanged:
                        var stat = (StatChangedPayload)e.Payload;
                        if (stat.Stat == StatType.Hp && stat.Hp.HasValue && e.TargetId.HasValue)
                        {
                            var unit = _units[e.TargetId.Value];
                            if (unit.Hp != stat.Hp.Value || unit.MaxHp != stat.After.Whole) LaterOrSingle(PlaybackCue.HpSet(e.Seq, e.TargetId.Value, stat));
                        }

                        break;
                    case EventType.Healed:
                        LaterOrSingle(PlaybackCue.Heal(e.Seq, e.TargetId.Value, (HealedPayload)e.Payload));
                        break;
                    case EventType.ShieldChanged:
                        LaterOrSingle(PlaybackCue.ShieldGain(e.Seq, e.TargetId.Value, (ShieldChangedPayload)e.Payload));
                        break;
                    case EventType.BattleEnded:
                        Single(PlaybackCue.BattleEnd(e.Seq, ((BattleEndedPayload)e.Payload).Result));
                        break;
                    case EventType.ActionChosen:
                        _latest.Remove(e.ActorId.Value);
                        _action.Remove(e.ActorId.Value);
                        _choosing[e.ActorId.Value] = ((ActionChosenPayload)e.Payload).TargetIds;
                        break;
                    case EventType.PassiveTriggered:
                    case EventType.EnergyChanged:
                    case EventType.FocusChanged:
                        // 화면이 보여 줄 동작이 없다. 에너지와 포커스는 HUD 가, 패시브는 그 효과의 이벤트가 보인다.
                        break;
                    default:
                        Skipped.Add(new SkippedEvent(e.Seq, e.Type.ToString()));
                        break;
                }
            }

            /// <summary>모아 둔 피격, 그 사망, 그동안 미룬 혼자인 동작을 차례로 묶음으로 내보낸다.</summary>
            public void Flush()
            {
                if (_strike.Count > 0) Groups.Add(new PlaybackGroup(_strike));
                if (_deaths.Count > 0) Groups.Add(new PlaybackGroup(_deaths));
                foreach (var cue in _later) Groups.Add(new PlaybackGroup(new[] { cue }));
                _strike.Clear();
                _deaths.Clear();
                _later.Clear();
                _strikeActor = null;
                _strikeSelection = null;
                _pendingLunge = null;
            }

            /// <summary>
            /// 혼자인 묶음이 될 동작. 피격을 모으는 중이면 그 공격이 끝난 뒤로 미룬다.
            /// 전체 공격 도중 맞은 적의 패시브가 회복·쉴드·최대 HP 를 바꿔도 같은 공격의 피격은 함께 보인다.
            /// 값은 이벤트 순서대로 지금 넣는다.
            /// </summary>
            private void LaterOrSingle(PlaybackCue cue)
            {
                if (_strike.Count > 0) _later.Add(Applied(cue));
                else Single(cue);
            }

            /// <summary>모아 둔 것을 내보낸 뒤 혼자인 묶음 하나를 더한다.</summary>
            private void Single(PlaybackCue cue)
            {
                Flush();
                Groups.Add(new PlaybackGroup(new[] { Applied(cue) }));
            }

            private void Strike(PlaybackCue cue) => _strike.Add(Applied(cue));

            /// <summary>
            /// 미뤄 둔 동작의 유닛을 다시 맞히면 모은 것을 먼저 내보낸다. 재생도 같은 유닛의 값을 이벤트 순서대로 넣는다.
            /// 그 유닛이 죽는 것은 미뤄 둔 동작 뒤에 혼자인 묶음으로 둔다.
            /// </summary>
            private void KeepOrder(int targetId)
            {
                if (_later.Any(cue => cue.UnitId == targetId)) Flush();
            }

            /// <summary>재생이 보는 유닛 값에 동작을 넣고 그 동작을 돌려준다.</summary>
            private PlaybackCue Applied(PlaybackCue cue)
            {
                if (cue.UnitId.HasValue) _units[cue.UnitId.Value] = _units[cue.UnitId.Value].After(cue);
                return cue;
            }

            /// <summary>
            /// 상대 진영을 칠 때만 돌진하고 앞의 피격을 닫는다. 자기와 아군에게 거는 것은 제자리에서 하며 묶음을 나누지 않는다.
            /// 다른 유닛의 피격을 모으는 중이면(맞은 적의 패시브가 때린 쪽을 대상으로 잡음) 그 유닛이 실제로 때릴 때까지 미루고,
            /// 때리지 않고 끝나면 돌진하지 않는다. 같은 공격의 피격은 갈라지지 않는다.
            /// </summary>
            private void AddLunge(BattleEvent e)
            {
                if (!e.ActorId.HasValue || !_units.TryGetValue(e.ActorId.Value, out var actor)) return;

                var payload = (TargetsResolvedPayload)e.Payload;
                var opponents = payload.ResolvedIds.Where(id => _units.TryGetValue(id, out var unit) && unit.Side != actor.Side).ToArray();
                var repicks = payload.TargetType == TargetType.RandomEnemy || payload.TargetType == TargetType.LowestHpEnemy;
                var selection = new Selection(opponents, repicks);
                if (_choosing.TryGetValue(actor.UnitId, out var chosen) && chosen.SequenceEqual(payload.ResolvedIds))
                {
                    _choosing.Remove(actor.UnitId);
                    _action[actor.UnitId] = selection;
                }

                if (opponents.Length == 0) return;

                _latest[actor.UnitId] = selection;

                var lunge = PlaybackCue.Lunge(e.Seq, actor.UnitId, opponents);
                if (_strike.Count > 0 && _strikeActor != actor.UnitId) _pendingLunge = lunge;
                else Single(lunge);
            }

            /// <summary>
            /// 한 번에 여럿을 치는 대상(전체 공격)을 슬롯 순서대로 맞히는 동안만 한 묶음으로 모은다.
            /// 때린 유닛이 바뀌거나, 대상이 바뀌거나(스킬의 다음 효과, 무작위로 다시 고른 대상),
            /// 앞 슬롯으로 돌아가면(여러 번 때리는 공격의 다음 히트) 다음 묶음으로 넘긴다. 미뤄 둔 돌진이 그 유닛의 것이면 먼저 낸다.
            /// </summary>
            private void StartHit(int? actorId, int targetId)
            {
                if (_pendingLunge != null && _pendingLunge.UnitId == actorId) Single(_pendingLunge);
                KeepOrder(targetId);

                var selection = SelectionOf(actorId, targetId);
                var slot = _units[targetId].SlotIndex;
                var gathering = _strike.Count > 0 && _strikeActor == actorId && slot > _lastSlot && selection.HitsTogether;
                var joins = gathering && _strikeSelection == selection;
                if (gathering && !joins && Widens(selection))
                {
                    foreach (var cue in _strike) selection.Hit.Add(cue.UnitId.Value);
                    joins = true;
                }

                if (!joins) Flush();

                _strikeActor = actorId;
                _strikeSelection = selection;
                _lastSlot = slot;
                selection.Hit.Add(targetId);
            }

            /// <summary>
            /// 한 적만 고른 대상(다시 고르지 않음)의 피격 뒤에 다른 적을 맞히면 같은 효과일 수 없다.
            /// 그 적도 행동이 고른 대상에 있으면, 앞의 고름은 피해 없는 효과(스탯 등)의 것이고 둘은 한 전체 공격이다.
            /// 이벤트에 효과의 경계가 없어서, 한 적을 고른 피해가 그 적을 쓰러뜨린 바로 뒤에 전체 효과가 와도 함께 보인다.
            /// </summary>
            private bool Widens(Selection selection)
            {
                return _strikeSelection != null && !_strikeSelection.HitsTogether && !_strikeSelection.Repicks
                    && _strike.All(cue => selection.Ids.Contains(cue.UnitId.Value));
            }

            /// <summary>
            /// 이 피격이 어느 대상에서 나왔나. 차례로 본다.
            /// 1. 마지막으로 고른 대상에 있고 아직 안 맞았으면 그 대상이다.
            /// 2. 마지막으로 고른 대상이 히트마다 다시 고르면(무작위, 최저 HP) 혼자 맞는다.
            /// 3. 행동이 고른 대상이 따로 있으면 대상을 따로 고르지 않는 효과로 보고 그 대상을 쓴다. 그 대상이 다시 고르면 혼자 맞는다.
            /// 4. 마지막으로 고른 대상이 여럿을 함께 치면 같은 효과의 다음 히트다.
            /// 그 밖에는 혼자 맞는다. 이벤트에 효과의 경계가 없어서 2 는 다시 고르는 효과 뒤에 온 전체 효과도 하나씩 보인다.
            /// </summary>
            private Selection SelectionOf(int? actorId, int targetId)
            {
                if (!actorId.HasValue) return Alone(targetId);

                _latest.TryGetValue(actorId.Value, out var latest);
                _action.TryGetValue(actorId.Value, out var action);
                if (latest != null && latest.Ids.Contains(targetId) && !latest.Hit.Contains(targetId)) return latest;
                if (latest != null && latest.Repicks) return Alone(targetId);

                if (action != null && action != latest && (action.Repicks || action.Ids.Contains(targetId)))
                {
                    if (action.Repicks) return Alone(targetId);
                    if (action.HitsTogether)
                    {
                        _latest[actorId.Value] = action;
                        return action.Hit.Contains(targetId) ? Restart(action) : action;
                    }
                }

                if (latest != null && latest.HitsTogether && latest.Ids.Contains(targetId)) return Restart(latest);
                return Alone(targetId);
            }

            private static Selection Alone(int targetId) => new Selection(new[] { targetId }, false);

            private static Selection Restart(Selection selection)
            {
                selection.Hit.Clear();
                return selection;
            }

            /// <summary>고른 대상. Hit 은 이 대상에서 이미 맞은 유닛이다.</summary>
            private sealed class Selection
            {
                public Selection(IReadOnlyList<int> ids, bool repicks)
                {
                    Ids = ids;
                    Repicks = repicks;
                    HitsTogether = !repicks && ids.Count > 1;
                }

                public IReadOnlyList<int> Ids { get; }
                /// <summary>히트마다 다시 고른다(무작위, 최저 HP).</summary>
                public bool Repicks { get; }
                /// <summary>한 히트에 여럿을 함께 친다. 히트마다 다시 고르는 대상은 한 번에 하나다.</summary>
                public bool HitsTogether { get; }
                public HashSet<int> Hit { get; } = new HashSet<int>();
            }
        }
    }
}
