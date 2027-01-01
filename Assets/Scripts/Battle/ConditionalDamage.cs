using System;
using System.Linq;

namespace DungeonGO2.Battle
{
    /// <summary>
    /// 맞는 적이 상태를 minStacks 이상 가지고 있으면 주인이 주는 kind 피해의 공격 측 피해 층에 bonusPercent 를 더한다.
    /// 히트마다 판정 직전에 본다. 지속 피해와 고정 피해에는 없다(10 규칙 8-3, 8-4).
    /// </summary>
    public sealed class ConditionalDamage
    {
        public ConditionalDamage(StatusDef status, int minStacks, DamageKind kind, StatNumber bonusPercent)
        {
            Status = status ?? throw new ArgumentException("conditionalDamage status is null");
            if (minStacks < 1 || minStacks > status.MaxStacks) throw new ArgumentException("minStacks of " + status.Id + " must be between 1 and " + status.MaxStacks);
            if (kind != DamageKind.Basic && kind != DamageKind.Skill) throw new ArgumentException("damageKind of conditionalDamage must be Basic or Skill");
            CheckBonus(bonusPercent);
            MinStacks = minStacks;
            Kind = kind;
            BonusPercent = bonusPercent;
        }

        public StatusDef Status { get; }
        public int MinStacks { get; }
        public DamageKind Kind { get; }
        /// <summary>공격 측 피해 층에 더하는 퍼센트포인트.</summary>
        public StatNumber BonusPercent { get; }

        internal ConditionalDamage WithBonus(StatNumber bonusPercent) => new ConditionalDamage(Status, MinStacks, Kind, bonusPercent);

        /// <summary>kind 피해가 target 을 맞힐 때 조건을 채우는가.</summary>
        internal bool Applies(DamageKind kind, BattleUnit target)
        {
            return kind == Kind && target.Statuses.Any(status => status.Def.Id == Status.Id && status.Stacks >= MinStacks);
        }

        internal static void CheckBonus(StatNumber bonusPercent)
        {
            if (bonusPercent.Tenths <= 0 || bonusPercent.Tenths > 100000) throw new ArgumentException("bonusPercent must be greater than 0 and at most 10000");
        }
    }

    /// <summary>피해 하나에 실제로 더해진 조건부 피해.</summary>
    public sealed class ConditionalBonus
    {
        internal ConditionalBonus(SkillInstance skill)
        {
            SkillInstanceId = skill.InstanceId;
            SkillId = skill.Def.Id;
            BonusPercent = skill.Def.ConditionalDamage.BonusPercent;
        }

        public int SkillInstanceId { get; }
        public string SkillId { get; }
        public StatNumber BonusPercent { get; }
    }
}
