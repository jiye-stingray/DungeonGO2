using System.Collections.Generic;

namespace DungeonGO2.Battle
{
    /// <summary>06·07·12 기획이 채우기 전까지 쓰는 규칙.</summary>
    public sealed class TemporaryBattleRules : IBattleRules
    {
        public bool CanAct(BattleSimulation battle, BattleUnit unit) => true;

        public bool TryGetPattern(BattleSimulation battle, BattleUnit unit, out SkillInstance skill)
        {
            skill = null;
            return false;
        }

        public IReadOnlyList<BattleUnit> FilterTargets(BattleSimulation battle, BattleUnit actor,
            IReadOnlyList<BattleUnit> candidates) => candidates;

        public void ResolveAction(BattleSimulation battle, BattleUnit actor, SkillInstance skill, TargetSelection targets)
        {
            if (skill?.Def.Effect == EffectType.Heal) return;

            foreach (var target in targets.NextHit())
            {
                battle.DealDamage(new DamageRequest(actor, target, skill == null ? DamageKind.Basic : DamageKind.Skill)
                {
                    CoefPercent = skill?.Def.CoefPercent ?? 100,
                    Skill = skill
                });
            }
        }
    }
}
