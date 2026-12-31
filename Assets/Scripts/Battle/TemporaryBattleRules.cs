using System.Collections.Generic;

namespace DungeonGO2.Battle
{
    /// <summary>보스 패턴(12)과 도발·은신(07)을 만들기 전까지 쓰는 규칙.</summary>
    public sealed class TemporaryBattleRules : IBattleRules
    {
        public bool TryGetPattern(BattleSimulation battle, BattleUnit unit, out SkillInstance skill)
        {
            skill = null;
            return false;
        }

        public IReadOnlyList<BattleUnit> FilterTargets(BattleSimulation battle, BattleUnit actor,
            IReadOnlyList<BattleUnit> candidates) => candidates;
    }
}
