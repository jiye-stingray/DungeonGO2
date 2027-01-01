using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using DungeonGO2.Battle;

namespace DungeonGO2.Hero
{
    /// <summary>캐릭터 등급. 값이 고유 능동 스킬 수다(08 규칙 2).</summary>
    public enum CharacterGrade { Normal = 0, Rare = 1, Epic = 2 }

    /// <summary>런에 데려가는 캐릭터 하나(기획서 08 CharacterDef). 만들 때 규칙을 모두 확인한다.</summary>
    public sealed class CharacterDef
    {
        /// <summary>레벨로 커지는 스탯(08 규칙 4-1).</summary>
        public static readonly IReadOnlyList<StatType> GrowingStats = Array.AsReadOnly(new[] { StatType.Hp, StatType.Atk, StatType.Def });

        public CharacterDef(string id, string name, CharacterGrade grade, IEnumerable<SkillDef> skills, StatBlock baseStats,
            IReadOnlyDictionary<StatType, StatNumber> growthPerLevel, int initialEnergy, string spriteKey)
        {
            if (string.IsNullOrEmpty(id)) throw new ArgumentException("character id is empty");
            if (!Enum.IsDefined(typeof(CharacterGrade), grade)) throw new ArgumentException("character " + id + ": grade is unknown");
            var owned = skills?.ToArray() ?? throw new ArgumentException("character " + id + ": skillIds is null");
            if (owned.Contains(null)) throw new ArgumentException("character " + id + ": skillIds has a null value");
            if (owned.Length != (int)grade) throw new ArgumentException("character " + id + ": a " + grade + " character has " + (int)grade + " skills, not " + owned.Length);
            var passive = owned.FirstOrDefault(skill => skill.Kind != SkillKind.Active);
            if (passive != null) throw new ArgumentException("character " + id + ": " + passive.Id + " is not an active skill");
            if (owned.Select(skill => skill.Id).Distinct().Count() != owned.Length) throw new ArgumentException("character " + id + ": skillIds has a skill twice");
            var growth = growthPerLevel ?? throw new ArgumentException("character " + id + ": growthPerLevel is null");
            foreach (var stat in growth.Keys)
            {
                if (!GrowingStats.Contains(stat)) throw new ArgumentException("character " + id + ": " + stat + " does not grow with the level");
            }

            if (growth.Values.Any(value => value.Tenths < 0)) throw new ArgumentException("character " + id + ": growthPerLevel is negative");
            if (initialEnergy < 0) throw new ArgumentException("character " + id + ": initialEnergy is negative");

            Id = id;
            Name = name ?? throw new ArgumentException("character " + id + ": name is null");
            Grade = grade;
            Skills = Array.AsReadOnly(owned);
            BaseStats = baseStats ?? throw new ArgumentException("character " + id + ": baseStats is null");
            GrowthPerLevel = new ReadOnlyDictionary<StatType, StatNumber>(GrowingStats.Where(growth.ContainsKey).ToDictionary(stat => stat, stat => growth[stat]));
            InitialEnergy = initialEnergy;
            SpriteKey = spriteKey;
        }

        public string Id { get; }
        public string Name { get; }
        public CharacterGrade Grade { get; }
        /// <summary>고유 능동 스킬. 슬롯 맨 앞부터 이 순서로 들어가고 잠긴다.</summary>
        public IReadOnlyList<SkillDef> Skills { get; }
        /// <summary>레벨 1 의 기본값.</summary>
        public StatBlock BaseStats { get; }
        public IReadOnlyDictionary<StatType, StatNumber> GrowthPerLevel { get; }
        public int InitialEnergy { get; }
        public string SpriteKey { get; }

        /// <summary>base(level) = baseStats + growthPerLevel × (level - 1) (08 규칙 4-2).</summary>
        public StatBlock StatsAt(int level)
        {
            if (level < 1) throw new ArgumentException("character " + Id + ": level must be 1 or more");
            return new StatBlock(stat => GrowthPerLevel.TryGetValue(stat, out var growth)
                ? StatNumber.FromTenths(BaseStats[stat].Tenths + growth.Tenths * (level - 1))
                : BaseStats[stat]);
        }
    }
}
