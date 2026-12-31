using System;
using System.Collections.Generic;

namespace DungeonGO2.Battle
{
    /// <summary>
    /// 일반 공격과 스킬의 효과를 차례로 실행한다. 바꾸는 일은 모두 BattleSimulation 의 창구에 맡긴다.
    /// 주인이 죽거나 전투가 끝나면 남은 히트와 효과를 멈춘다.
    /// </summary>
    internal sealed class SkillEffects
    {
        private readonly BattleSimulation _battle;

        public SkillEffects(BattleSimulation battle)
        {
            _battle = battle;
        }

        /// <summary>죽인 적의 수를 준다.</summary>
        public int BasicAttack(BattleUnit unit, TargetSelection targets)
        {
            _battle.BeginEffect(0);
            var kills = Hit(unit, targets, 1, target => new DamageRequest(unit, target, DamageKind.Basic));
            _battle.EndEffect();
            return kills;
        }

        /// <summary>
        /// 스킬의 효과가 직접 죽인 적의 수를 준다. targets 는 스킬이 이미 고른 대상이고, null 이면 필요할 때 고른다.
        /// given 은 트리거가 준 대상(Attacker, ActionTarget)이다.
        /// </summary>
        public int Run(BattleUnit owner, SkillInstance skill, TargetSelection targets, IReadOnlyList<BattleUnit> given = null)
        {
            var kills = 0;
            for (var index = 0; index < skill.Def.Effects.Count; index++)
            {
                if (!CanGoOn(owner)) break;

                var effect = skill.Def.Effects[index];
                // 스킬의 대상은 처음 필요할 때 효과 밖에서 고른다. 그 TargetsResolved 는 효과 번호가 없고, 효과가 따로 고른 것만 번호가 있다.
                if (!effect.TargetType.HasValue && targets == null) targets = _battle.Select(owner, skill.Def.TargetType, given, skill.SourceRef);
                _battle.BeginEffect(index);
                var chosen = effect.TargetType.HasValue ? _battle.Select(owner, effect.TargetType.Value, given, skill.SourceRef) : targets;

                if (effect is DamageEffect damage)
                {
                    kills += Hit(owner, chosen, damage.Hits, target => Request(owner, target, skill, damage));
                }
                else
                {
                    foreach (var target in chosen.Remaining())
                    {
                        // 피해가 아닌 효과는 누구도 죽이지 않고 전투도 끝내지 않는다.
                        Apply(owner, target, skill, effect);
                    }
                }

                _battle.EndEffect();
            }

            return kills;
        }

        private int Hit(BattleUnit owner, TargetSelection targets, int hits, Func<BattleUnit, DamageRequest> request)
        {
            var kills = 0;
            for (var hit = 0; hit < hits; hit++)
            {
                if (!CanGoOn(owner)) break;
                _battle.BeginHit(hit);
                var living = targets.NextHit();
                // 첫 히트는 앞 효과가 고른 대상이라 비어 있어도 다음 히트가 다시 고를 수 있다. 그 뒤로 비면 고를 적이 없다.
                if (living.Count == 0 && hit > 0) break;
                foreach (var target in living)
                {
                    if (!CanGoOn(owner)) break;
                    var result = _battle.DealDamage(request(target));
                    // 이 히트에 맞고 살아남은 대상은 뒤따른 일로 죽어도 세지 않는다.
                    if (result != null && !result.IsMiss && result.TargetHpAfter == 0) kills++;
                }
            }

            return kills;
        }

        private static DamageRequest Request(BattleUnit owner, BattleUnit target, SkillInstance skill, DamageEffect damage)
        {
            return new DamageRequest(owner, target, damage.Kind)
            {
                CoefPercent = damage.CoefPercent,
                Unavoidable = damage.Unavoidable,
                IgnoreDefensePercent = damage.IgnoreDefensePercent,
                PiercesShield = damage.PiercesShield,
                Skill = skill,
                SourceRef = skill.SourceRef
            };
        }

        private void Apply(BattleUnit owner, BattleUnit target, SkillInstance skill, EffectDef effect)
        {
            switch (effect)
            {
                case HealEffect heal:
                    _battle.Heal(target, Amount(owner, target, heal, StatType.HealPower), skill);
                    break;
                case ShieldEffect shield:
                    _battle.AddShield(target, Amount(owner, target, shield, StatType.ShieldPower), skill, shield.DurationTurns);
                    break;
                case StatModEffect statMod:
                    _battle.ApplyStatus(target, skill, statMod.Grant);
                    break;
                case EnergyEffect energy:
                    _battle.ChangeEnergy(target, energy.Amount, owner, skill.SourceRef);
                    break;
                case ApplyStatusEffect status:
                    if (_battle.Succeeds(status.Chance)) _battle.ApplyStatus(target, skill, status.Grant);
                    break;
                default:
                    throw new ArgumentException("the effect cannot run: " + effect.Type);
            }
        }

        /// <summary>주인의 공격력이나 대상의 최대 HP 에 비율과 주인의 회복·쉴드 스탯을 곱해 한 번 내린다.</summary>
        private static int Amount(BattleUnit owner, BattleUnit target, AmountEffect effect, StatType power)
        {
            var basis = effect.CoefPercent.HasValue ? owner.Stats[StatType.Atk].Whole : target.MaxHp;
            var percent = effect.CoefPercent ?? effect.MaxHpPercent.Value;
            return (new Fraction(basis, 1) * Fraction.Percent(percent.Tenths) * Fraction.Percent(1000 + owner.Stats[power].Tenths)).CutToInt();
        }

        private bool CanGoOn(BattleUnit owner) => !_battle.IsOver && owner.IsAlive;
    }
}
