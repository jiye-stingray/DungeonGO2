using System;

namespace DungeonGO2.Battle
{
    /// <summary>유닛에게 주는 스킬 하나. 펫의 스킬은 CompanionSetup 에 적는다.</summary>
    public sealed class SkillSetup
    {
        /// <summary>level 은 레벨표의 줄이다. 그 레벨의 값을 가진 정의로 싸운다.</summary>
        /// <param name="level">싸울 레벨. 주지 않으면 넘겨받은 정의의 레벨이다.</param>
        public SkillSetup(SkillDef def, SkillSource source, int? level = null)
        {
            if (def == null) throw new ArgumentException("skills has a null value");
            if (!Enum.IsDefined(typeof(SkillSource), source)) throw new ArgumentException("skill source is unknown");
            Def = level == null ? def : def.AtLevel(level.Value);
            Source = source;
        }

        /// <summary>펫이 주인에게 주는 스킬. 정의의 레벨을 그대로 쓴다.</summary>
        internal SkillSetup(SkillDef def, int companionId) : this(def, SkillSource.Pet)
        {
            CompanionId = companionId;
        }

        /// <summary>레벨표를 얹은 정의. 레벨은 Def.Level 이다.</summary>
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
        public int Level => Def.Level;
        /// <summary>지금 유닛 턴에 발동한 횟수.</summary>
        public int TriggersThisTurn { get; internal set; }
        /// <summary>이 판에서 행동으로 쓴 횟수. 손으로 고른 것도 센다. 에너지를 내고 행동이 확정될 때 오르고, 패시브와 펫 발동은 세지 않는다.</summary>
        public int UsesThisBattle { get; internal set; }
        /// <summary>OnHpBelow 의 임계치 아래로 이미 내려갔다. 다시 발동할 기회가 없다.</summary>
        public bool HpBelowFired { get; internal set; }
    }
}
