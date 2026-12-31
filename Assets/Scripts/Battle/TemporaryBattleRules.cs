using System;
using System.Collections.Generic;

namespace DungeonGO2.Battle
{
    /// <summary>05·06·07 기획이 채우기 전까지 쓰는 규칙.</summary>
    public sealed class TemporaryBattleRules : IBattleRules
    {
        private readonly int _spread;

        public TemporaryBattleRules(int temporaryDamageSpreadPercent)
        {
            if (temporaryDamageSpreadPercent < 0 || temporaryDamageSpreadPercent > 100)
            {
                throw new ArgumentException("temporaryDamageSpreadPercent must be between 0 and 100");
            }

            _spread = temporaryDamageSpreadPercent;
        }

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

            var coefPercent = skill?.Def.CoefPercent ?? 100;
            foreach (var target in targets.NextHit())
            {
                if (battle.State.Result != Result.None || !target.IsAlive) continue;

                var roll = battle.Roll(-_spread, _spread);
                var damage = Math.Max(1L, (long)actor.Stats[StatType.Atk].Whole * coefPercent * (100 + roll) / 10000);
                battle.ApplyDamage(target, (int)Math.Min(int.MaxValue, damage), actor);
            }
        }
    }
}
