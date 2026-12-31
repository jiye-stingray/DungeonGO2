namespace DungeonGO2.Battle.Playback
{
    /// <summary>재생이 보여 주는 유닛 하나의 한 순간. 전투 규칙의 유닛에서 읽기만 한다.</summary>
    public sealed class UnitSnapshot
    {
        public UnitSnapshot(int unitId, Side side, UnitType unitType, string sourceId, int slotIndex, int maxHp, int hp, int shield, bool isAlive)
        {
            UnitId = unitId;
            Side = side;
            UnitType = unitType;
            SourceId = sourceId;
            SlotIndex = slotIndex;
            MaxHp = maxHp;
            Hp = hp;
            Shield = shield;
            IsAlive = isAlive;
        }

        public int UnitId { get; }
        public Side Side { get; }
        public UnitType UnitType { get; }
        public string SourceId { get; }
        public int SlotIndex { get; }
        public int MaxHp { get; }
        public int Hp { get; }
        public int Shield { get; }
        public bool IsAlive { get; }

        public static UnitSnapshot Of(BattleUnit unit)
        {
            return new UnitSnapshot(unit.UnitId, unit.Side, unit.UnitType, unit.SourceId, unit.SlotIndex, unit.MaxHp, unit.CurrentHp, unit.Shield, unit.IsAlive);
        }

        public UnitSnapshot With(int hp, int shield, bool isAlive)
        {
            return new UnitSnapshot(UnitId, Side, UnitType, SourceId, SlotIndex, MaxHp, hp, shield, isAlive);
        }

        public bool SameState(UnitSnapshot other)
        {
            return other != null && UnitId == other.UnitId && Hp == other.Hp && Shield == other.Shield && IsAlive == other.IsAlive;
        }

        public override string ToString() => $"unit {UnitId} hp={Hp} shield={Shield} alive={IsAlive}";
    }
}
