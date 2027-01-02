using System;
using System.Collections.Generic;
using System.Linq;

namespace DungeonGO2.Battle
{
    /// <summary>
    /// 레벨표 한 줄. 적은 값만 바뀌고, 그 레벨까지의 줄을 차례로 얹는다.
    /// coefPercent 와 maxHpPercent 는 그 값을 가진 효과가 하나뿐일 때 그 효과를 바꾼다. 둘 이상이면 effects 에 효과마다 적는다.
    /// chance 는 패시브의 발동 확률, bonusPercent 는 조건부 피해의 값이다.
    /// </summary>
    public sealed class SkillLevel
    {
        public SkillLevel(StatNumber? coefPercent = null, StatNumber? maxHpPercent = null, int? chance = null, StatNumber? bonusPercent = null,
            IReadOnlyDictionary<int, EffectLevel> effects = null)
        {
            CoefPercent = coefPercent;
            MaxHpPercent = maxHpPercent;
            Chance = chance;
            BonusPercent = bonusPercent;
            Effects = new ReadOnlyDictionaryView<int, EffectLevel>((effects ?? new Dictionary<int, EffectLevel>()).ToDictionary(effect => effect.Key, effect => effect.Value));
        }

        public StatNumber? CoefPercent { get; }
        public StatNumber? MaxHpPercent { get; }
        public int? Chance { get; }
        public StatNumber? BonusPercent { get; }
        /// <summary>효과 목록의 자리마다 바뀌는 값.</summary>
        public IReadOnlyDictionary<int, EffectLevel> Effects { get; }
    }

    /// <summary>레벨표에서 효과 하나의 값. 그 효과의 종류가 가진 값만 적는다.</summary>
    public sealed class EffectLevel
    {
        public EffectLevel(StatNumber? coefPercent = null, StatNumber? maxHpPercent = null, int? hits = null, int? chance = null, int? stacks = null,
            int? energyAmount = null)
        {
            CoefPercent = coefPercent;
            MaxHpPercent = maxHpPercent;
            Hits = hits;
            Chance = chance;
            Stacks = stacks;
            EnergyAmount = energyAmount;
        }

        /// <summary>Damage, 그리고 coefPercent 로 적은 Heal 과 Shield.</summary>
        public StatNumber? CoefPercent { get; }
        /// <summary>maxHpPercent 로 적은 Heal 과 Shield.</summary>
        public StatNumber? MaxHpPercent { get; }
        /// <summary>Damage.</summary>
        public int? Hits { get; }
        /// <summary>ApplyStatus.</summary>
        public int? Chance { get; }
        /// <summary>ApplyStatus.</summary>
        public int? Stacks { get; }
        /// <summary>EnergyMod.</summary>
        public int? EnergyAmount { get; }

        internal IEnumerable<string> Given()
        {
            if (CoefPercent.HasValue) yield return "coefPercent";
            if (MaxHpPercent.HasValue) yield return "maxHpPercent";
            if (Hits.HasValue) yield return "hits";
            if (Chance.HasValue) yield return "chance";
            if (Stacks.HasValue) yield return "stacks";
            if (EnergyAmount.HasValue) yield return "energyAmount";
        }

        /// <summary>later 에 적힌 값이 이긴다.</summary>
        internal EffectLevel Then(EffectLevel later)
        {
            if (later == null) return this;
            return new EffectLevel(later.CoefPercent ?? CoefPercent, later.MaxHpPercent ?? MaxHpPercent, later.Hits ?? Hits, later.Chance ?? Chance,
                later.Stacks ?? Stacks, later.EnergyAmount ?? EnergyAmount);
        }
    }

    /// <summary>스킬의 정의. 능동 스킬, 패시브, 펫과 몬스터의 스킬이 모두 이 하나다.</summary>
    public sealed class SkillDef
    {
        private readonly SkillDef _levelOne;
        private readonly Dictionary<int, SkillDef> _atLevel = new Dictionary<int, SkillDef>();

