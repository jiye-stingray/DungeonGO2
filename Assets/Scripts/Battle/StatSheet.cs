using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Numerics;

namespace DungeonGO2.Battle
{
    /// <summary>스탯 하나의 최종값과, 그 값이 어디서 왔는지.</summary>
    public sealed class StatBreakdown
    {
        internal StatBreakdown(StatType stat, StatNumber baseValue, IEnumerable<StatModifier> modifiers, StatRange range)
        {
            var own = modifiers.Where(modifier => modifier.Stat == stat).ToList();
            Stat = stat;
            Base = baseValue;
            FlatBySource = SumBySource(own, ModifierKind.Flat);
            PercentBySource = SumBySource(own, ModifierKind.Percent);

            var sum = Total(FlatBySource) + baseValue.Tenths;
            var raw = stat.IsPercent() ? sum : Multiply(sum, 1000 + Total(PercentBySource));
            if (raw < range.Min.Tenths) Final = range.Min;
            else if (raw > range.Max.Tenths) Final = range.Max;
            else Final = StatNumber.FromTenths((long)raw);
            Clamped = raw != Final.Tenths;
        }

        public StatType Stat { get; }
        public StatNumber Base { get; }
        /// <summary>보정이 있는 출처만 있다.</summary>
        public IReadOnlyDictionary<StatSourceKind, StatNumber> FlatBySource { get; }
        public IReadOnlyDictionary<StatSourceKind, StatNumber> PercentBySource { get; }
        public StatNumber Final { get; }
        /// <summary>상한이나 하한에서 잘렸는가.</summary>
        public bool Clamped { get; }

        private static IReadOnlyDictionary<StatSourceKind, StatNumber> SumBySource(IEnumerable<StatModifier> modifiers, ModifierKind kind)
        {
            var sums = modifiers
                .Where(modifier => modifier.Kind == kind)
                .GroupBy(modifier => modifier.Source.Kind)
                .ToDictionary(group => group.Key, group => group.Select(modifier => modifier.Value).Aggregate(StatNumber.Sum));
            return new ReadOnlyDictionary<StatSourceKind, StatNumber>(sums);
        }

        private static long Total(IReadOnlyDictionary<StatSourceKind, StatNumber> sums) => sums.Values.Sum(value => value.Tenths);

        /// <summary>0.1 단위인 두 층을 곱해 1 단위로 내린다. layer 는 1000 이 100% 다.</summary>
        private static BigInteger Multiply(long sum, long layer)
        {
            // 둘 다 음수면 곱이 양수가 되므로 음수로 둔다. 하한에서 잘린다.
            var product = BigInteger.Multiply(sum, layer);
            if (sum < 0 && layer < 0) product = -product;

            var whole = BigInteger.DivRem(product, 10000, out var rest);
            if (rest.Sign < 0) whole -= 1;
            return whole * 10;
        }
    }

    /// <summary>기본값과 보정 목록, 거기서 나온 최종 스탯. 만든 뒤 바뀌지 않는다.</summary>
    public sealed class StatSheet
    {
        private readonly StatBlock _base;
        private readonly IReadOnlyList<StatModifier> _modifiers;
        private readonly StatLimits _limits;
        private readonly StatBreakdown[] _breakdowns;

        public StatSheet(StatBlock baseStats, IEnumerable<StatModifier> modifiers, StatLimits limits)
        {
            _base = baseStats ?? throw new ArgumentException("base stats are null");
            _modifiers = modifiers?.ToList() ?? throw new ArgumentException("modifiers are null");
            _limits = limits ?? throw new ArgumentException("statLimits is null");
            if (_modifiers.Contains(null)) throw new ArgumentException("modifiers has a null value");

            foreach (var stat in StatTypes.All)
            {
                if (!limits[stat].Contains(_base[stat])) throw new ArgumentException("base " + stat + " is out of range: " + _base[stat]);
            }

            _breakdowns = StatTypes.All.Select(stat => new StatBreakdown(stat, _base[stat], _modifiers, limits[stat])).ToArray();
            Final = new StatBlock(stat => Breakdown(stat).Final);
        }

        public StatBlock Final { get; }

        public StatBreakdown Breakdown(StatType stat) => _breakdowns[(int)stat];

        /// <summary>보정을 더 붙인 새 스탯.</summary>
        internal StatSheet With(IEnumerable<StatModifier> more) => new StatSheet(_base, _modifiers.Concat(more), _limits);
    }
}
