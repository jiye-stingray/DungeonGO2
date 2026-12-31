using System;

namespace DungeonGO2.Battle
{
    /// <summary>유닛에 붙은 상태 하나. 다시 걸리면 부여에서 온 값이 모두 새 부여의 것으로 바뀐다.</summary>
    public sealed class StatusInstance
    {
        internal StatusInstance(int instanceId, StatusDef def)
        {
            InstanceId = instanceId;
            Def = def;
        }

        public int InstanceId { get; }
        public StatusDef Def { get; }
        /// <summary>부여한 유닛. 먼저 죽었을 수 있다.</summary>
        public int SourceUnitId => Skill.OwnerUnitId;
        /// <summary>연출상 부여한 주체.</summary>
        public SourceRef SourceRef => Skill.SourceRef;
        public int Stacks { get; private set; }
        /// <summary>null 이면 전투가 끝날 때까지다.</summary>
        public int? RemainingTurns { get; internal set; }

        /// <summary>부여한 스킬.</summary>
        internal SkillInstance Skill { get; private set; }
        /// <summary>부여할 때 부여한 유닛의 공격력.</summary>
        internal int SnapshotAtk { get; private set; }
        /// <summary>부여한 유닛 턴의 번호.</summary>
        internal int AppliedTurn { get; private set; }
        /// <summary>시한 쉴드가 실제로 더한 양. 다른 상태는 0 이다.</summary>
        internal int ShieldGranted { get; private set; }

        /// <summary>지금 스택만큼의 보정. StatMod 가 아니면 null 이다.</summary>
        internal StatModifier Modifier => Def.StatModifier?.Stacked(Stacks, InstanceId);

        internal void Grant(SkillInstance skill, int atk, int stacks, int? durationTurns, int turn, int shieldGranted)
        {
            Skill = skill;
            SnapshotAtk = atk;
            Stacks = Math.Min(Def.MaxStacks, Stacks + stacks);
            RemainingTurns = durationTurns;
            AppliedTurn = turn;
            ShieldGranted = shieldGranted;
        }
    }
}