        /// <summary>
        /// triggerParam 은 OnEveryNRounds 의 N, OnHpBelow 의 임계치 퍼센트다. 다른 트리거에는 적지 않는다.
        /// levels 의 1 은 기본값과 같아야 한다. conditionalDamage 는 패시브에만, triggerAction 은 OnAttack, OnAfterAction, OnKill 에만 적는다.
        /// </summary>
        public SkillDef(string id, SkillTrigger trigger, TargetType targetType, IEnumerable<EffectDef> effects, int cost = 0,
            int? triggerParam = null, int? chance = null, int? maxTriggersPerTurn = null, string name = null, string vfxKey = null,
            IReadOnlyDictionary<int, SkillLevel> levels = null, ConditionalDamage conditionalDamage = null, ActionType? triggerAction = null)
        {
            CheckId("id", id);
            if (!Enum.IsDefined(typeof(SkillTrigger), trigger)) throw new ArgumentException("trigger is unknown");
            if (!Enum.IsDefined(typeof(TargetType), targetType)) throw new ArgumentException("targetType is unknown");
            if (triggerAction.HasValue && !Enum.IsDefined(typeof(ActionType), triggerAction.Value)) throw new ArgumentException("triggerAction is unknown");
            Id = id;
            Name = name;
            Trigger = trigger;
            TriggerParam = triggerParam;
            Cost = cost;
            TargetType = targetType;
            Effects = effects?.ToReadOnlyView();
            Chance = chance ?? 100;
            MaxTriggersPerTurn = maxTriggersPerTurn ?? 1;
            VfxKey = vfxKey;
            ConditionalDamage = conditionalDamage;
            TriggerAction = triggerAction;
            Level = 1;
            _levelOne = this;
            Levels = new ReadOnlyDictionaryView<int, SkillLevel>((levels ?? new Dictionary<int, SkillLevel>()).ToDictionary(level => level.Key, level => level.Value));

            Check();
            CheckLevels();
        }

        /// <summary>levelOne 에 레벨표를 얹은 정의.</summary>
        private SkillDef(SkillDef levelOne, int level, IEnumerable<EffectDef> effects, int chance, ConditionalDamage conditionalDamage)
        {
            Id = levelOne.Id;
            Name = levelOne.Name;
            Trigger = levelOne.Trigger;
            TriggerParam = levelOne.TriggerParam;
            Cost = levelOne.Cost;
            TargetType = levelOne.TargetType;
            Effects = effects.ToReadOnlyView();
            Chance = chance;
            MaxTriggersPerTurn = levelOne.MaxTriggersPerTurn;
            VfxKey = levelOne.VfxKey;
            ConditionalDamage = conditionalDamage;
            TriggerAction = levelOne.TriggerAction;
            Level = level;
            _levelOne = levelOne;
            Levels = levelOne.Levels;

            Check();
        }

        public string Id { get; }
        public string Name { get; }
        public SkillKind Kind => Trigger == SkillTrigger.OnSelect ? SkillKind.Active : SkillKind.Passive;
        public SkillTrigger Trigger { get; }
        public int? TriggerParam { get; }
        /// <summary>패시브는 0 이다.</summary>
        public int Cost { get; }
        public TargetType TargetType { get; }
        /// <summary>이 순서로 실행한다. Always 는 비어 있다.</summary>
        public IReadOnlyList<EffectDef> Effects { get; }
        /// <summary>패시브가 발동할 확률. 능동은 100 이다.</summary>
        public int Chance { get; }
        /// <summary>유닛 턴 하나 안에서 발동할 수 있는 횟수. 능동, OnHpBelow, OnEveryNRounds 는 쓰지 않으므로 1 이다.</summary>
        public int MaxTriggersPerTurn { get; }
        public string VfxKey { get; }
        /// <summary>주인이 주는 피해에 붙는 조건부 피해. 없으면 null 이다. 발동하지 않아도 늘 켜져 있다.</summary>
        public ConditionalDamage ConditionalDamage { get; }
        /// <summary>null 이 아니면 그 행동일 때만 발동한다. 일반 공격에만 붙는 OnAttack 같은 것이다.</summary>
        public ActionType? TriggerAction { get; }
        /// <summary>이 정의가 가진 값의 레벨. 레벨표를 얹은 정의는 <see cref="AtLevel"/> 이 준다.</summary>
        public int Level { get; }
        /// <summary>레벨별 수치. 1 은 기본값과 같다.</summary>
        public IReadOnlyDictionary<int, SkillLevel> Levels { get; }

        public bool DealsDamage => Effects.Any(effect => effect is DamageEffect);
        public bool Heals => Effects.Any(effect => effect is HealEffect);

        /// <summary>레벨표의 1 부터 level 까지의 줄을 차례로 얹은 정의. 1 은 레벨표가 없어도 된다.</summary>
        public SkillDef AtLevel(int level)
        {
            if (_levelOne != this) return _levelOne.AtLevel(level);
            if (level == 1) return this;
            if (!_atLevel.TryGetValue(level, out var def)) throw new ArgumentException("skill " + Id + " has no level " + level + " in levelTable");
            return def;
        }

        internal static void CheckId(string field, string id)
        {
            if (string.IsNullOrEmpty(id) || id.Any(c => char.IsWhiteSpace(c) || char.IsControl(c)))
            {
                throw new ArgumentException(field + " is empty or has a space or a control character");
            }
        }

        internal static void CheckChance(int chance)
        {
            if (chance < 0 || chance > 100) throw new ArgumentException("chance must be between 0 and 100");
        }

