using System;
using System.Collections.Generic;
using System.Linq;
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

            // Dot 와 True 는 명중, 치명타, 방어, 공격 측 피해, 편차를 거치지 않는다.
            var isAttack = request.Kind == DamageKind.Basic || request.Kind == DamageKind.Skill;
            if (isAttack && !request.Unavoidable && !Succeeds(attacker[StatType.Accuracy].Tenths - target[StatType.Dodge].Tenths))
            {
                return new DamageResult(request);
            }

            // 조건부 피해는 히트마다 판정 직전의 대상 상태를 본다.
            // 조건부 피해가 없는 히트는 목록을 만들지 않는다.
            List<ConditionalBonus> bonuses = null;
            if (isAttack)
            {
                var skills = request.Attacker.Skills;
                for (var i = 0; i < skills.Count; i++)
                {
                    if (skills[i].Def.ConditionalDamage?.Applies(request.Kind, request.Target) == true) (bonuses = bonuses ?? new List<ConditionalBonus>()).Add(new ConditionalBonus(skills[i]));
                }
            }

            var isCrit = isAttack && Succeeds(attacker[StatType.CritRate].Tenths);

            var layers = new Dictionary<DamageLayer, StatNumber>();
            var damage = request.FlatDamage.HasValue
                ? new Fraction(request.FlatDamage.Value, 1)
                : new Fraction(request.SnapshotAtk ?? attacker[StatType.Atk].Whole, 1) * Fraction.Percent(request.CoefPercent.Tenths);
            var baseDamage = damage.CutToTenths();

            void Apply(DamageLayer layer, Fraction factor)
            {
                damage *= factor;
                layers.Add(layer, factor.RoundToPercent());
            }

            if (isAttack) Apply(DamageLayer.Defense, Defense(target[StatType.Def], request.IgnoreDefensePercent));
            var afterDefense = damage.CutToTenths();

            if (isAttack)
            {
                var kindDamage = attacker[request.Kind == DamageKind.Skill ? StatType.SkillDmg : StatType.BasicDmg];
                var conditional = bonuses?.Sum(bonus => bonus.BonusPercent.Tenths) ?? 0;
                Apply(DamageLayer.Attacker, Fraction.Percent(1000 + attacker[StatType.DmgDealt].Tenths + kindDamage.Tenths + conditional));
            }

            if (request.Kind != DamageKind.True) Apply(DamageLayer.Target, Fraction.Percent(1000 + target[StatType.DmgTaken].Tenths));
            var afterBonus = damage.CutToTenths();

            if (isAttack) Apply(DamageLayer.Crit, Fraction.Percent(isCrit ? attacker[StatType.CritDmg].Tenths : 1000));
            var afterCrit = damage.CutToTenths();

            if (isAttack)
            {
                var width = (int)_config.VariancePercent.Tenths;
                Apply(DamageLayer.Variance, Fraction.Percent(1000 + _random.Range(-width, width)));
            }

            var finalDamage = Math.Max(_config.MinDamage, damage.CutToInt());
            return new DamageResult(request, isCrit, baseDamage, afterDefense, afterBonus, afterCrit, finalDamage, layers, bonuses);
        }

        /// <summary>0.1% 단위의 확률로 성공하는가.</summary>
        private bool Succeeds(long chanceTenths) => _random.Range(0, 999) < chanceTenths;

        /// <summary>K / (K + Def × (1 - 무시 비율)).</summary>
        private Fraction Defense(StatNumber def, StatNumber ignorePercent)
        {
            var constant = new BigInteger(_config.DefenseConstant.Tenths) * 1000;
            return new Fraction(constant, constant + new BigInteger(def.Tenths) * (1000 - ignorePercent.Tenths));
        }
    }
}
