using System;

namespace DungeonGO2.Battle
{
    /// <summary>시드 하나로 도는 정수 난수(SplitMix64). 런타임이 달라도 같은 수열이 나온다.</summary>
    public sealed class BattleRandom
    {
        private ulong _state;

        public BattleRandom(int seed)
        {
            _state = unchecked((ulong)seed);
        }

        public ulong Next()
        {
            unchecked
            {
                _state += 0x9E3779B97F4A7C15UL;
                ulong z = _state;
                z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
                z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
                return z ^ (z >> 31);
            }
        }

        /// <summary>min 이상 max 이하의 값.</summary>
        public int Range(int min, int max)
        {
            if (min > max) throw new ArgumentException("min is larger than max");

            ulong count = (ulong)((long)max - min + 1);
            return (int)(min + (long)(Next() % count));
        }
    }
}
