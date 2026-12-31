using System;
using System.Collections.Generic;
using System.Linq;

namespace DungeonGO2.Battle
{
    public sealed class UnitSetup
    {
        public string SourceId { get; set; }
        /// <summary>적에게만 쓴다. 플레이어는 언제나 Player 다.</summary>
        public UnitType UnitType { get; set; }
        public int SlotIndex { get; set; }
        public StatBlock BaseStats { get; set; }
        /// <summary>전투 밖에서 붙은 보정. 전투를 만들 때 확정한다.</summary>
        public List<StatModifier> Modifiers { get; set; } = new List<StatModifier>();
        /// <summary>에너지가 없는 유닛은 null 이다. 상한과 충전량은 스탯이다.</summary>
        public int? InitialEnergy { get; set; }
        /// <summary>임시. 쉴드를 주는 효과가 없는 동안 흡수를 볼 수 있게 시작 쉴드를 적는다.</summary>
        public int InitialShield { get; set; }
        public List<SkillDef> Skills { get; set; } = new List<SkillDef>();
    }

    public sealed class CompanionSetup
    {
        public int Slot { get; set; }
        public string PetId { get; set; }
    }

    public sealed class BattleSetup
    {
        public string BattleId { get; set; }
        public int Seed { get; set; }
        public UnitSetup Player { get; set; }
        public List<UnitSetup> Enemies { get; set; } = new List<UnitSetup>();
        public List<CompanionSetup> Companions { get; set; } = new List<CompanionSetup>();
        public BattleConfig Config { get; set; } = new BattleConfig();
        public AutoBattlePolicy AutoBattlePolicy { get; set; }
        public int Speed { get; set; } = 1;
        public bool AutoBattle { get; set; }

        internal void Validate()
        {
            if (Config == null) throw new ArgumentException("config is null");
            Config.Validate();
            if (AutoBattlePolicy == null) throw new ArgumentException("autoBattlePolicy is null");

            if (Array.IndexOf(Config.SpeedOptions, Speed) < 0) throw new ArgumentException("speed is not in speedOptions");
            if (Player == null) throw new ArgumentException("player is null");
            ValidateUnit(Player, UnitType.Player);

            if (Enemies == null || Enemies.Count == 0 || Enemies.Count > Config.MaxEnemies)
            {
                throw new ArgumentException("enemies count must be between 1 and " + Config.MaxEnemies);
            }

            var slots = new HashSet<int>();
            foreach (var enemy in Enemies)
            {
                if (enemy == null) throw new ArgumentException("enemies has a null entry");
                if (enemy.UnitType == UnitType.Player || !Enum.IsDefined(typeof(UnitType), enemy.UnitType))
                {
                    throw new ArgumentException("unitType of an enemy cannot be " + enemy.UnitType);
                }

                ValidateUnit(enemy, enemy.UnitType);
                if (!slots.Add(enemy.SlotIndex)) throw new ArgumentException("slotIndex is duplicated");
            }

            if (Companions == null || Companions.Contains(null)) throw new ArgumentException("companions has a null value");
        }

        private static void ValidateUnit(UnitSetup unit, UnitType unitType)
        {
            if (unit.BaseStats == null) throw new ArgumentException("base stats are null");
            if (unit.Modifiers == null || unit.Modifiers.Contains(null)) throw new ArgumentException("modifiers has a null value");
            if (unit.Modifiers.Any(modifier => modifier.Source.Kind == StatSourceKind.Buff))
            {
                throw new ArgumentException("modifier source cannot be Buff before the battle");
            }

            if (unit.SlotIndex < 0) throw new ArgumentException("slotIndex is negative");
            if (unit.InitialShield < 0) throw new ArgumentException("initialShield is negative");

            if (unit.Skills == null || unit.Skills.Contains(null)) throw new ArgumentException("skills has a null value");
            var hasSkills = unit.Skills.Count > 0;
            if (unitType == UnitType.Normal && hasSkills) throw new ArgumentException("skills is not allowed for a Normal unit");

            var needsEnergy = unitType == UnitType.Player || unitType == UnitType.Boss || (unitType == UnitType.Elite && hasSkills);
            if (needsEnergy && unit.InitialEnergy == null) throw new ArgumentException("initialEnergy is required for " + unitType);
            if (needsEnergy)
            {
                if (unit.InitialEnergy < 0) throw new ArgumentException("initialEnergy is negative");
                if (unit.InitialEnergy > unit.BaseStats[StatType.EnergyMax].Whole) throw new ArgumentException("initialEnergy is greater than EnergyMax");
                return;
            }

            if (unit.InitialEnergy != null) throw new ArgumentException("initialEnergy is not allowed for " + unitType + " without skills");
            foreach (var stat in new[] { StatType.EnergyMax, StatType.EnergyGainPerTurn, StatType.EnergyGainPerBasic })
            {
                if (unit.BaseStats[stat].Tenths != 0) throw new ArgumentException(stat + " must be 0 for " + unitType + " without skills");
            }
        }
    }
}
