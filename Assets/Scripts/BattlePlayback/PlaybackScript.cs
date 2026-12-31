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
            if (speedOptions == null || speedOptions.Count == 0 || !speedOptions.Contains(speed)) throw new ArgumentException("speed is not in speedOptions");

            var builder = new Builder(start);
            foreach (var e in events) builder.Add(e);
            builder.Flush();

            return new PlaybackScript(start.ToArray(), final.ToArray(), builder.Groups, builder.Skipped, result, speedOptions.ToArray(), speed);
        }

        private sealed class Builder
        {
            private readonly Dictionary<int, UnitSnapshot> _units;
            private readonly List<PlaybackCue> _strike = new List<PlaybackCue>();
            private readonly List<PlaybackCue> _deaths = new List<PlaybackCue>();
            private readonly HashSet<int> _brokenShields = new HashSet<int>();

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
                        Flush();
                        Single(PlaybackCue.RoundStart(e.Seq, ((RoundStartedPayload)e.Payload).Round));
                        break;
                    case EventType.TurnStarted:
                        Flush();
                        Single(PlaybackCue.TurnStart(e.Seq, e.ActorId.Value));
                        break;
                    case EventType.TargetsResolved:
                        Flush();
                        AddLunge(e);
                        break;
                    case EventType.ShieldBroken:
                        _brokenShields.Add(e.TargetId.Value);
                        break;
                    case EventType.Damaged:
                        AddHit(e, (DamageResult)e.Payload);
                        break;
                    case EventType.Miss:
                        StartHit(e.TargetId.Value);
                        _strike.Add(PlaybackCue.Miss(e.Seq, e.TargetId.Value));
                        break;
                    case EventType.UnitDied:
                        _deaths.Add(PlaybackCue.Death(e.Seq, e.TargetId.Value));
                        Set(e.TargetId.Value, unit => unit.With(unit.Hp, unit.Shield, false));
                        break;
                    case EventType.StatChanged:
                        AddHpSet(e, (StatChangedPayload)e.Payload);
                        break;
                    case EventType.BattleEnded:
                        Flush();
                        Single(PlaybackCue.BattleEnd(e.Seq, ((BattleEndedPayload)e.Payload).Result));
                        break;
                    case EventType.ActionChosen:
                    case EventType.EnergyChanged:
                    case EventType.FocusChanged:
                        // 화면이 보여 줄 동작이 없다. 에너지와 포커스는 HUD 가 맡는다.
                        break;
                    default:
                        Skipped.Add(new SkippedEvent(e.Seq, e.Type.ToString()));
                        break;
                }
            }

            /// <summary>모아 둔 피격과 그 뒤의 사망을 묶음으로 내보낸다.</summary>
            public void Flush()
            {
                if (_strike.Count > 0) Groups.Add(new PlaybackGroup(_strike.ToArray()));
                if (_deaths.Count > 0) Groups.Add(new PlaybackGroup(_deaths.ToArray()));
                _strike.Clear();
                _deaths.Clear();
                _brokenShields.Clear();
            }

            private void Single(PlaybackCue cue) => Groups.Add(new PlaybackGroup(new[] { cue }));

            /// <summary>상대 진영을 칠 때만 돌진한다. 자기와 아군에게 거는 것은 제자리에서 한다.</summary>
            private void AddLunge(BattleEvent e)
            {
                if (!e.ActorId.HasValue || !_units.TryGetValue(e.ActorId.Value, out var actor)) return;

                var resolved = ((TargetsResolvedPayload)e.Payload).ResolvedIds;
                var opponents = resolved.Where(id => _units.TryGetValue(id, out var unit) && unit.Side != actor.Side).ToArray();
                if (opponents.Length > 0) Single(PlaybackCue.Lunge(e.Seq, actor.UnitId, opponents));
            }

            /// <summary>같은 유닛을 한 묶음 안에서 두 번 맞히면 다음 묶음으로 넘긴다. 여러 번 때리는 스킬이 한 번에 겹치지 않는다.</summary>
            private void StartHit(int targetId)
            {
                if (_strike.Any(cue => cue.UnitId == targetId && (cue.Kind == CueKind.Hit || cue.Kind == CueKind.Miss))) Flush();
            }

            private void AddHit(BattleEvent e, DamageResult damage)
            {
                var targetId = e.TargetId.Value;
                var broke = _brokenShields.Remove(targetId);
                StartHit(targetId);

                var target = _units[targetId];
                var shieldAfter = Math.Max(0, target.Shield - damage.ShieldAbsorbed);
                if (broke) _strike.Add(PlaybackCue.ShieldBreak(e.Seq, targetId));
                _strike.Add(PlaybackCue.Hit(e.Seq, targetId, damage, shieldAfter));
                _units[targetId] = target.With(damage.TargetHpAfter, shieldAfter, target.IsAlive);
            }

            private void AddHpSet(BattleEvent e, StatChangedPayload stat)
            {
                if (!stat.Hp.HasValue || !e.TargetId.HasValue) return;

                var target = _units[e.TargetId.Value];
                if (target.Hp == stat.Hp.Value) return;
                Flush();
                Single(PlaybackCue.HpSet(e.Seq, target.UnitId, stat.Hp.Value));
                _units[target.UnitId] = target.With(stat.Hp.Value, target.Shield, target.IsAlive);
            }

            private void Set(int unitId, Func<UnitSnapshot, UnitSnapshot> change) => _units[unitId] = change(_units[unitId]);
        }
    }
}
