using System;

namespace DungeonGO2.Battle
{
    /// <summary>피해 계산의 공통 값.</summary>
    public sealed class DamageConfig
    {
        public DamageConfig(StatNumber defenseConstant, int minDamage, StatNumber variancePercent)
        {
            if (defenseConstant.Tenths <= 0) throw new ArgumentException("defenseConstant must be greater than 0");
            if (minDamage < 1) throw new ArgumentException("minDamage must be 1 or more");
            if (variancePercent.Tenths < 0 || variancePercent.Tenths > 1000)
            {
                throw new ArgumentException("variancePercent must be between 0 and 100");
            }

            DefenseConstant = defenseConstant.InRange();
            MinDamage = minDamage;
            VariancePercent = variancePercent;
        }

        /// <summary>Def 가 이 값과 같으면 피해가 절반이다.</summary>
        public StatNumber DefenseConstant { get; }
        /// <summary>명중한 피해의 하한.</summary>
        public int MinDamage { get; }
        /// <summary>편차의 폭. 5 면 -5% 에서 +5% 까지다.</summary>
        public StatNumber VariancePercent { get; }
    }
}
