using System;
using System.Collections.Generic;
using System.Linq;

namespace DungeonGO2.Battle
{
    /// <summary>레벨표 한 줄. 적은 값만 바뀐다.</summary>
    public sealed class SkillLevel
    {
        public SkillLevel(StatNumber? coefPercent = null, StatNumber? maxHpPercent = null, int? chance = null)
        {
            CoefPercent = coefPercent;
            MaxHpPercent = maxHpPercent;
            Chance = chance;
        }

        public StatNumber? CoefPercent { get; }
        public StatNumber? MaxHpPercent { get; }
        public int? Chance { get; }
    }

    /// <summary>스킬의 정의. 능동 스킬, 패시브, 펫과 몬스터의 스킬이 모두 이 하나다.</summary>
    public sealed class SkillDef
    {
        /// <summary>
        /// triggerParam 은 OnEveryNRounds 의 N, OnHpBelow 의 임계치 퍼센트다. 다른 트리거에는 적지 않는다.
        /// levels 의 1 은 기본값과 같아야 한다.
        /// </summary>
        public SkillDef(string id, SkillTrigger trigger, TargetType targetType, IEnumerable<EffectDef> effects, int cost = 0,
            int? triggerParam = null, int? chance = null, int? maxTriggersPerTurn = null, string name = null, string vfxKey = null,
            IReadOnlyDictionary<int, SkillLevel> levels = null)
        {
            CheckId("id", id);
            if (!Enum.IsDefined(typeof(SkillTrigger), trigger)) throw new ArgumentException("trigger is unknown");
            if (!Enum.IsDefined(typeof(TargetType), targetType)) throw new ArgumentException("targetType is unknown");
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
            Levels = new ReadOnlyDictionaryView<int, SkillLevel>((levels ?? new Dictionary<int, SkillLevel>()).ToDictionary(level => level.Key, level => level.Value));

            CheckChance(Chance);
            if (MaxTriggersPerTurn < 1) throw new ArgumentException("maxTriggersPerTurn must be 1 or more");
            CheckTrigger();
            CheckEffects();
            CheckLevels();
        }

        public string Id { get; }
        public string Name { get; }
        public SkillKind Kind => Trigger == SkillTrigger.OnSelect ? SkillKind.Active : SkillKind.Passive;
        public SkillTrigger Trigger { get; }
        public int? TriggerParam { get; }
        /// <summary>패시브는 0 이다.</summary>
        public int Cost { get; }
        public TargetType TargetType { get; }
        /// <summary>이 순서로 실행한다.</summary>
        public IReadOnlyList<EffectDef> Effects { get; }
        /// <summary>패시브가 발동할 확률. 능동은 100 이다.</summary>
        public int Chance { get; }
        /// <summary>유닛 턴 하나 안에서 발동할 수 있는 횟수. 능동, OnHpBelow, OnEveryNRounds 는 쓰지 않으므로 1 이다.</summary>
        public int MaxTriggersPerTurn { get; }
        public string VfxKey { get; }
        /// <summary>레벨별 수치. 전투는 레벨 1 만 쓰고, 그 값은 기본값과 같다.</summary>
        public IReadOnlyDictionary<int, SkillLevel> Levels { get; }

        public bool DealsDamage => Effects.Any(effect => effect is DamageEffect);
        public bool Heals => Effects.Any(effect => effect is HealEffect);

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

        private void CheckTrigger()
        {
            if (Kind == SkillKind.Active)
            {
                if (Cost <= 0) throw new ArgumentException("cost of an active skill must be 1 or more");
                if (Chance != 100) throw new ArgumentException("chance of an active skill must be 100");
                if (MaxTriggersPerTurn != 1) throw new ArgumentException("maxTriggersPerTurn of an active skill must be 1");
            }
            else if (Cost != 0) throw new ArgumentException("cost of a passive must be 0");

            var needsParam = Trigger == SkillTrigger.OnEveryNRounds || Trigger == SkillTrigger.OnHpBelow;
            if (needsParam != TriggerParam.HasValue) throw new ArgumentException("triggerParam is " + (needsParam ? "required" : "not allowed") + " for " + Trigger);
            if (needsParam && MaxTriggersPerTurn != 1) throw new ArgumentException("maxTriggersPerTurn of " + Trigger + " must be 1");
            if (TriggerParam < 1) throw new ArgumentException("triggerParam must be 1 or more");
            if (Trigger == SkillTrigger.OnHpBelow && TriggerParam > 100) throw new ArgumentException("triggerParam of OnHpBelow must be at most 100");
        }

        private void CheckEffects()
        {
            if (Effects == null || Effects.Count == 0 || Effects.Contains(null)) throw new ArgumentException("effects is empty or has a null value");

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

        private void CheckLevels()
        {
            if (Levels.Any(level => level.Key < 1 || level.Value == null)) throw new ArgumentException("levelTable has a level below 1 or a null value");
            foreach (var level in Levels.Values)
            {
                if (level.CoefPercent.HasValue) DamageRequest.CheckCoef(level.CoefPercent.Value);
                if (level.MaxHpPercent.HasValue) AmountEffect.CheckMaxHp(level.MaxHpPercent.Value);
                if (level.Chance.HasValue) CheckChance(level.Chance.Value);
            }

            if (!Levels.TryGetValue(1, out var first)) return;

            CheckFirstLevel("coefPercent", first.CoefPercent, Effects.Select(effect => (effect as DamageEffect)?.CoefPercent ?? (effect as AmountEffect)?.CoefPercent));
            CheckFirstLevel("maxHpPercent", first.MaxHpPercent, Effects.Select(effect => (effect as AmountEffect)?.MaxHpPercent));
            if (first.Chance.HasValue && first.Chance != Chance) throw new ArgumentException("levelTable 1 has another chance than the skill");
        }

        private static void CheckFirstLevel(string field, StatNumber? value, IEnumerable<StatNumber?> used)
        {
            if (value.HasValue && !used.Any(other => other.HasValue && other.Value.Tenths == value.Value.Tenths))
            {
                throw new ArgumentException("levelTable 1 has another " + field + " than the effects");
            }
        }
    }
}
