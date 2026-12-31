using System.Collections.Generic;

namespace DungeonGO2.Battle
{
    public interface IBattleRules
    {
        void GainEnergy(BattleSimulation battle, BattleUnit unit);

        bool CanAct(BattleSimulation battle, BattleUnit unit);

        ActionType ChooseAction(BattleSimulation battle, BattleUnit unit);

        IReadOnlyList<BattleUnit> SelectTargets(BattleSimulation battle, BattleUnit actor, ActionType action);

        /// <summary>판정·피격 단계 전체.</summary>
        void ResolveAction(BattleSimulation battle, BattleUnit actor, ActionType action, IReadOnlyList<BattleUnit> targets);
    }
}
