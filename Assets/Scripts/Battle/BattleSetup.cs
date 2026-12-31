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
        public int? Energy { get; set; }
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
        public int Speed { get; set; } = 1;
        public bool AutoBattle { get; set; }

        internal void Validate()
        {
            if (Config == null) throw new ArgumentException("config is null");
            Config.Validate();

            if (Array.IndexOf(Config.SpeedOptions, Speed) < 0) throw new ArgumentException("speed is not in speedOptions");
            if (Player == null) throw new ArgumentException("player is null");
            ValidateUnit(Player);

            if (Enemies == null || Enemies.Count == 0 || Enemies.Count > Config.MaxEnemies)
            {
                throw new ArgumentException("enemies count must be between 1 and " + Config.MaxEnemies);
            }

            var slots = new HashSet<int>();
            foreach (var enemy in Enemies)
            {
                if (enemy == null) throw new ArgumentException("enemies has a null entry");
                ValidateUnit(enemy);
                if (enemy.UnitType == UnitType.Player) throw new ArgumentException("unitType of an enemy is Player");
                if (!slots.Add(enemy.SlotIndex)) throw new ArgumentException("slotIndex is duplicated");
            }

            if (Companions == null || Companions.Contains(null)) throw new ArgumentException("companions has a null value");
        }

        private static void ValidateUnit(UnitSetup unit)
        {
            if (unit.Stats == null) throw new ArgumentException("stats is null");
            if (unit.Stats.Hp <= 0) throw new ArgumentException("hp must be 1 or more");
            if (unit.Stats.Atk <= 0) throw new ArgumentException("atk must be 1 or more");
            if (unit.Stats.Spd <= 0) throw new ArgumentException("spd must be 1 or more");
            if (unit.SlotIndex < 0) throw new ArgumentException("slotIndex is negative");
        }
    }
}
