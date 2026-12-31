using System.Collections.Generic;

namespace DungeonGO2.Battle
{
    /// <summary>플레이어의 포커스. UnitId 는 생존 적이 없으면 null 이다.</summary>
    public readonly struct FocusState
    {
        internal FocusState(int? unitId, FocusSource setBy)
        {
            UnitId = unitId;
            SetBy = setBy;
        }

        public int? UnitId { get; }
        public FocusSource SetBy { get; }
    }

    public sealed class BattleState
    {
        internal readonly List<BattleUnit> UnitList = new List<BattleUnit>();
        internal readonly List<BattleCompanion> CompanionList = new List<BattleCompanion>();
        internal readonly List<BattleEvent> EventList = new List<BattleEvent>();

        internal BattleState()
        {
            Units = new ReadOnlyListView<BattleUnit>(UnitList);
            Companions = new ReadOnlyListView<BattleCompanion>(CompanionList);
            Events = new ReadOnlyListView<BattleEvent>(EventList);
        }

        public string BattleId { get; internal set; }
        public int Seed { get; internal set; }
        public int MaxRounds { get; internal set; }
        /// <summary>인덱스가 곧 unitId 다.</summary>
        public IReadOnlyList<BattleUnit> Units { get; }
        public IReadOnlyList<BattleCompanion> Companions { get; }
        public SkillSlots Slots { get; internal set; }
        public FocusState Focus { get; internal set; }
        public int Round { get; internal set; }
        public IReadOnlyList<int> TurnQueue { get; internal set; } = new int[0].ToReadOnlyView();
        public int TurnIndex { get; internal set; }
        public Phase Phase { get; internal set; }
        public Result Result { get; internal set; }
        public EndReason EndReason { get; internal set; }
        public int Speed { get; internal set; }
        public bool AutoBattle { get; internal set; }
        public IReadOnlyList<BattleEvent> Events { get; }
    }
}
