using System.Collections.Generic;

namespace DungeonGO2.Battle
{
    /// <summary>연출상 발동 주체.</summary>
    public readonly struct SourceRef
    {
        public SourceRef(SourceKind kind, int id)
        {
            Kind = kind;
            Id = id;
        }

        public SourceKind Kind { get; }
        public int Id { get; }
    }

    public sealed class RoundStartedPayload
    {
        internal RoundStartedPayload(int round, IReadOnlyList<int> queue)
        {
            Round = round;
            Queue = queue;
        }

        public int Round { get; }
        public IReadOnlyList<int> Queue { get; }
    }

    public sealed class ActionChosenPayload
    {
        internal ActionChosenPayload(ActionType action, int? skillInstanceId, IReadOnlyList<int> targetIds,
            int? energyBefore, int? energyAfter, Chooser? chosenBy)
        {
            Action = action;
            SkillInstanceId = skillInstanceId;
            TargetIds = targetIds;
            EnergyBefore = energyBefore;
            EnergyAfter = energyAfter;
            ChosenBy = chosenBy;
        }

        public ActionType Action { get; }
        /// <summary>일반 공격이면 null.</summary>
        public int? SkillInstanceId { get; }
        public IReadOnlyList<int> TargetIds { get; }
        public int? EnergyBefore { get; }
        /// <summary>코스트를 뺀 뒤.</summary>
        public int? EnergyAfter { get; }
        /// <summary>에너지가 없는 유닛은 고르지 않으므로 null.</summary>
        public Chooser? ChosenBy { get; }
    }

    public sealed class TargetsResolvedPayload
    {
        internal TargetsResolvedPayload(TargetType targetType, TargetRule? rule, IReadOnlyList<int> requestedIds,
            IReadOnlyList<int> resolvedIds, bool fallbackApplied, bool filterApplied)
        {
            TargetType = targetType;
            Rule = rule;
            RequestedIds = requestedIds;
            ResolvedIds = resolvedIds;
            FallbackApplied = fallbackApplied;
            FilterApplied = filterApplied;
        }

        public TargetType TargetType { get; }
        /// <summary>1차 대상을 고른 규칙. SingleEnemy 가 아니면 null.</summary>
        public TargetRule? Rule { get; }
        /// <summary>타겟 지정 단계의 대상.</summary>
        public IReadOnlyList<int> RequestedIds { get; }
        /// <summary>판정 직전의 대상.</summary>
        public IReadOnlyList<int> ResolvedIds { get; }
        /// <summary>죽은 단일 대상을 다른 적으로 바꿨는가.</summary>
        public bool FallbackApplied { get; }
        /// <summary>
        /// 최종 대상을 고른 마지막 선택에서 필터 때문에 대상이 달라졌는가. RandomEnemy 는 후보가 줄었는가다.
        /// </summary>
        public bool FilterApplied { get; }
    }

    public sealed class FocusChangedPayload
    {
        internal FocusChangedPayload(int? fromUnitId, int? toUnitId, FocusSource reason)
        {
            FromUnitId = fromUnitId;
            ToUnitId = toUnitId;
            Reason = reason;
        }

        public int? FromUnitId { get; }
        public int? ToUnitId { get; }
        public FocusSource Reason { get; }
    }

    public sealed class DamagedPayload
    {
        internal DamagedPayload(int amount, int hp)
        {
            Amount = amount;
            Hp = hp;
        }

        public int Amount { get; }
        /// <summary>피해 뒤의 HP.</summary>
        public int Hp { get; }
    }

    public sealed class EnergyChangedPayload
    {
        internal EnergyChangedPayload(int amount, int energy)
        {
            Amount = amount;
            Energy = energy;
        }

        /// <summary>실제로 바뀐 양.</summary>
        public int Amount { get; }
        /// <summary>바뀐 뒤의 에너지.</summary>
        public int Energy { get; }
    }

    public sealed class StatChangedPayload
    {
        internal StatChangedPayload(StatType stat, StatNumber before, StatNumber after, int? hp)
        {
            Stat = stat;
            Before = before;
            After = after;
            Hp = hp;
        }

        public StatType Stat { get; }
        public StatNumber Before { get; }
        public StatNumber After { get; }
        /// <summary>Stat 이 Hp 일 때, 바뀐 최대치로 자른 뒤의 현재 HP.</summary>
        public int? Hp { get; }
    }

    public sealed class BattleEndedPayload
    {
        internal BattleEndedPayload(Result result, EndReason reason, int round)
        {
            Result = result;
            Reason = reason;
            Round = round;
        }

        public Result Result { get; }
        public EndReason Reason { get; }
        public int Round { get; }
    }

    public sealed class BattleEvent
    {
        internal BattleEvent(int seq, EventType type, int? actorId, int? targetId, SourceRef? sourceRef, object payload)
        {
            Seq = seq;
            Type = type;
            ActorId = actorId;
            TargetId = targetId;
            SourceRef = sourceRef
                ?? (actorId.HasValue ? new SourceRef(SourceKind.Unit, actorId.Value) : (SourceRef?)null);
            Payload = payload;
        }

        public int Seq { get; }
        public EventType Type { get; }
        public int? ActorId { get; }
        public int? TargetId { get; }
        public SourceRef? SourceRef { get; }
        public object Payload { get; }
    }
}
