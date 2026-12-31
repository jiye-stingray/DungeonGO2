namespace DungeonGO2.Battle
{
    /// <summary>전투 장면의 펫. 유닛이 아니며 번호 공간이 따로다.</summary>
    public sealed class BattleCompanion
    {
        internal BattleCompanion(int companionId, int slot, string petId)
        {
            CompanionId = companionId;
            Slot = slot;
            PetId = petId;
        }

        public int CompanionId { get; }
        public int Slot { get; }
        public string PetId { get; }
        public int OwnerUnitId => 0;
        public bool IsActive => true;
    }
}
