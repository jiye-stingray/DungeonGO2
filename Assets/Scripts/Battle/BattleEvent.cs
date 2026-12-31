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
        internal ActionChosenPayload(ActionType action, IReadOnlyList<int> targetIds)
        {
            Action = action;
            TargetIds = targetIds;
        }

        public ActionType Action { get; }
        public IReadOnlyList<int> TargetIds { get; }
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
