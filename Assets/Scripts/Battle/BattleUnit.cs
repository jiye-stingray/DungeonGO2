namespace DungeonGO2.Battle
{
    public sealed class StatBlock
    {
        public int Hp { get; set; }
        public int Atk { get; set; }
        public int Spd { get; set; }
    }

    public sealed class BattleUnit
    {
        internal BattleUnit(int unitId, Side side, UnitType unitType, UnitSetup setup)
        {
            UnitId = unitId;
            Side = side;
            UnitType = unitType;
            SourceId = setup.SourceId;
            SlotIndex = setup.SlotIndex;
            Stats = new StatBlock { Hp = setup.Stats.Hp, Atk = setup.Stats.Atk, Spd = setup.Stats.Spd };
            CurrentHp = Stats.Hp;
            Energy = setup.Energy;
            IsAlive = true;
        }

        public int UnitId { get; }
        public Side Side { get; }
        public UnitType UnitType { get; }
        public string SourceId { get; }
        public int SlotIndex { get; }
        public StatBlock Stats { get; }
        public int CurrentHp { get; internal set; }
        public int Shield { get; internal set; }
        public int? Energy { get; set; }
        public bool IsAlive { get; internal set; }
    }
}
