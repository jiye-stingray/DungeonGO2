using System;
using System.Collections.Generic;
using System.Linq;

namespace DungeonGO2.Battle
{
    /// <summary>02·03·05·07 기획이 채우기 전까지 쓰는 규칙.</summary>
    public class TemporaryBattleRules : IBattleRules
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

        public virtual void GainEnergy(BattleSimulation battle, BattleUnit unit) { }

        public virtual bool CanAct(BattleSimulation battle, BattleUnit unit) => true;

        public virtual ActionType ChooseAction(BattleSimulation battle, BattleUnit unit) => ActionType.BasicAttack;

        public virtual IReadOnlyList<BattleUnit> SelectTargets(BattleSimulation battle, BattleUnit actor, ActionType action)
        {
            var opponents = battle.State.Units.Where(unit => unit.Side != actor.Side && unit.IsAlive);
            return opponents.OrderBy(unit => unit.SlotIndex).Take(1).ToArray();
        }

        public virtual void ResolveAction(BattleSimulation battle, BattleUnit actor, ActionType action, IReadOnlyList<BattleUnit> targets)
        {
            foreach (var target in targets)
            {
                if (battle.State.Result != Result.None || !target.IsAlive) continue;

                var roll = battle.Random.Range(-_spread, _spread);
                var damage = Math.Max(1L, (long)actor.Stats.Atk * (100 + roll) / 100);
                battle.ApplyDamage(target, (int)Math.Min(int.MaxValue, damage), actor);
            }
        }
    }
}
