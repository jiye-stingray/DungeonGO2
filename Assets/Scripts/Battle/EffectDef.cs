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
        public ShieldEffect(StatNumber? coefPercent = null, StatNumber? maxHpPercent = null, int? durationTurns = null, TargetType? targetType = null)
            : base(coefPercent, maxHpPercent, targetType)
        {
            StatusDef.CheckDuration("durationTurns", durationTurns);
            DurationTurns = durationTurns;
        }

        public override EffectType Type => EffectType.Shield;
        /// <summary>null 이면 전투가 끝날 때까지 남는다.</summary>
        public int? DurationTurns { get; }
    }

    /// <summary>확률을 통과하면 상태를 붙인다.</summary>
    public sealed class ApplyStatusEffect : EffectDef
    {
        public ApplyStatusEffect(StatusDef status, int? chance = null, int? stacks = null, int? durationTurns = null, TargetType? targetType = null)
            : base(targetType)
        {
            Status = status ?? throw new ArgumentException("status is null");
            Chance = chance ?? 100;
            Stacks = stacks ?? 1;
            SkillDef.CheckChance(Chance);
            if (Stacks < 1 || Stacks > status.MaxStacks) throw new ArgumentException("stacks of " + status.Id + " must be between 1 and " + status.MaxStacks);
            StatusDef.CheckDuration("durationTurns", durationTurns);

            DurationTurns = durationTurns ?? status.DefaultDurationTurns;
        }

        public override EffectType Type => EffectType.ApplyStatus;
        public StatusDef Status { get; }
        public int Chance { get; }
        public int Stacks { get; }
        /// <summary>적지 않으면 상태의 기본 지속이다. 그것도 없으면 null 이고 전투가 끝날 때까지다.</summary>
        public int? DurationTurns { get; }
    }

    /// <summary>확률 없이 스탯 보정을 상태로 붙인다. maxStacks 는 같은 스킬의 이 효과가 한 유닛에 쌓을 수 있는 수다.</summary>
    public sealed class StatModEffect : EffectDef
    {
        public StatModEffect(StatChange change, int? maxStacks = null, int? durationTurns = null, TargetType? targetType = null) : base(targetType)
        {
            Status = StatusDef.ForStatMod(change ?? throw new ArgumentException("statModifier is null"), maxStacks ?? 1);
            StatusDef.CheckDuration("durationTurns", durationTurns);
            DurationTurns = durationTurns;
        }

        public override EffectType Type => EffectType.StatMod;
        /// <summary>이 효과가 붙이는 상태.</summary>
        public StatusDef Status { get; }
        /// <summary>null 이면 전투가 끝날 때까지다.</summary>
        public int? DurationTurns { get; }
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
