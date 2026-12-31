using System.Collections.Generic;

namespace DungeonGO2.Battle
{
    public interface IBattleRules
    {
        bool CanAct(BattleSimulation battle, BattleUnit unit);

        /// <summary>대상을 고르기만 한다. skill 이 null 이면 일반 공격이다.</summary>
        IReadOnlyList<BattleUnit> SelectTargets(BattleSimulation battle, BattleUnit actor, SkillInstance skill);

        /// <summary>판정·피격 단계 전체.</summary>
        void ResolveAction(BattleSimulation battle, BattleUnit actor, SkillInstance skill, IReadOnlyList<BattleUnit> targets);
    }
}
