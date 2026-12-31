using System;
using System.Collections.Generic;

namespace DungeonGO2.Battle
{
    public sealed class UnitSetup
    {
        public string SourceId { get; set; }
        /// <summary>적에게만 쓴다. 플레이어는 언제나 Player 다.</summary>
        public UnitType UnitType { get; set; }
        public int SlotIndex { get; set; }
        public StatBlock Stats { get; set; }
        /// <summary>에너지가 없는 유닛은 null 이다.</summary>
        public EnergyConfig EnergyConfig { get; set; }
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
            if (unit.Stats == null) throw new ArgumentException("stats is null");
            if (unit.Stats.Hp <= 0) throw new ArgumentException("hp must be 1 or more");
            if (unit.Stats.Atk <= 0) throw new ArgumentException("atk must be 1 or more");
            if (unit.Stats.Spd <= 0) throw new ArgumentException("spd must be 1 or more");
            if (unit.SlotIndex < 0) throw new ArgumentException("slotIndex is negative");

            if (unit.Skills == null || unit.Skills.Contains(null)) throw new ArgumentException("skills has a null value");
            var hasSkills = unit.Skills.Count > 0;
            if (unitType == UnitType.Normal && hasSkills) throw new ArgumentException("skills is not allowed for a Normal unit");

            var needsEnergy = unitType == UnitType.Player || unitType == UnitType.Boss || (unitType == UnitType.Elite && hasSkills);
            if (needsEnergy && unit.EnergyConfig == null) throw new ArgumentException("energy is required for " + unitType);
            if (!needsEnergy && unit.EnergyConfig != null) throw new ArgumentException("energy is not allowed for " + unitType + " without skills");
        }
    }
}