        private void Check()
        {
            CheckChance(Chance);
            if (MaxTriggersPerTurn < 1) throw new ArgumentException("maxTriggersPerTurn must be 1 or more");
            CheckTrigger();
            CheckEffects();
        }

        private void CheckTrigger()
        {
            if (Kind == SkillKind.Active)
            {
                if (Cost <= 0) throw new ArgumentException("cost of an active skill must be 1 or more");
                if (Chance != 100) throw new ArgumentException("chance of an active skill must be 100");
                if (MaxTriggersPerTurn != 1) throw new ArgumentException("maxTriggersPerTurn of an active skill must be 1");
                if (ConditionalDamage != null) throw new ArgumentException("conditionalDamage is only for passives");
            }
            else if (Cost != 0) throw new ArgumentException("cost of a passive must be 0");

            var needsParam = Trigger == SkillTrigger.OnEveryNRounds || Trigger == SkillTrigger.OnHpBelow;
            if (needsParam != TriggerParam.HasValue) throw new ArgumentException("triggerParam is " + (needsParam ? "required" : "not allowed") + " for " + Trigger);
            if (needsParam && MaxTriggersPerTurn != 1) throw new ArgumentException("maxTriggersPerTurn of " + Trigger + " must be 1");
            if (TriggerParam < 1) throw new ArgumentException("triggerParam must be 1 or more");
            if (Trigger == SkillTrigger.OnHpBelow && TriggerParam > 100) throw new ArgumentException("triggerParam of OnHpBelow must be at most 100");

            if (TriggerAction.HasValue && Trigger != SkillTrigger.OnAttack && Trigger != SkillTrigger.OnAfterAction && Trigger != SkillTrigger.OnKill)
            {
                throw new ArgumentException("triggerAction is only for OnAttack, OnAfterAction and OnKill");
            }

            if (Trigger == SkillTrigger.Always)
            {
                if (ConditionalDamage == null) throw new ArgumentException("an Always passive needs conditionalDamage");
                if (Chance != 100 || MaxTriggersPerTurn != 1) throw new ArgumentException("chance and maxTriggersPerTurn are not used by Always");
            }
        }

        private void CheckEffects()
        {
            if (Effects == null || Effects.Contains(null) || (Effects.Count == 0 && Trigger != SkillTrigger.Always))
            {
                throw new ArgumentException("effects is empty or has a null value");
            }

            if (Trigger == SkillTrigger.Always && Effects.Count > 0) throw new ArgumentException("effects of an Always passive must be empty");

            CheckGiven("", TargetType);
            for (var i = 0; i < Effects.Count; i++)
            {
                var place = "effects[" + i + "]: ";
                var type = Effects[i].TargetType ?? TargetType;
                CheckGiven(place, type);
                if (!Effects[i].CanTarget(type)) throw new ArgumentException(place + "targetType of " + Effects[i].Type + " cannot be " + type);
            }
        }

        /// <summary>트리거가 대상을 주는 타입은 그 트리거에만 쓴다.</summary>
        private void CheckGiven(string place, TargetType type)
        {
            if (type == TargetType.Attacker && Trigger != SkillTrigger.OnHitTaken) throw new ArgumentException(place + "targetType Attacker is only for OnHitTaken");
            if (type == TargetType.ActionTarget && Trigger != SkillTrigger.OnAttack && Trigger != SkillTrigger.OnAfterAction)
            {
                throw new ArgumentException(place + "targetType ActionTarget is only for OnAttack and OnAfterAction");
            }
        }

        /// <summary>줄마다 값을 확인하고, 2 부터는 그 레벨의 정의를 만들어 둔다.</summary>
        private void CheckLevels()
        {
            if (Levels.Any(level => level.Key < 1 || level.Value == null)) throw new ArgumentException("levelTable has a level below 1 or a null value");
            foreach (var level in Levels.Values)
            {
                if (level.CoefPercent.HasValue) DamageRequest.CheckCoef(level.CoefPercent.Value);
                if (level.MaxHpPercent.HasValue) AmountEffect.CheckMaxHp(level.MaxHpPercent.Value);
                if (level.Chance.HasValue) CheckChance(level.Chance.Value);
                if (level.BonusPercent.HasValue) ConditionalDamage.CheckBonus(level.BonusPercent.Value);
            }

            var effects = new EffectLevel[Effects.Count];
            var chance = Chance;
            var bonus = ConditionalDamage?.BonusPercent;
            foreach (var level in Levels.OrderBy(level => level.Key))
            {
                var place = "levelTable " + level.Key + ": ";
                var row = PerEffect(place, level.Value);
                if (level.Key == 1)
                {
                    CheckFirstLevel(level.Value, row);
                    continue;
                }

                for (var i = 0; i < effects.Length; i++) effects[i] = effects[i]?.Then(row[i]) ?? row[i];
                chance = level.Value.Chance ?? chance;
                bonus = level.Value.BonusPercent ?? bonus;
                try
                {
                    var leveled = Effects.Select((effect, i) => effects[i] == null ? effect : effect.WithLevel(effects[i])).ToArray();
                    _atLevel.Add(level.Key, new SkillDef(this, level.Key, leveled, chance, bonus.HasValue ? ConditionalDamage.WithBonus(bonus.Value) : null));
                }
                catch (ArgumentException e)
                {
                    throw new ArgumentException(place + e.Message);
                }
            }
        }

