using System;

namespace DungeonGO2.Battle
{
    public sealed class BattleConfig
    {
        public int MaxEnemies { get; set; } = 5;
        public int MaxRounds { get; set; } = 50;
        public int[] SpeedOptions { get; set; } = { 1, 2, 3 };
        public TieBreak TieBreak { get; set; } = TieBreak.AllyFirstThenSlot;

        internal void Validate()
        {
            if (MaxEnemies <= 0) throw new ArgumentException("maxEnemies must be 1 or more");
            if (MaxRounds <= 0) throw new ArgumentException("maxRounds must be 1 or more");
            if (SpeedOptions == null || SpeedOptions.Length == 0) throw new ArgumentException("speedOptions is empty");
        }
    }
}
