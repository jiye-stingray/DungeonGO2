using System.Collections.Generic;

namespace DungeonGO2.Battle
{
    public sealed class BattleState
    {
        internal readonly List<BattleUnit> UnitList = new List<BattleUnit>();
        internal readonly List<BattleCompanion> CompanionList = new List<BattleCompanion>();
        internal readonly List<BattleEvent> EventList = new List<BattleEvent>();

        internal BattleState() { }

        public string BattleId { get; internal set; }
        public int Seed { get; internal set; }
        public int MaxRounds { get; internal set; }
        /// <summary>인덱스가 곧 unitId 다.</summary>
        public IReadOnlyList<BattleUnit> Units => UnitList;
        public IReadOnlyList<BattleCompanion> Companions => CompanionList;
        public int Round { get; internal set; }
        public IReadOnlyList<int> TurnQueue { get; internal set; } = new int[0];
        public int TurnIndex { get; internal set; }
        public Phase Phase { get; internal set; }
        public Result Result { get; internal set; }
        public EndReason EndReason { get; internal set; }
        public int Speed { get; internal set; }
        public bool AutoBattle { get; internal set; }
        public IReadOnlyList<BattleEvent> Events => EventList;
    }
}