        /// <summary>한 줄을 효과 자리마다의 값으로 푼다. 줄 위에 적은 coefPercent, maxHpPercent 는 그 값을 가진 단 하나의 효과로 간다.</summary>
        private EffectLevel[] PerEffect(string place, SkillLevel level)
        {
            var row = new EffectLevel[Effects.Count];
            foreach (var effect in level.Effects)
            {
                if (effect.Key < 0 || effect.Key >= Effects.Count) throw new ArgumentException(place + "the skill has no effects[" + effect.Key + "]");
                if (effect.Value == null) throw new ArgumentException(place + "effects[" + effect.Key + "] is null");
                var wrong = effect.Value.Given().Except(Changeable(Effects[effect.Key])).FirstOrDefault();
                if (wrong != null) throw new ArgumentException(place + "effects[" + effect.Key + "] is " + Effects[effect.Key].Type + " and has no " + wrong);
                row[effect.Key] = effect.Value;
            }

            if (level.BonusPercent.HasValue && ConditionalDamage == null) throw new ArgumentException(place + "bonusPercent needs conditionalDamage");
            Lift("coefPercent", level.CoefPercent, new EffectLevel(coefPercent: level.CoefPercent));
            Lift("maxHpPercent", level.MaxHpPercent, new EffectLevel(maxHpPercent: level.MaxHpPercent));
            return row;

            void Lift(string field, StatNumber? value, EffectLevel lifted)
            {
                if (!value.HasValue) return;
                var users = Enumerable.Range(0, Effects.Count).Where(i => Changeable(Effects[i]).Contains(field)).ToArray();
                if (users.Length == 0) throw new ArgumentException(place + "no effect has " + field);
                if (users.Length > 1) throw new ArgumentException(place + users.Length + " effects have " + field + ", write it in effects");
                var index = users[0];
                if (row[index] != null && row[index].Given().Contains(field)) throw new ArgumentException(place + field + " of effects[" + index + "] is written twice");
                row[index] = (row[index] ?? new EffectLevel()).Then(lifted);
            }
        }

        /// <summary>레벨표로 바꿀 수 있는 값. 효과가 가진 값만이다.</summary>
        private static IEnumerable<string> Changeable(EffectDef effect)
        {
            switch (effect)
            {
                case DamageEffect _: return new[] { "coefPercent", "hits" };
                case AmountEffect amount: return new[] { amount.CoefPercent.HasValue ? "coefPercent" : "maxHpPercent" };
                case ApplyStatusEffect _: return new[] { "chance", "stacks" };
                case EnergyEffect _: return new[] { "energyAmount" };
                default: return new string[0];
            }
        }

        private void CheckFirstLevel(SkillLevel level, EffectLevel[] row)
        {
            for (var i = 0; i < row.Length; i++)
            {
                if (row[i] == null) continue;
                var same = Effects[i].WithLevel(row[i]);
                foreach (var field in row[i].Given())
                {
                    if (Value(same, field) != Value(Effects[i], field)) throw new ArgumentException("levelTable 1 has another " + field + " than effects[" + i + "]");
                }
            }

            if (level.Chance.HasValue && level.Chance != Chance) throw new ArgumentException("levelTable 1 has another chance than the skill");
            if (level.BonusPercent.HasValue && level.BonusPercent.Value.Tenths != ConditionalDamage.BonusPercent.Tenths)
            {
                throw new ArgumentException("levelTable 1 has another bonusPercent than conditionalDamage");
            }
        }

        private static long? Value(EffectDef effect, string field)
        {
            switch (field)
            {
                case "coefPercent": return ((effect as DamageEffect)?.CoefPercent ?? (effect as AmountEffect)?.CoefPercent)?.Tenths;
                case "maxHpPercent": return (effect as AmountEffect)?.MaxHpPercent?.Tenths;
                case "hits": return (effect as DamageEffect)?.Hits;
                case "chance": return (effect as ApplyStatusEffect)?.Chance;
                case "stacks": return (effect as ApplyStatusEffect)?.Grant.Stacks;
                case "energyAmount": return (effect as EnergyEffect)?.Amount;
                default: return null;
            }
        }
    }
}
