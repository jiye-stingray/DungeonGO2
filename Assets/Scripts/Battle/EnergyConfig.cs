using System;

namespace DungeonGO2.Battle
{
    public sealed class EnergyConfig
    {
        public EnergyConfig(int maxEnergy, int initialEnergy, int gainPerTurn, int gainPerBasicAttack)
        {
            if (maxEnergy < 0) throw new ArgumentException("maxEnergy is negative");
            if (initialEnergy < 0) throw new ArgumentException("initialEnergy is negative");
            if (gainPerTurn < 0) throw new ArgumentException("gainPerTurn is negative");
            if (gainPerBasicAttack < 0) throw new ArgumentException("gainPerBasicAttack is negative");
            if (initialEnergy > maxEnergy) throw new ArgumentException("initialEnergy is greater than maxEnergy");

            MaxEnergy = maxEnergy;
            InitialEnergy = initialEnergy;
            GainPerTurn = gainPerTurn;
            GainPerBasicAttack = gainPerBasicAttack;
        }

        public int MaxEnergy { get; }
        public int InitialEnergy { get; }
        public int GainPerTurn { get; }
        public int GainPerBasicAttack { get; }
    }
}
