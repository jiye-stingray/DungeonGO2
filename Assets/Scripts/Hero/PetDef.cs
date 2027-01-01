using System;
using System.Collections.Generic;
using System.Linq;
using DungeonGO2.Battle;

namespace DungeonGO2.Hero
{
    /// <summary>펫이 주는 보정 하나(기획서 09 PetModifier).</summary>
    public sealed class PetModifier
    {
        public PetModifier(StatType stat, ModifierKind kind, StatNumber baseValue, StatNumber growthPerLevel)
        {
            if (!Enum.IsDefined(typeof(StatType), stat)) throw new ArgumentException("pet modifier stat is unknown");
            if (!Enum.IsDefined(typeof(ModifierKind), kind)) throw new ArgumentException("pet modifier kind is unknown");
            if (growthPerLevel.Tenths < 0) throw new ArgumentException("pet modifier growthPerLevel is negative");
            Stat = stat;
            Kind = kind;
            BaseValue = baseValue;
            GrowthPerLevel = growthPerLevel;
        }

        public StatType Stat { get; }
        public ModifierKind Kind { get; }
        public StatNumber BaseValue { get; }
        public StatNumber GrowthPerLevel { get; }

        /// <summary>value(level) = baseValue + growthPerLevel × (level - 1) (09 규칙 4-3).</summary>
        public StatNumber ValueAt(int level)
        {
            if (level < 1) throw new ArgumentException("pet level must be 1 or more");
            return StatNumber.FromTenths(BaseValue.Tenths + GrowthPerLevel.Tenths * (level - 1));
        }
    }

    /// <summary>펫 하나(기획서 09 PetDef). 배틀 스킬은 정확히 하나이고 트리거는 OnEveryNRounds 다.</summary>
    public sealed class PetDef
    {
        /// <summary>진화 단계의 끝(09 규칙 4-2).</summary>
        public const int MaxEvolution = 2;

        public PetDef(string id, string name, IEnumerable<PetModifier> modifiers, SkillDef battleSkill, string spriteKey)
        {
            if (string.IsNullOrEmpty(id)) throw new ArgumentException("pet id is empty");
            var given = modifiers?.ToArray() ?? throw new ArgumentException("pet " + id + ": modifiers is null");
            if (given.Contains(null)) throw new ArgumentException("pet " + id + ": modifiers has a null value");
            if (battleSkill == null) throw new ArgumentException("pet " + id + ": battleSkillId is missing");
            if (battleSkill.Trigger != SkillTrigger.OnEveryNRounds) throw new ArgumentException("pet " + id + ": the trigger of " + battleSkill.Id + " must be OnEveryNRounds");

            Id = id;
            Name = name ?? throw new ArgumentException("pet " + id + ": name is null");
            Modifiers = Array.AsReadOnly(given);
            BattleSkill = battleSkill;
            SpriteKey = spriteKey;
        }

        public string Id { get; }
        public string Name { get; }
        public IReadOnlyList<PetModifier> Modifiers { get; }
        /// <summary>레벨 1 정의. 진화 단계에 맞는 레벨은 <see cref="BattleSkillAt"/> 가 준다.</summary>
        public SkillDef BattleSkill { get; }
        public string SpriteKey { get; }
        /// <summary>배틀 스킬의 주기 N.</summary>
        public int Period => BattleSkill.TriggerParam.Value;

        /// <summary>skillLevel = evolution + 1 (09 규칙 4-3).</summary>
        public SkillDef BattleSkillAt(int evolution)
        {
            if (evolution < 0 || evolution > MaxEvolution) throw new ArgumentException("pet " + Id + ": evolution must be between 0 and " + MaxEvolution);
            return BattleSkill.AtLevel(evolution + 1);
        }
    }
}
