using System;
using System.Numerics;

namespace DungeonGO2.Battle
{
    /// <summary>0 이상의 정확한 분수. 식의 끝에서 한 번만 내릴 수 있게 중간 값을 그대로 들고 간다.</summary>
    internal readonly struct Fraction
    {
        private readonly BigInteger _numerator;
        private readonly BigInteger _denominator;

        public Fraction(BigInteger numerator, BigInteger denominator)
        {
            _numerator = numerator;
            _denominator = denominator;
        }

        /// <summary>0.1% 단위의 배율. 0 아래로는 내려가지 않는다.</summary>
        public static Fraction Percent(long tenths) => new Fraction(Math.Max(0, tenths), 1000);

        public static Fraction operator *(Fraction a, Fraction b)
        {
            return new Fraction(a._numerator * b._numerator, a._denominator * b._denominator);
        }

        public int CutToInt() => (int)BigInteger.Min(int.MaxValue, _numerator / _denominator);

        public StatNumber CutToTenths() => Tenths(_numerator * 10 / _denominator);

        public StatNumber RoundToPercent() => Tenths((_numerator * 2000 + _denominator) / (_denominator * 2));

        private static StatNumber Tenths(BigInteger tenths) => StatNumber.FromTenths((long)BigInteger.Min(StatNumber.MaxTenths, tenths));
    }
}
