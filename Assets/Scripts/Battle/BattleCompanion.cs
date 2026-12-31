using System.Collections.Generic;

namespace DungeonGO2.Battle
{
    /// <summary>전투 장면의 펫. 유닛이 아니며 번호 공간이 따로다.</summary>
    public sealed class BattleCompanion
    {
        internal BattleCompanion(int companionId, int slot, string petId, int ownerUnitId, IReadOnlyList<int> skillInstanceIds)
        {
            CompanionId = companionId;
            Slot = slot;
            PetId = petId;
            OwnerUnitId = ownerUnitId;
            SkillInstanceIds = skillInstanceIds;
        }

        public int CompanionId { get; }
        public int Slot { get; }
        public string PetId { get; }
        public int OwnerUnitId { get; }
        /// <summary>이 펫이 주인에게 준 패시브.</summary>
        public IReadOnlyList<int> SkillInstanceIds { get; }
        public bool IsActive => true;
    }
}
