using System;

namespace DungeonGO2.Battle
{
    /// <summary>스킬이 하는 일 하나. 종류마다 자기 값만 갖는다. 주지 않은 값의 기본값은 생성자가 정한다.</summary>
    public abstract class EffectDef
    {
        private protected EffectDef(TargetType? targetType)
        {
            if (targetType.HasValue && !Enum.IsDefined(typeof(TargetType), targetType.Value)) throw new ArgumentException("effect targetType is unknown");
            TargetType = targetType;
        }

        public abstract EffectType Type { get; }

        /// <summary>null 이면 스킬이 고른 대상을 함께 쓴다.</summary>
        public TargetType? TargetType { get; }

        internal virtual bool CanTarget(TargetType type) => true;
    }

    public sealed class DamageEffect : EffectDef
    {
        public DamageEffect(StatNumber coefPercent, int? hits = null, DamageKind? kind = null, bool unavoidable = false,
            StatNumber ignoreDefensePercent = default, bool piercesShield = false, TargetType? targetType = null) : base(targetType)
        {
            DamageRequest.CheckCoef(coefPercent);
            DamageRequest.CheckIgnoreDefense(ignoreDefensePercent);
            CoefPercent = coefPercent;
            Hits = hits ?? 1;
            Kind = kind ?? DamageKind.Skill;
            if (Hits < 1) throw new ArgumentException("hits must be 1 or more");
            if (Kind != DamageKind.Skill && Kind != DamageKind.True) throw new ArgumentException("damageKind of an effect must be Skill or True");

            Unavoidable = unavoidable;
            IgnoreDefensePercent = ignoreDefensePercent;
            PiercesShield = piercesShield;
        }

        public override EffectType Type => EffectType.Damage;
        public StatNumber CoefPercent { get; }
        public int Hits { get; }
        public DamageKind Kind { get; }
        public bool Unavoidable { get; }
        public StatNumber IgnoreDefensePercent { get; }
        public bool PiercesShield { get; }

        internal override bool CanTarget(TargetType type) => type != Battle.TargetType.Self;
    }

    /// <summary>주인의 공격력이나 대상의 최대 HP 에 비례하는 양. 둘 중 하나만 적는다.</summary>
    public abstract class AmountEffect : EffectDef
    {
        private protected AmountEffect(StatNumber? coefPercent, StatNumber? maxHpPercent, TargetType? targetType) : base(targetType)
        {
            if (coefPercent.HasValue == maxHpPercent.HasValue) throw new ArgumentException("one of coefPercent and maxHpPercent is required");
            if (coefPercent.HasValue) DamageRequest.CheckCoef(coefPercent.Value);
            if (maxHpPercent.HasValue) CheckMaxHp(maxHpPercent.Value);
            CoefPercent = coefPercent;
            MaxHpPercent = maxHpPercent;
        }

        public StatNumber? CoefPercent { get; }
        public StatNumber? MaxHpPercent { get; }

        internal override bool CanTarget(TargetType type) => type == Battle.TargetType.Self;

        internal static void CheckMaxHp(StatNumber maxHpPercent)
        {
            if (maxHpPercent.Tenths <= 0 || maxHpPercent.Tenths > 1000) throw new ArgumentException("maxHpPercent must be greater than 0 and at most 100");
        }
    }

    public sealed class HealEffect : AmountEffect
    {
        public HealEffect(StatNumber? coefPercent = null, StatNumber? maxHpPercent = null, TargetType? targetType = null)
            : base(coefPercent, maxHpPercent, targetType) { }

        public override EffectType Type => EffectType.Heal;
    }

    public sealed class ShieldEffect : AmountEffect
    {
        public ShieldEffect(StatNumber? coefPercent = null, StatNumber? maxHpPercent = null, TargetType? targetType = null)
            : base(coefPercent, maxHpPercent, targetType) { }

        public override EffectType Type => EffectType.Shield;
    }

    /// <summary>확률을 통과하면 IBattleRules.ApplyStatus 에 넘긴다.</summary>
    public sealed class ApplyStatusEffect : EffectDef
    {
        public ApplyStatusEffect(string statusId, int? chance = null, int? stacks = null, int? durationTurns = null, TargetType? targetType = null)
            : base(targetType)
        {
            StatusId = statusId;
            Chance = chance ?? 100;
            Stacks = stacks ?? 1;
            SkillDef.CheckId("statusId", StatusId);
            SkillDef.CheckChance(Chance);
            if (Stacks < 1) throw new ArgumentException("stacks must be 1 or more");
            if (durationTurns < 1) throw new ArgumentException("durationTurns must be 1 or more");

            DurationTurns = durationTurns;
        }

        public override EffectType Type => EffectType.ApplyStatus;
        public string StatusId { get; }
        public int Chance { get; }
        public int Stacks { get; }
        /// <summary>null 이면 상태의 기본 지속을 쓴다.</summary>
        public int? DurationTurns { get; }
    }

    /// <summary>스탯 보정을 전투가 끝날 때까지 붙인다.</summary>
    public sealed class StatModEffect : EffectDef
    {
        public StatModEffect(StatType stat, ModifierKind kind, StatNumber value, int? maxStacks = null, TargetType? targetType = null) : base(targetType)
        {
            Stat = stat;
            Kind = kind;
            Value = value;
            MaxStacks = maxStacks ?? 1;
            if (value.Tenths == 0) throw new ArgumentException("value of statModifier cannot be 0");
            if (MaxStacks < 1) throw new ArgumentException("maxStacks must be 1 or more");
            ModifierFrom(0);
        }

        public override EffectType Type => EffectType.StatMod;
        public StatType Stat { get; }
        public ModifierKind Kind { get; }
        public StatNumber Value { get; }
        /// <summary>같은 스킬이 한 유닛의 같은 스탯에 붙일 수 있는 수.</summary>
        public int MaxStacks { get; }

        /// <summary>출처 번호는 스킬 번호다. 번호가 같은 다른 Buff 보정이 있으면 maxStacks 를 함께 센다.</summary>
        internal StatModifier ModifierFrom(int skillInstanceId)
        {
            return new StatModifier(Stat, Kind, Value, new StatSource(StatSourceKind.Buff, skillInstanceId));
        }
    }

    public sealed class EnergyEffect : EffectDef
    {
        public EnergyEffect(int amount, TargetType? targetType = null) : base(targetType)
        {
            if (amount == 0) throw new ArgumentException("energyAmount cannot be 0");
            Amount = amount;
        }

        public override EffectType Type => EffectType.EnergyMod;
        /// <summary>음수면 줄인다.</summary>
        public int Amount { get; }
    }
}
