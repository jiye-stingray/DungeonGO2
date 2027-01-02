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
        /// <summary>전투의 결과. 끝나지 않은 토막(BuildPart)은 None 이다.</summary>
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
            if (result == Result.None) throw new ArgumentException("the battle has not ended");
            return BuildPart(start, events, final, result, speedOptions, speed);
        }

        /// <summary>
        /// 전투의 한 토막을 만든다. 직접 조작하는 전투는 한 번 나아갈 때마다 새로 남은 이벤트만 재생한다.
        /// start 는 토막 앞, final 은 토막 끝의 유닛이고, 전투가 아직 끝나지 않았으면 result 는 None 이다.
        /// </summary>
        public static PlaybackScript BuildPart(IReadOnlyList<UnitSnapshot> start, IEnumerable<BattleEvent> events, IReadOnlyList<UnitSnapshot> final,
            Result result, IReadOnlyList<int> speedOptions, int speed)
        {
            if (start == null) throw new ArgumentNullException(nameof(start));
            if (events == null) throw new ArgumentNullException(nameof(events));
            if (final == null) throw new ArgumentNullException(nameof(final));
            if (start.Count != final.Count) throw new ArgumentException("start and final have a different number of units");
            if (start.Where((unit, i) => unit.UnitId != i || final[i].UnitId != i).Any()) throw new ArgumentException("unit ids must be the indices");
            if (speedOptions == null || speedOptions.Count == 0 || speedOptions.Any(option => option <= 0)) throw new ArgumentException("speedOptions must be positive");
            if (!speedOptions.Contains(speed)) throw new ArgumentException("speed is not in speedOptions");

            var builder = new Builder(start);
            foreach (var e in events) builder.Add(e);
            builder.End();

            return new PlaybackScript(ReadOnlyItems.Of(start), ReadOnlyItems.Of(final), ReadOnlyItems.Of(builder.Groups), ReadOnlyItems.Of(builder.Skipped),
                result, ReadOnlyItems.Of(speedOptions), speed);
        }

        private sealed class Builder
        {
            private readonly Dictionary<int, UnitSnapshot> _units;
            private readonly List<PlaybackCue> _strike = new List<PlaybackCue>();
            /// <summary>피격 묶음 다음에 함께 보일 사망.</summary>
            private readonly List<PlaybackCue> _deaths = new List<PlaybackCue>();
            /// <summary>피격을 모으는 도중 나온 회복·쉴드·HP 보정과, 그 뒤에 죽은 그 유닛의 사망. 사망 묶음 뒤에 하나씩 혼자인 묶음으로 낸다.</summary>
            private readonly List<PlaybackCue> _later = new List<PlaybackCue>();
            /// <summary>깨진 쉴드의 주인과 그 ShieldBroken 의 번호. 바로 뒤에 오는 그 유닛의 피격과 함께 내보낸다.</summary>
            private readonly Dictionary<int, int> _brokenShields = new Dictionary<int, int>();
            /// <summary>모으는 피격의 발동, 효과, 히트. 발동 밖의 피격은 null 이라 혼자다.</summary>
            private HitAt? _strikeAt;
            /// <summary>발동, 효과, 고른 유닛마다 고른 것. 효과가 null 이면 스킬 전체의 대상이다. 상대가 없는 고름은 돌진이 null 이다.</summary>
            private readonly Dictionary<(int, int?, int), PlaybackCue> _aims = new Dictionary<(int, int?, int), PlaybackCue>();
            /// <summary>이미 돌진한 고름. 같은 대상을 쓰는 다음 효과나 히트는 다시 돌진하지 않는다.</summary>
            private readonly HashSet<(int, int?, int)> _lunged = new HashSet<(int, int?, int)>();
            /// <summary>펫이 이미 돌진한 발동.</summary>
            private readonly HashSet<int> _companionCasts = new HashSet<int>();
            /// <summary>아군만 고른 펫 돌진. 같은 발동이 상대를 고르면 버리고, 발동이 끝나면 고른 자리(묶음 번호)에 넣는다.</summary>
            private (int Activation, int At, PlaybackCue Cue)? _allyCast;

            public Builder(IReadOnlyList<UnitSnapshot> start)
            {
                _units = start.ToDictionary(unit => unit.UnitId);
            }

            public List<PlaybackGroup> Groups { get; } = new List<PlaybackGroup>();
            public List<SkippedEvent> Skipped { get; } = new List<SkippedEvent>();

            public void Add(BattleEvent e)
            {
                if (_allyCast.HasValue && e.Origin?.ActivationId != _allyCast.Value.Activation) PlaceAllyCast();
                switch (e.Type)
                {
                    case EventType.RoundStarted:
                        ForgetAims();
                        Single(PlaybackCue.RoundStart(e.Seq, ((RoundStartedPayload)e.Payload).Round));
                        break;
                    case EventType.TurnStarted:
                        ForgetAims();
                        Single(PlaybackCue.TurnStart(e.Seq, e.ActorId.Value));
                        break;
                    case EventType.TargetsResolved:
                        AddAim(e);
                        break;
                    case EventType.ShieldBroken:
                        _brokenShields[e.TargetId.Value] = e.Seq;
                        break;
                    case EventType.Damaged:
                        AddHit(e, (DamageResult)e.Payload);
                        break;
                    case EventType.StatusTicked:
                        AddHit(e, ((StatusTickedPayload)e.Payload).Damage);
                        break;
                    case EventType.Miss:
                        StartHit(e);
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
                        var shield = (ShieldChangedPayload)e.Payload;
                        LaterOrSingle(shield.Applied < 0 ? PlaybackCue.ShieldLoss(e.Seq, e.TargetId.Value, shield) : PlaybackCue.ShieldGain(e.Seq, e.TargetId.Value, shield));
                        break;
                    case EventType.BattleEnded:
                        Single(PlaybackCue.BattleEnd(e.Seq, ((BattleEndedPayload)e.Payload).Result));
                        break;
                    case EventType.ActionChosen:
                    case EventType.PassiveTriggered:
                        // 보이는 동작은 없고 그 발동의 이벤트가 보인다.
                    case EventType.EnergyChanged:
                    case EventType.FocusChanged:
                    case EventType.StatusApplied:
                    case EventType.StatusExpired:
                    case EventType.StatusRemoved:
                    case EventType.ActionSkipped:
                        // 에너지, 포커스, 상태 아이콘, 행동을 거른 표시는 HUD 의 일이다. 상태가 바꾼 HP·쉴드·스탯은 그 이벤트가 보인다.
                        break;
                    default:
                        Skipped.Add(new SkippedEvent(e.Seq, e.Type.ToString()));
                        break;
                }
            }

            /// <summary>마지막 이벤트 뒤. 미룬 펫 돌진과 모아 둔 것을 내보낸다.</summary>
            public void End()
            {
                PlaceAllyCast();
                Flush();
            }

            private void PlaceAllyCast()
            {
                if (!_allyCast.HasValue) return;
                var cast = _allyCast.Value;
                _allyCast = null;
                _companionCasts.Add(cast.Activation);
                Groups.Insert(cast.At, new PlaybackGroup(new[] { Applied(cast.Cue) }));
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
                _strikeAt = null;
            }

            /// <summary>
            /// 혼자인 묶음이 될 동작. 피격을 모으는 중이면 그 히트가 끝난 뒤로 미룬다.
            /// 전체 공격 도중 맞은 적의 패시브가 회복·쉴드·최대 HP 를 바꿔도 같은 히트의 피격은 함께 보인다. 값은 이벤트 순서대로 지금 넣는다.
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

            /// <summary>재생이 보는 유닛 값에 동작을 넣고 그 동작을 돌려준다.</summary>
            private PlaybackCue Applied(PlaybackCue cue)
            {
                if (cue.UnitId.HasValue) _units[cue.UnitId.Value] = _units[cue.UnitId.Value].After(cue);
                return cue;
            }

            private void AddHit(BattleEvent e, DamageResult damage)
            {
                var targetId = e.TargetId.Value;
                StartHit(e);
                if (_brokenShields.TryGetValue(targetId, out var brokenSeq))
                {
                    _brokenShields.Remove(targetId);
                    Strike(PlaybackCue.ShieldBreak(brokenSeq, targetId));
                }

                Strike(PlaybackCue.Hit(e.Seq, targetId, damage, Math.Max(0, _units[targetId].Shield - damage.ShieldAbsorbed)));
            }

            /// <summary>
            /// 같은 발동의 같은 효과, 같은 히트의 피격을 한 묶음으로 모은다(전체 공격은 함께 맞는다). 그 밖이면 다음 묶음으로 넘긴다.
            /// 피해 효과의 히트가 아닌 피격(지속 피해, 구독 콜백이 준 피해)은 히트 번호가 없어 하나씩 혼자다.
            /// 이 피격을 준 유닛이 이 피격이 쓰는 고름에 아직 돌진하지 않았으면 돌진을 먼저 낸다.
            /// 모으는 중에 미뤄 둔 이 대상의 동작은 이 피격 바로 앞에 같은 묶음으로 옮긴다. 재생도 같은 유닛의 값을 이벤트 순서대로 넣는다.
            /// </summary>
            private void StartHit(BattleEvent e)
            {
                var at = e.Origin?.Hit == null ? (HitAt?)null : new HitAt(e.Origin);
                if (e.Origin != null && e.ActorId.HasValue) Lunge(e.Origin, e.ActorId.Value);

                if (_strike.Count == 0 || !at.HasValue || !_strikeAt.Equals(at))
                {
                    Flush();
                    _strikeAt = at;
                    return;
                }

                var waiting = _later.Where(cue => cue.UnitId == e.TargetId).ToArray();
                _later.RemoveAll(cue => cue.UnitId == e.TargetId);
                _strike.AddRange(waiting);
            }

            /// <summary>
            /// 상대 진영을 고른 것을 그 고름을 쓰는 첫 피격까지 들고 있다. 자기와 아군만 고른 것은 제자리에서 한다.
            /// 펫의 스킬은 발동마다 그 펫이 한 번 돌진한다. 발동 안에서 상대를 고르면 그 고름에서 상대 쪽으로 나간다.
            /// 발동이 끝날 때까지 아군만 골랐으면(회복, 쉴드) 처음 고른 자리에 고른 아군 쪽 돌진을 넣는다. 효과 순서가 자기 버프 먼저여도 공격이 있으면 상대 쪽이다.
            /// 펫의 피격은 따로 돌진하지 않는다.
            /// 구독 콜백의 고름은 들지 않는다. 콜백의 피해에는 어느 고름의 것인지가 없어, 콜백의 피격은 돌진 없이 제자리에서 보인다.
            /// </summary>
            private void AddAim(BattleEvent e)
            {
                if (e.Origin == null || e.Origin.Kind == ActivationKind.Trigger || !e.ActorId.HasValue || !_units.TryGetValue(e.ActorId.Value, out var actor)) return;

                var payload = (TargetsResolvedPayload)e.Payload;
                var opponents = payload.ResolvedIds.Where(id => _units.TryGetValue(id, out var unit) && unit.Side != actor.Side).ToArray();
                var key = (e.Origin.ActivationId, e.Origin.Effect, actor.UnitId);
                _lunged.Remove(key);
                if (e.SourceRef?.Kind == SourceKind.Companion)
                {
                    _aims[key] = null;
                    if (_companionCasts.Contains(e.Origin.ActivationId)) return;
                    if (opponents.Length > 0)
                    {
                        _companionCasts.Add(e.Origin.ActivationId);
                        _allyCast = null;
                        Single(PlaybackCue.Lunge(e.Seq, actor.UnitId, opponents, e.SourceRef.Value.Id));
                    }
                    else if (!_allyCast.HasValue && payload.ResolvedIds.Count > 0)
                    {
                        Flush();
                        _allyCast = (e.Origin.ActivationId, Groups.Count, PlaybackCue.Lunge(e.Seq, actor.UnitId, payload.ResolvedIds.ToArray(), e.SourceRef.Value.Id));
                    }

                    return;
                }

                _aims[key] = opponents.Length == 0 ? null : PlaybackCue.Lunge(e.Seq, actor.UnitId, opponents);
            }

            /// <summary>
            /// 때린 유닛이 이 발동에서 고른 것 중, 효과가 따로 고른 것이 있으면 그것, 없으면 스킬 전체의 대상이 이 피격의 고름이다.
            /// 효과가 따로 고른 것에 상대가 없으면(아군을 때림) 돌진하지 않는다.
            /// </summary>
            private void Lunge(EventOrigin origin, int actorId)
            {
                var key = (origin.ActivationId, origin.Effect, actorId);
                if (!_aims.ContainsKey(key)) key = (origin.ActivationId, null, actorId);
                if (!_aims.TryGetValue(key, out var lunge) || lunge == null || !_lunged.Add(key)) return;

                Single(lunge);
            }

            private void ForgetAims()
            {
                _aims.Clear();
                _lunged.Clear();
                _companionCasts.Clear();
            }

            /// <summary>피해 효과의 히트 하나: 발동, 효과, 히트.</summary>
            private readonly struct HitAt : IEquatable<HitAt>
            {
                public HitAt(EventOrigin origin)
                {
                    ActivationId = origin.ActivationId;
                    Effect = origin.Effect;
                    Hit = origin.Hit;
                }

                public int ActivationId { get; }
                public int? Effect { get; }
                public int? Hit { get; }

                public bool Equals(HitAt other) => ActivationId == other.ActivationId && Effect == other.Effect && Hit == other.Hit;

                public override bool Equals(object obj) => obj is HitAt other && Equals(other);

                public override int GetHashCode() => (ActivationId, Effect, Hit).GetHashCode();
            }
        }
    }
}
