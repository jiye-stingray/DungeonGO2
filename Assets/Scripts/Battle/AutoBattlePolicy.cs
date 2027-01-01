using System;
using System.Collections.Generic;
using System.Linq;

namespace DungeonGO2.Battle
{
    /// <summary>
    /// 자동전투와 패턴이 없는 몬스터가 행동을 고르는 규칙.
    /// 에너지를 모으는 방식(EnergyUse)과 회복 먼저(HealFirst)는 플레이어에게만 쓴다. 몬스터는 언제나 바로 쓰고 회복을 앞세우지 않는다.
    /// 적이 PreferAoeWhenEnemies 마리 이상이고 쓸 전체 공격이 있으면 전체 공격만 본다. Immediate·SaveForHighestCost 는 그 턴의 후보를,
    /// Rotate 는 돌려 쓸 스킬을 전체 공격으로 좁힌다.
    /// </summary>
    public sealed class AutoBattlePolicy
    {
        public AutoBattlePolicy(SkillPriority skillPriority, int healThresholdPercent, int preferAoeWhenEnemies, EnergyUse energyUse, bool healFirst)
        {
            if (!Enum.IsDefined(typeof(SkillPriority), skillPriority)) throw new ArgumentException("skillPriority is unknown");
            if (healThresholdPercent < 0 || healThresholdPercent > 100)
            {
                throw new ArgumentException("healThresholdPercent must be between 0 and 100");
            }

            if (preferAoeWhenEnemies <= 0) throw new ArgumentException("preferAoeWhenEnemies must be 1 or more");
            if (!Enum.IsDefined(typeof(EnergyUse), energyUse)) throw new ArgumentException("energyUse is unknown");

            SkillPriority = skillPriority;
            HealThresholdPercent = healThresholdPercent;
            PreferAoeWhenEnemies = preferAoeWhenEnemies;
            EnergyUse = energyUse;
            HealFirst = healFirst;
        }

        public SkillPriority SkillPriority { get; }
        public int HealThresholdPercent { get; }
        public int PreferAoeWhenEnemies { get; }
        /// <summary>플레이어의 에너지를 언제 쓰는가.</summary>
        public EnergyUse EnergyUse { get; }
        /// <summary>플레이어의 HP 가 HealThresholdPercent 이하이고 쓸 수 있는 회복 스킬이 있으면, 모으는 중이어도 회복을 먼저 쓴다.</summary>
        public bool HealFirst { get; }

        /// <summary>쓸 스킬을 고른다. null 이면 일반 공격이다.</summary>
        public SkillInstance Choose(BattleUnit unit, int livingEnemies)
        {
            var lowHp = (long)unit.CurrentHp * 100 <= (long)unit.MaxHp * HealThresholdPercent;
            var usable = unit.Skills.Where(unit.CanUse).ToList();

            if (unit.UnitType == UnitType.Player)
            {
                if (HealFirst && lowHp)
                {
                    var heal = Prioritize(usable.Where(skill => skill.Def.Heals)).FirstOrDefault();
                    if (heal != null) return heal;
                }

                if (EnergyUse == EnergyUse.Rotate) return Rotate(unit, livingEnemies);
                if (EnergyUse == EnergyUse.SaveForHighestCost && unit.Energy < SavingGoal(unit)) return null;
            }

            IEnumerable<SkillInstance> candidates = usable.Where(skill => lowHp || !skill.Def.Heals).ToList();
            if (livingEnemies >= PreferAoeWhenEnemies && candidates.Any(IsAoe)) candidates = candidates.Where(IsAoe);

            return Prioritize(candidates).FirstOrDefault();
        }

        /// <summary>
        /// SaveForHighestCost 가 모으는 목표. 지금 에너지 상한 안에 드는 능동 스킬 중 가장 높은 코스트다. 그런 스킬이 없으면 0 이라 모으지 않는다.
        /// 목표에 닿으면 그 턴의 후보를 SkillPriority 로 고르므로, 목표 스킬을 쓸 수 없어도 다른 스킬이나 일반 공격이 나가 멈추지 않는다.
        /// </summary>
        public static int SavingGoal(BattleUnit unit)
        {
            var maxEnergy = unit.MaxEnergy;
            return unit.Skills.Where(skill => skill.Def.Kind == SkillKind.Active && skill.Def.Cost <= maxEnergy)
                .Select(skill => skill.Def.Cost)
                .DefaultIfEmpty(0)
                .Max();
        }

        /// <summary>
        /// Rotate 가 모으는 목표. 에너지 상한 안에 드는 회복이 아닌 능동 스킬 중 이 판에서 가장 덜 쓴 것이다.
        /// 적이 PreferAoeWhenEnemies 마리 이상이고 그런 전체 공격이 있으면 전체 공격 중에서만 고른다.
        /// 덜 쓴 횟수가 같으면 SkillPriority 의 코스트 순서, 런 스킬, 목록 순서다.
        /// 목표를 쓸 에너지가 모이기 전에는 일반 공격으로 모은다. 그런 스킬이 없으면 일반 공격만 한다.
        /// </summary>
        public SkillInstance RotateGoal(BattleUnit unit, int livingEnemies)
        {
            var maxEnergy = unit.MaxEnergy;
            var candidates = unit.Skills.Where(skill => skill.Def.Kind == SkillKind.Active && !skill.Def.Heals && skill.Def.Cost <= maxEnergy).ToList();
            if (livingEnemies >= PreferAoeWhenEnemies && candidates.Any(IsAoe)) candidates = candidates.Where(IsAoe).ToList();
            return candidates
                .Select((skill, order) => (Skill: skill, Order: order))
                .OrderBy(pair => pair.Skill.UsesThisBattle)
                .ThenBy(pair => CostRank(pair.Skill))
                .ThenBy(pair => pair.Skill.Source == SkillSource.Run ? 0 : 1)
                .ThenBy(pair => pair.Order)
                .Select(pair => pair.Skill)
                .FirstOrDefault();
        }

        private SkillInstance Rotate(BattleUnit unit, int livingEnemies)
        {
            var goal = RotateGoal(unit, livingEnemies);
            return goal != null && unit.CanUse(goal) ? goal : null;
        }

        private int CostRank(SkillInstance skill)
        {
            if (SkillPriority == SkillPriority.HighestCost) return -skill.Def.Cost;
            if (SkillPriority == SkillPriority.LowestCost) return skill.Def.Cost;
            return 0;
        }

        /// <summary>정렬은 같은 코스트의 목록 순서를 지킨다.</summary>
        private IEnumerable<SkillInstance> Prioritize(IEnumerable<SkillInstance> candidates)
        {
            if (SkillPriority == SkillPriority.HighestCost) return candidates.OrderByDescending(skill => skill.Def.Cost);
            if (SkillPriority == SkillPriority.LowestCost) return candidates.OrderBy(skill => skill.Def.Cost);
            return candidates;
        }

        private static bool IsAoe(SkillInstance skill) => skill.Def.TargetType == TargetType.AllEnemies;
    }
}
