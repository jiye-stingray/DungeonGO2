using System;
using System.Collections.Generic;
using System.Linq;

namespace DungeonGO2.Battle.Monsters
{
    /// <summary>
    /// 몬스터 하나(기획서 12 MonsterDef). 기본 스탯은 진행도 0, 챕터 1 의 값이다.
    /// 등급 규칙(12 규칙 1, 02 규칙 1-3)에 맞지 않으면 만들 때 거절한다.
    /// </summary>
    public sealed class MonsterDef
    {
        /// <summary>보스가 가질 수 있는 능동 스킬 수(12 규칙 1).</summary>
        public const int MaxBossActives = 3;

        public MonsterDef(string id, string name, UnitType unitType, StatBlock baseStats, int? initialEnergy, IEnumerable<SkillDef> skills,
            PatternDef pattern, IEnumerable<StatusCategory> immuneCategories, string spriteKey)
        {
            if (string.IsNullOrEmpty(id)) throw new ArgumentException("monster id is empty");
            string Fail(string message) => "monster " + id + ": " + message;
            if (string.IsNullOrEmpty(name)) throw new ArgumentException(Fail("name is empty"));
            if (unitType == UnitType.Player || !Enum.IsDefined(typeof(UnitType), unitType)) throw new ArgumentException(Fail("unitType cannot be " + unitType));
            if (baseStats == null) throw new ArgumentException(Fail("baseStats is null"));
            if (baseStats[StatType.Hp].Tenths < 10) throw new ArgumentException(Fail("Hp must be 1 or more"));
            if (baseStats[StatType.Atk].Tenths < 0) throw new ArgumentException(Fail("Atk is negative"));
            var owned = skills?.ToArray() ?? throw new ArgumentException(Fail("skills is null"));
            if (owned.Contains(null)) throw new ArgumentException(Fail("skills has a null value"));
            var immune = immuneCategories?.ToArray() ?? throw new ArgumentException(Fail("immuneCategories is null"));
            if (immune.Any(category => category < StatusCategory.Dot || category > StatusCategory.StatMod)) throw new ArgumentException(Fail("immuneCategories can only have Dot, Control and StatMod"));
            if (immune.Distinct().Count() != immune.Length) throw new ArgumentException(Fail("immuneCategories has a duplicate"));
            if (string.IsNullOrEmpty(spriteKey)) throw new ArgumentException(Fail("spriteKey is empty"));

            var actives = owned.Count(skill => skill.Kind == SkillKind.Active);
            var passives = owned.Length - actives;
            switch (unitType)
            {
                case UnitType.Normal:
                    if (actives > 0) throw new ArgumentException(Fail("a Normal monster has no active skill"));
                    if (passives > 1) throw new ArgumentException(Fail("a Normal monster has at most one passive"));
                    break;
                case UnitType.Elite:
                    if (actives > 1) throw new ArgumentException(Fail("an Elite monster has at most one active skill"));
                    break;
                case UnitType.Boss:
                    if (actives < 1 || actives > MaxBossActives) throw new ArgumentException(Fail("a Boss monster has 1 to " + MaxBossActives + " active skills"));
                    break;
            }

            var hasEnergy = unitType == UnitType.Boss || actives > 0;
            if (hasEnergy && initialEnergy == null) throw new ArgumentException(Fail("initialEnergy is required for " + unitType + " with active skills"));
            if (!hasEnergy && initialEnergy != null) throw new ArgumentException(Fail("initialEnergy is not allowed without active skills"));
            if (initialEnergy < 0 || initialEnergy > baseStats[StatType.EnergyMax].Whole) throw new ArgumentException(Fail("initialEnergy must be between 0 and EnergyMax"));
            if (!hasEnergy && new[] { StatType.EnergyMax, StatType.EnergyGainPerTurn, StatType.EnergyGainPerBasic }.Any(stat => baseStats[stat].Tenths != 0))
            {
                throw new ArgumentException(Fail("energy stats must be 0 without active skills"));
            }

            if (unitType == UnitType.Boss && pattern == null) throw new ArgumentException(Fail("a Boss monster needs a pattern"));
            if (pattern != null)
            {
                if (!hasEnergy) throw new ArgumentException(Fail("a pattern needs energy"));
                var missing = pattern.SkillIds.FirstOrDefault(action => owned.Count(skill => skill.Id == action && skill.Kind == SkillKind.Active) != 1);
                if (missing != null) throw new ArgumentException(Fail("pattern " + pattern.Id + " names " + missing + ", not one of its active skills"));
                // 모자라면 일반 공격하고 같은 자리에 머무르므로(12 규칙 4-5), 언젠가 낼 수 없는 스킬은 패턴을 거기서 멈춰 세운다.
                var charges = baseStats[StatType.EnergyGainPerBasic].Tenths > 0 || baseStats[StatType.EnergyGainPerTurn].Tenths > 0;
                var stuck = owned.Where(skill => pattern.SkillIds.Contains(skill.Id))
                    .FirstOrDefault(skill => skill.Cost > baseStats[StatType.EnergyMax].Whole || (!charges && skill.Cost > initialEnergy));
                if (stuck != null) throw new ArgumentException(Fail("pattern " + pattern.Id + " can never pay for " + stuck.Id));
            }

            Id = id;
            Name = name;
            UnitType = unitType;
            BaseStats = baseStats;
            InitialEnergy = initialEnergy;
            Skills = Array.AsReadOnly(owned);
            Pattern = pattern;
            ImmuneCategories = Array.AsReadOnly(immune);
            SpriteKey = spriteKey;
        }

        public string Id { get; }
        public string Name { get; }
        public UnitType UnitType { get; }
        public StatBlock BaseStats { get; }
        /// <summary>에너지가 없으면 null 이다.</summary>
        public int? InitialEnergy { get; }
        /// <summary>능동 스킬과 패시브. 전투에서 출처는 Monster 다(12 규칙 1-2).</summary>
        public IReadOnlyList<SkillDef> Skills { get; }
        /// <summary>없으면 02 규칙 7-3 으로 행동을 고른다.</summary>
        public PatternDef Pattern { get; }
        public IReadOnlyList<StatusCategory> ImmuneCategories { get; }
        public string SpriteKey { get; }
    }
}
