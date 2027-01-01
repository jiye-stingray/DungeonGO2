using System.Collections.Generic;

namespace DungeonGO2.Battle
{
    /// <summary>도발·은신(07)을 만들기 전까지 쓰는 규칙. 후보를 그대로 둔다.</summary>
    public sealed class TemporaryBattleRules : IBattleRules
    {
        public IReadOnlyList<BattleUnit> FilterTargets(BattleSimulation battle, BattleUnit actor,
            IReadOnlyList<BattleUnit> candidates) => candidates;
    }
}
