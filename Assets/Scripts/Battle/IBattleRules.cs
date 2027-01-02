using System.Collections.Generic;

namespace DungeonGO2.Battle
{
    public interface IBattleRules
    {
        /// <summary>
        /// 살아 있는 상대(슬롯 순) 중 대상이 될 수 있는 유닛을 고르기만 한다. 돌려준 순서와 겹침은 무시하고,
        /// 비어 있으면 후보를 그대로 쓴다.
        /// </summary>
        IReadOnlyList<BattleUnit> FilterTargets(BattleSimulation battle, BattleUnit actor, IReadOnlyList<BattleUnit> candidates);
    }
}
