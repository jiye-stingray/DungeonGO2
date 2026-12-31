using System;
using System.Collections.Generic;
using System.Numerics;

namespace DungeonGO2.Battle
{
    /// <summary>
    /// 피해 하나의 수를 모두 낸다. 유닛은 바꾸지 않는다.
    /// 난수는 명중, 치명타, 편차 순서로 하나씩 뽑는다. 확률이 0 이나 100 이어도 뽑고, 종류나 옵션이 생략하는 단계는 뽑지 않는다.
    /// </summary>
    internal sealed class DamageCalculator
    {
        private readonly DamageConfig _config;
        private readonly BattleRandom _random;

        public DamageCalculator(DamageConfig config, BattleRandom random)
        {
            _config = config;
            _random = random;
        }

        public DamageResult Calculate(DamageRequest request)
        {
            var attacker = request.Attacker.Stats;
            var target = request.Target.Stats;
            var layers = new Dictionary<DamageLayer, StatNumber>();
            var result = new DamageResult(request, layers);

            // Dot 와 True 는 명중, 치명타, 방어, 공격 측 피해, 편차를 거치지 않는다.
            var isAttack = request.Kind == DamageKind.Basic || request.Kind == DamageKind.Skill;
            if (isAttack && !request.Unavoidable && !Succeeds(attacker[StatType.Accuracy].Tenths - target[StatType.Dodge].Tenths))
            {
                result.IsMiss = true;
                return result;
            }

            result.IsCrit = isAttack && Succeeds(attacker[StatType.CritRate].Tenths);

            var damage = request.FlatDamage.HasValue
                ? new Fraction(request.FlatDamage.Value, 1)
                : new Fraction(attacker[StatType.Atk].Whole, 1) * Percent(request.CoefPercent.Tenths);
            result.BaseDamage = damage.CutToTenths();

            void Apply(DamageLayer layer, Fraction factor)
            {
                damage *= factor;
                layers.Add(layer, factor.RoundToPercent());
            }

            if (isAttack) Apply(DamageLayer.Defense, Defense(target[StatType.Def], request.IgnoreDefensePercent));
            result.AfterDefense = damage.CutToTenths();

            if (isAttack)
            {
                var kindDamage = attacker[request.Kind == DamageKind.Skill ? StatType.SkillDmg : StatType.BasicDmg];
                Apply(DamageLayer.Attacker, Percent(1000 + attacker[StatType.DmgDealt].Tenths + kindDamage.Tenths));
            }

            if (request.Kind != DamageKind.True) Apply(DamageLayer.Target, Percent(1000 + target[StatType.DmgTaken].Tenths));
            result.AfterBonus = damage.CutToTenths();

            if (isAttack) Apply(DamageLayer.Crit, Percent(result.IsCrit ? attacker[StatType.CritDmg].Tenths : 1000));
            result.AfterCrit = damage.CutToTenths();

            if (isAttack)
            {
                var width = (int)_config.VariancePercent.Tenths;
                Apply(DamageLayer.Variance, Percent(1000 + _random.Range(-width, width)));
            }

            result.FinalDamage = Math.Max(_config.MinDamage, damage.CutToInt());
            result.ShieldAbsorbed = request.PiercesShield ? 0 : Math.Min(request.Target.Shield, result.FinalDamage);
            result.HpDamage = result.FinalDamage - result.ShieldAbsorbed;
            result.TargetHpAfter = Math.Max(0, request.Target.CurrentHp - result.HpDamage);
            return result;
        }

        /// <summary>0.1% 단위의 확률로 성공하는가.</summary>
        private bool Succeeds(long chanceTenths) => _random.Range(0, 999) < chanceTenths;

        /// <summary>K / (K + Def × (1 - 무시 비율)).</summary>
        private Fraction Defense(StatNumber def, StatNumber ignorePercent)
        {
            var constant = new BigInteger(_config.DefenseConstant.Tenths) * 1000;
            return new Fraction(constant, constant + new BigInteger(def.Tenths) * (1000 - ignorePercent.Tenths));
        }

        /// <summary>0.1% 단위의 배율. 0 아래로는 내려가지 않는다.</summary>
        private static Fraction Percent(long tenths) => new Fraction(Math.Max(0, tenths), 1000);

        /// <summary>0 이상의 정확한 분수.</summary>
        private readonly struct Fraction
        {
            private readonly BigInteger _numerator;
            private readonly BigInteger _denominator;

            public Fraction(BigInteger numerator, BigInteger denominator)
            {
                _numerator = numerator;
                _denominator = denominator;
            }

            public static Fraction operator *(Fraction a, Fraction b)
            {
                return new Fraction(a._numerator * b._numerator, a._denominator * b._denominator);
            }

            public int CutToInt() => (int)BigInteger.Min(int.MaxValue, _numerator / _denominator);

            public StatNumber CutToTenths() => Tenths(_numerator * 10 / _denominator);

            public StatNumber RoundToPercent() => Tenths((_numerator * 2000 + _denominator) / (_denominator * 2));

            private static StatNumber Tenths(BigInteger tenths) => StatNumber.FromTenths((long)BigInteger.Min(StatNumber.MaxTenths, tenths));
        }
    }
}
