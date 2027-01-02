using System;
using System.Globalization;

namespace DungeonGO2.Battle
{
    /// <summary>소수 1자리 수. 0.1 단위 정수로 들고 있어 어느 기기에서나 같은 값이다.</summary>
    public readonly struct StatNumber
    {
        /// <summary>하나의 값이 가질 수 있는 가장 큰 크기. 32비트 정수로 쓸 수 있는 범위다.</summary>
        internal const long MaxTenths = int.MaxValue * 10L;

        private StatNumber(long tenths)
        {
            Tenths = tenths;
        }

        /// <summary>0.1 이 몇 개인가. 25.5 는 255 다.</summary>
        public long Tenths { get; }

        /// <summary>내린 정수. 수치형 스탯의 최종값은 이미 정수라 그대로다.</summary>
        public int Whole => checked((int)(Tenths / 10 - (Tenths % 10 < 0 ? 1 : 0)));

        internal bool IsWhole => Tenths % 10 == 0;

        public static StatNumber FromTenths(long tenths)
        {
            if (tenths < -MaxTenths || tenths > MaxTenths) throw new ArgumentException("the stat value is too large");
            return new StatNumber(tenths);
        }

        /// <summary>합에서 나온 값도 하나의 값으로 쓸 때는 범위 안이어야 한다.</summary>
        internal StatNumber InRange() => FromTenths(Tenths);

        public static implicit operator StatNumber(int value) => FromTenths(value * 10L);

        /// <summary>보정을 모은 합. 값 하나의 범위를 넘을 수 있다.</summary>
        internal static StatNumber Sum(StatNumber a, StatNumber b) => new StatNumber(checked(a.Tenths + b.Tenths));

        public override string ToString()
        {
            var size = Math.Abs(Tenths);
            var text = (Tenths < 0 ? "-" : "") + (size / 10).ToString(CultureInfo.InvariantCulture);
            return size % 10 == 0 ? text : text + "." + (size % 10).ToString(CultureInfo.InvariantCulture);
        }
    }
}
