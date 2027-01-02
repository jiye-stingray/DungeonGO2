using System;
using System.Linq;

namespace DungeonGO2.Battle
{
    /// <summary>스탯 17개의 값. 만든 뒤 바뀌지 않는다.</summary>
    public sealed class StatBlock
    {
        private readonly StatNumber[] _values;

        /// <summary>value 가 스탯마다의 값을 준다. 17개 모두 한 번씩 묻는다.</summary>
        public StatBlock(Func<StatType, StatNumber> value)
        {
            if (value == null) throw new ArgumentNullException(nameof(value));
            _values = StatTypes.All.Select(stat => value(stat).InRange()).ToArray();
        }

        public StatNumber this[StatType stat] => _values[(int)stat];
    }
}
