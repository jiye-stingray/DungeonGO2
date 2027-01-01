using System;
using System.Collections.Generic;
using System.Linq;

namespace DungeonGO2.Battle.Playback
{
    /// <summary>
    /// 재생이 보여 준 이벤트까지만 HUD 값에 넣는다. 재생이 묶음을 시작할 때 그 묶음의 마지막 이벤트 번호까지 보이고,
    /// 토막이 끝나면 토막 끝에 찍어 둔 값으로 맞춘다(남은 턴 줄이기처럼 이벤트가 없는 변화도 여기서 들어온다).
    /// HUD 가 재생보다 앞질러 보이지 않는다.
    /// </summary>
    public sealed class HudTracker
    {
        private readonly IReadOnlyDictionary<string, StatusDef> _statusDefs;
        private readonly List<BattleEvent> _pending = new List<BattleEvent>();
        private HudFrame _partEnd;

        private int _round;
        private IReadOnlyList<int> _queue;
        private int? _actor;
        private int? _focus;
        private int?[] _energy;
        private int[] _maxEnergy;
        private List<HudStatus>[] _statuses;
        private IReadOnlyList<int> _actionTargets = new int[0];
        private Result _result;
        private EndReason _endReason;

        public HudTracker(HudFrame start, IReadOnlyDictionary<string, StatusDef> statusDefs)
        {
            _statusDefs = statusDefs ?? throw new ArgumentNullException(nameof(statusDefs));
            Set(start ?? throw new ArgumentNullException(nameof(start)));
        }

        /// <summary>지금 보이는 값.</summary>
        public HudFrame Current { get; private set; }

        /// <summary>마지막으로 반영한 이벤트 번호. 아직 없으면 -1 이다.</summary>
        public int ShownSeq { get; private set; } = -1;

        /// <summary>새 토막을 받는다. 앞 토막을 끝내지 않았으면 먼저 끝낸다.</summary>
        public void BeginPart(BattlePart part)
        {
            if (part == null) throw new ArgumentNullException(nameof(part));
            if (_partEnd != null) FinishPart();
            _pending.AddRange(part.Events);
            _partEnd = part.End;
        }

        /// <summary>번호가 seq 이하인 이벤트를 넣고, 새로 넣은 이벤트를 차례로 돌려준다.</summary>
        public IReadOnlyList<BattleEvent> ShowUpTo(int seq)
        {
            var shown = new List<BattleEvent>();
            while (_pending.Count > 0 && _pending[0].Seq <= seq)
            {
                var e = _pending[0];
                _pending.RemoveAt(0);
                Apply(e);
                shown.Add(e);
            }

            if (shown.Count > 0) Current = Snapshot();
            return ReadOnlyItems.Of(shown);
        }

        /// <summary>
        /// 내 입력을 기다리는 동안 탭으로 옮긴 마커를 바로 보인다. 재생할 것이 없는 사람의 입력이라 이벤트를 기다리지 않는다.
        /// 같은 FocusChanged 이벤트가 다음 토막에 실려 와도 값은 같다.
        /// </summary>
        public void ShowFocus(int unitId)
        {
            _focus = unitId;
            Current = Snapshot();
        }

        /// <summary>토막의 남은 이벤트를 모두 넣고 토막 끝의 값으로 맞춘다. 새로 넣은 이벤트를 돌려준다.</summary>
        public IReadOnlyList<BattleEvent> FinishPart()
        {
            var shown = ShowUpTo(int.MaxValue);
            if (_partEnd != null) Set(_partEnd);
            _partEnd = null;
            return shown;
        }

        /// <summary>모든 이벤트를 차례로 넣는다. 그 이벤트가 바꾸는 값만 바뀐다.</summary>
        private void Apply(BattleEvent e)
        {
            ShownSeq = e.Seq;
            switch (e.Type)
            {
                case EventType.RoundStarted:
                    var round = (RoundStartedPayload)e.Payload;
                    _round = round.Round;
                    _queue = round.Queue.ToArray();
                    _actor = null;
                    _actionTargets = new int[0];
                    break;
                case EventType.TurnStarted:
                    _actor = e.ActorId;
                    _actionTargets = new int[0];
                    break;
                case EventType.ActionChosen:
                    var action = (ActionChosenPayload)e.Payload;
                    if (e.ActorId.HasValue && action.EnergyAfter.HasValue) _energy[e.ActorId.Value] = action.EnergyAfter;
                    _actionTargets = action.TargetIds.ToArray();
                    break;
                case EventType.EnergyChanged:
                    if (e.TargetId.HasValue) _energy[e.TargetId.Value] = ((EnergyChangedPayload)e.Payload).Energy;
                    break;
                case EventType.StatChanged:
                    var stat = (StatChangedPayload)e.Payload;
                    if (stat.Stat == StatType.EnergyMax && e.TargetId.HasValue) _maxEnergy[e.TargetId.Value] = stat.After.Whole;
                    break;
                case EventType.FocusChanged:
                    _focus = ((FocusChangedPayload)e.Payload).ToUnitId;
                    break;
                case EventType.StatusApplied:
                    if (e.TargetId.HasValue) ApplyStatus(_statuses[e.TargetId.Value], (StatusAppliedPayload)e.Payload);
                    break;
                case EventType.StatusExpired:
                    if (e.TargetId.HasValue) RemoveStatus(_statuses[e.TargetId.Value], ((StatusExpiredPayload)e.Payload).InstanceId);
                    break;
                case EventType.StatusRemoved:
                    if (e.TargetId.HasValue) RemoveStatus(_statuses[e.TargetId.Value], ((StatusRemovedPayload)e.Payload).InstanceId);
                    break;
                case EventType.BattleEnded:
                    var ended = (BattleEndedPayload)e.Payload;
                    _result = ended.Result;
                    _endReason = ended.Reason;
                    _actionTargets = new int[0];
                    break;
            }
        }

        private void ApplyStatus(List<HudStatus> list, StatusAppliedPayload applied)
        {
            var at = list.FindIndex(status => status.InstanceId == applied.InstanceId);
            if (at >= 0)
            {
                list[at] = list[at].With(applied.Stacks, applied.RemainingTurns);
                return;
            }

            _statusDefs.TryGetValue(applied.DefId, out var def);
            list.Add(HudStatus.Of(applied.InstanceId, applied.DefId, applied.Stacks, applied.RemainingTurns, def));
        }

        private static void RemoveStatus(List<HudStatus> list, int instanceId) => list.RemoveAll(status => status.InstanceId == instanceId);

        private void Set(HudFrame frame)
        {
            _round = frame.Round;
            _queue = frame.TurnQueue.ToArray();
            _actor = frame.ActorId;
            _focus = frame.FocusId;
            _energy = frame.Units.Select(unit => unit.Energy).ToArray();
            _maxEnergy = frame.Units.Select(unit => unit.MaxEnergy).ToArray();
            _statuses = frame.Units.Select(unit => unit.Statuses.ToList()).ToArray();
            _actionTargets = frame.ActionTargets.ToArray();
            _result = frame.Result;
            _endReason = frame.EndReason;
            Current = Snapshot();
        }

        private HudFrame Snapshot()
        {
            var units = _energy.Select((energy, id) => new HudUnit(id, energy, _maxEnergy[id], _statuses[id]));
            return new HudFrame(_round, _queue, _actor, _focus, units, _actionTargets, _result, _endReason);
        }
    }
}
