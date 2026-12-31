using System;
using System.Collections.Generic;
using System.Linq;

namespace DungeonGO2.Battle
{
    /// <summary>자동전투와 패턴이 없는 몬스터가 행동을 고르는 규칙.</summary>
    public sealed class AutoBattlePolicy
    {
        public AutoBattlePolicy(SkillPriority skillPriority, int healThresholdPercent, int preferAoeWhenEnemies)
        {
            if (!Enum.IsDefined(typeof(SkillPriority), skillPriority)) throw new ArgumentException("skillPriority is unknown");
            if (healThresholdPercent < 0 || healThresholdPercent > 100)
            {
                throw new ArgumentException("healThresholdPercent must be between 0 and 100");
            }

            if (preferAoeWhenEnemies <= 0) throw new ArgumentException("preferAoeWhenEnemies must be 1 or more");

            SkillPriority = skillPriority;
            HealThresholdPercent = healThresholdPercent;
            PreferAoeWhenEnemies = preferAoeWhenEnemies;
        }

        public SkillPriority SkillPriority { get; }
        public int HealThresholdPercent { get; }
        public int PreferAoeWhenEnemies { get; }

        /// <summary>쓸 스킬을 고른다. null 이면 일반 공격이다.</summary>
        public SkillInstance Choose(BattleUnit unit, int livingEnemies)
        {
            var canHeal = (long)unit.CurrentHp * 100 <= (long)unit.Stats.Hp * HealThresholdPercent;
            IEnumerable<SkillInstance> candidates = unit.Skills
                .Where(skill => unit.CanUse(skill) && (canHeal || skill.Def.Effect != EffectType.Heal))
                .ToList();

            if (livingEnemies >= PreferAoeWhenEnemies && candidates.Any(IsAoe)) candidates = candidates.Where(IsAoe);

            // 정렬은 같은 코스트의 목록 순서를 지킨다.
            if (SkillPriority == SkillPriority.HighestCost) candidates = candidates.OrderByDescending(skill => skill.Def.Cost);
            else if (SkillPriority == SkillPriority.LowestCost) candidates = candidates.OrderBy(skill => skill.Def.Cost);

            return candidates.FirstOrDefault();
        }

        private static bool IsAoe(SkillInstance skill) => skill.Def.TargetType == TargetType.AllEnemies;
    }
}
