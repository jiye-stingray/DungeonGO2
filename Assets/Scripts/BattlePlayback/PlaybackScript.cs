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
            /// <summary>유닛·스킬마다 마지막으로 상대를 고른 것이 히트마다 다시 고르는 대상(무작위, 최저 HP)인가.</summary>
            private readonly Dictionary<(int, int?), bool> _repicks = new Dictionary<(int, int?), bool>();
            /// <summary>유닛마다 TargetsResolved 가 속한 스킬. 행동을 고르거나 패시브가 발동하거나 그 스킬로 때리면 바뀐다.</summary>
            private readonly Dictionary<int, int?> _skillOf = new Dictionary<int, int?>();
            /// <summary>
            /// 행동을 골랐고 그 대상을 아직 고르지 않은 유닛의 스킬과 고른 대상. 같은 대상을 요청한 고름이 행동의 것이다.
            /// 그사이 발동한 패시브(공격 시)의 고름은 발동 바로 뒤의 것이거나 패시브만 쓰는 대상(때린 쪽, 행동의 대상)이라 가린다.
            /// </summary>
            private readonly Dictionary<int, (int?, IReadOnlyList<int>)> _choosing = new Dictionary<int, (int?, IReadOnlyList<int>)>();
            /// <summary>발동했고 아직 대상을 고르지 않은 패시브. 발동 바로 뒤의 고름은 그 패시브의 것이다.</summary>
            private readonly HashSet<(int, int?)> _freshPassives = new HashSet<(int, int?)>();
            private int? _strikeSkill;
            /// <summary>모으는 피격의 스킬과 마지막으로 맞힌 슬롯.</summary>
            private int _lastSlot;
            /// <summary>피격을 모으는 도중 다른 유닛이나 다른 스킬이 상대를 대상으로 잡은 것. 그 유닛이 그 스킬로 실제로 때릴 때 돌진으로 낸다. 다음 차례가 오면 버린다.</summary>
            private readonly Dictionary<(int, int?), PlaybackCue> _pendingLunges = new Dictionary<(int, int?), PlaybackCue>();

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
                        _pendingLunges.Clear();
                        Single(PlaybackCue.RoundStart(e.Seq, ((RoundStartedPayload)e.Payload).Round));
                        break;
                    case EventType.TurnStarted:
                        _pendingLunges.Clear();
                        _freshPassives.Clear();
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
                        StartHit(e, e.TargetId.Value);
                        if (_brokenShields.TryGetValue(e.TargetId.Value, out var brokenSeq))
                        {
                            _brokenShields.Remove(e.TargetId.Value);
                            Strike(PlaybackCue.ShieldBreak(brokenSeq, e.TargetId.Value));
                        }

                        Strike(PlaybackCue.Hit(e.Seq, e.TargetId.Value, damage, Math.Max(0, _units[e.TargetId.Value].Shield - damage.ShieldAbsorbed)));
                        break;
                    case EventType.Miss:
                        StartHit(e, e.TargetId.Value);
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
                        var chosen = (ActionChosenPayload)e.Payload;
                        _skillOf[e.ActorId.Value] = chosen.SkillInstanceId;
                        _choosing[e.ActorId.Value] = (chosen.SkillInstanceId, chosen.TargetIds);
                        break;
                    case EventType.PassiveTriggered:
                        // 보이는 동작은 없고 그 효과의 이벤트가 보인다. 뒤따르는 대상 고름은 이 패시브의 것이다.
                        if (e.ActorId.HasValue)
                        {
                            var passive = ((PassiveTriggeredPayload)e.Payload).SkillInstanceId;
                            _skillOf[e.ActorId.Value] = passive;
                            _freshPassives.Add((e.ActorId.Value, passive));
                        }

                        break;
                    case EventType.EnergyChanged:
                    case EventType.FocusChanged:
                        // 화면이 보여 줄 동작이 없다. 에너지와 포커스는 HUD 의 일이다.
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
                _strikeSkill = null;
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
            /// 다른 유닛이나 다른 스킬의 피격을 모으는 중이면(맞은 적이나 때린 쪽의 패시브) 그 유닛이 그 스킬로 실제로 때릴 때까지 미루고,
            /// 때리지 않고 끝나면 돌진하지 않는다. 같은 공격의 피격은 갈라지지 않는다.
            /// </summary>
            private void AddLunge(BattleEvent e)
            {
                if (!e.ActorId.HasValue || !_units.TryGetValue(e.ActorId.Value, out var actor)) return;

                var payload = (TargetsResolvedPayload)e.Payload;
                var opponents = payload.ResolvedIds.Where(id => _units.TryGetValue(id, out var unit) && unit.Side != actor.Side).ToArray();
                _skillOf.TryGetValue(actor.UnitId, out var current);
                var forPassive = _freshPassives.Remove((actor.UnitId, current)) || payload.TargetType == TargetType.ActionTarget || payload.TargetType == TargetType.Attacker;
                if (!forPassive && _choosing.TryGetValue(actor.UnitId, out var choosing) && choosing.Item2.SequenceEqual(payload.RequestedIds))
                {
                    _choosing.Remove(actor.UnitId);
                    _skillOf[actor.UnitId] = choosing.Item1;
                }

                if (opponents.Length == 0) return;

                _skillOf.TryGetValue(actor.UnitId, out var skillId);
                var key = (actor.UnitId, skillId);
                _repicks[key] = payload.TargetType == TargetType.RandomEnemy || payload.TargetType == TargetType.LowestHpEnemy;

                var lunge = PlaybackCue.Lunge(e.Seq, actor.UnitId, opponents);
                if (_strike.Count > 0 && (_strikeActor != actor.UnitId || _strikeSkill != skillId)) _pendingLunges[key] = lunge;
                else Single(lunge);
            }

            /// <summary>
            /// 같은 유닛이 같은 스킬로 슬롯 순서대로 잇달아 맞히는 피격을 한 묶음으로 모은다(전체 공격은 함께 맞는다).
            /// 때린 유닛이나 스킬이 바뀌거나, 같은 적이나 앞 슬롯을 맞히거나(여러 번 때리기, 스킬의 다음 효과),
            /// 그 유닛이 그 스킬로 마지막으로 고른 상대가 히트마다 다시 고르는 대상이면 다음 묶음으로 넘긴다. 미뤄 둔 돌진이 그 유닛의 것이면 먼저 낸다.
            /// </summary>
            private void StartHit(BattleEvent e, int targetId)
            {
                var actorId = e.ActorId;
                var skillId = ((DamageResult)e.Payload).SkillInstanceId;
                if (actorId.HasValue) _skillOf[actorId.Value] = skillId;
                if (actorId.HasValue && _pendingLunges.TryGetValue((actorId.Value, skillId), out var lunge))
                {
                    _pendingLunges.Remove((actorId.Value, skillId));
                    Single(lunge);
                }

                KeepOrder(targetId);

                var slot = _units[targetId].SlotIndex;
                var repicks = actorId.HasValue && _repicks.TryGetValue((actorId.Value, skillId), out var picked) && picked;
                var joins = _strike.Count > 0 && _strikeActor == actorId && _strikeSkill == skillId && slot > _lastSlot && !repicks;
                if (!joins) Flush();

                _strikeActor = actorId;
                _strikeSkill = skillId;
                _lastSlot = slot;
            }
        }
    }
}
