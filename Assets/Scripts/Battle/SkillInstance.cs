using System;

namespace DungeonGO2.Battle
{
    /// <summary>유닛에게 주는 스킬 하나. 펫의 스킬은 CompanionSetup 에 적는다.</summary>
    public sealed class SkillSetup
    {
        public SkillSetup(SkillDef def, SkillSource source)
        {
            Def = def ?? throw new ArgumentException("skills has a null value");
            if (!Enum.IsDefined(typeof(SkillSource), source)) throw new ArgumentException("skill source is unknown");
            Source = source;
        }

        /// <summary>펫이 주인에게 주는 스킬.</summary>
        internal SkillSetup(SkillDef def, int companionId) : this(def, SkillSource.Pet)
        {
            CompanionId = companionId;
        }

        public SkillDef Def { get; }
        public SkillSource Source { get; }
        internal int? CompanionId { get; }
    }

    /// <summary>전투 안의 스킬 하나.</summary>
    public sealed class SkillInstance
    {
        internal SkillInstance(int instanceId, int ownerUnitId, SkillSetup setup, int? slotIndex)
        {
            InstanceId = instanceId;
            OwnerUnitId = ownerUnitId;
            Def = setup.Def;
            Source = setup.Source;
            SourceRef = setup.CompanionId.HasValue
                ? new SourceRef(SourceKind.Companion, setup.CompanionId.Value)
                : new SourceRef(SourceKind.Unit, ownerUnitId);
            SlotIndex = slotIndex;
        }

        public int InstanceId { get; }
        /// <summary>스탯을 읽고 Self 가 가리키는 유닛.</summary>
        public int OwnerUnitId { get; }
        public SkillDef Def { get; }
        public SkillSource Source { get; }
        /// <summary>연출상 발동 주체. 펫의 스킬은 동반자, 나머지는 주인이다.</summary>
        public SourceRef SourceRef { get; }
        /// <summary>플레이어의 능동 스킬이 놓인 슬롯. 나머지는 null 이다.</summary>
        public int? SlotIndex { get; }
        /// <summary>런 중에 바꿀 수 없다.</summary>
        public bool Locked => Source == SkillSource.Character || Source == SkillSource.Weapon;
        public int Level => 1;
        /// <summary>지금 유닛 턴에 발동한 횟수.</summary>
        public int TriggersThisTurn { get; internal set; }
        /// <summary>OnHpBelow 의 임계치 아래로 이미 내려갔다. 다시 발동할 기회가 없다.</summary>
        public bool HpBelowFired { get; internal set; }
    }
}
