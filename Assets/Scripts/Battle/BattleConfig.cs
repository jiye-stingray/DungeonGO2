using System;

namespace DungeonGO2.Battle
{
    public sealed class BattleConfig
    {
        public int MaxEnemies { get; set; }
        public int MaxRounds { get; set; }
        public int[] SpeedOptions { get; set; }
        public StatLimits StatLimits { get; set; }
        public DamageConfig Damage { get; set; }

        internal void Validate()
        {
            if (MaxEnemies <= 0) throw new ArgumentException("maxEnemies must be 1 or more");
            if (MaxRounds <= 0) throw new ArgumentException("maxRounds must be 1 or more");
            if (SpeedOptions == null || SpeedOptions.Length == 0) throw new ArgumentException("speedOptions is empty");
            if (StatLimits == null) throw new ArgumentException("statLimits is null");
            if (Damage == null) throw new ArgumentException("damage is null");
        }
    }
}
