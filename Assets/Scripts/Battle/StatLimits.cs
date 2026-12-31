using System;
using System.Linq;

namespace DungeonGO2.Battle
{
    /// <summary>최종값의 하한과 상한.</summary>
    public readonly struct StatRange
    {
        /// <summary>max 가 없으면 상한이 없는 스탯이다. 32비트 정수의 끝에서만 자른다.</summary>
        public StatRange(StatNumber min, StatNumber? max)
        {
            Min = min.InRange();
            Max = (max ?? int.MaxValue).InRange();
        }

        public StatNumber Min { get; }
        public StatNumber Max { get; }

        public bool Contains(StatNumber value) => Min.Tenths <= value.Tenths && value.Tenths <= Max.Tenths;
    }

    /// <summary>스탯 17개의 하한과 상한.</summary>
    public sealed class StatLimits
    {
        private readonly StatRange[] _ranges;

        public StatLimits(Func<StatType, StatRange> range)
        {
            if (range == null) throw new ArgumentNullException(nameof(range));
            _ranges = StatTypes.All.Select(range).ToArray();

            foreach (var stat in StatTypes.All)
            {
                var limits = this[stat];
                if (limits.Min.Tenths > limits.Max.Tenths) throw new ArgumentException("min of " + stat + " is greater than max");
                if (stat.IsPercent()) continue;
                if (!limits.Min.IsWhole || !limits.Max.IsWhole) throw new ArgumentException("limits of " + stat + " must be whole numbers");
                if (limits.Min.Tenths < 0) throw new ArgumentException("min of " + stat + " is negative");
            }

            foreach (var stat in new[] { StatType.Hp, StatType.Atk, StatType.Def, StatType.Spd })
            {
                if (this[stat].Min.Whole < 1) throw new ArgumentException("min of " + stat + " must be 1 or more");
            }
        }

        public StatRange this[StatType stat] => _ranges[(int)stat];
    }
}
