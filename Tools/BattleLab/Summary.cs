using System;
using System.Collections.Generic;
using System.Linq;
using DungeonGO2.Battle;

namespace DungeonGO2.BattleLab
{
    /// <summary>한 판 묶음(전투 하나 × 플레이 방식 하나)의 숫자. 결과 배열의 순서만 보므로 병렬로 돌려도 같다.</summary>
    internal sealed class Summary
    {
        /// <summary>정규분포에서 양쪽 95% 의 z 값.</summary>
        public const double Z95 = 1.959963984540054;

        public Summary(string battle, string style, IReadOnlyList<GameResult> games)
        {
            Battle = battle;
            Style = style;
            Games = games;
            Count = games.Count;
            Wins = games.Count(game => game.Outcome == Outcome.Win);
            PlayerDied = games.Count(game => game.Outcome == Outcome.Lose && game.Reason == EndReason.PlayerDied);
            RoundLimit = games.Count(game => game.Outcome == Outcome.Lose && game.Reason == EndReason.RoundLimit);
            Unfinished = games.Count(game => game.Outcome == Outcome.Unfinished);
            Errors = games.Count(game => game.Outcome == Outcome.Error);
            FirstError = games.FirstOrDefault(game => game.Error != null)?.Error;
            (WinLow, WinHigh) = Wilson(Wins, Count);

            var rounds = games.Where(game => game.Outcome == Outcome.Win || game.Outcome == Outcome.Lose).Select(game => game.Rounds).ToList();
            RoundsMean = Mean(rounds);
            RoundsMedian = Percentile(rounds, 50);
            RoundsP10 = Percentile(rounds, 10);
            RoundsP90 = Percentile(rounds, 90);

            var won = games.Where(game => game.Outcome == Outcome.Win).ToList();
            WinRoundsMean = Mean(won.Select(game => game.Rounds).ToList());
            WinHpMean = Mean(won.Select(game => game.PlayerHp).ToList());
            WinHpPercentMean = Mean(won.Select(game => 100.0 * game.PlayerHp / game.PlayerMaxHp).ToList());
            WinHpMedian = Percentile(won.Select(game => game.PlayerHp).ToList(), 50);
        }

        public string Battle { get; }
        public string Style { get; }
        public IReadOnlyList<GameResult> Games { get; }
        public int Count { get; }
        public int Wins { get; }
        public int PlayerDied { get; }
        public int RoundLimit { get; }
        public int Unfinished { get; }
        public int Errors { get; }
        public string FirstError { get; }
        public double WinRate => Count == 0 ? 0 : (double)Wins / Count;
        public double WinLow { get; }
        public double WinHigh { get; }
        /// <summary>끝난 판(승·패)의 라운드. 끝난 판이 없으면 null 이다.</summary>
        public double? RoundsMean { get; }
        public int? RoundsMedian { get; }
        public int? RoundsP10 { get; }
        public int? RoundsP90 { get; }
        /// <summary>이긴 판만 본다. 이긴 판이 없으면 null 이다.</summary>
        public double? WinRoundsMean { get; }
        public double? WinHpMean { get; }
        public double? WinHpPercentMean { get; }
        public int? WinHpMedian { get; }

        /// <summary>승률의 95% 윌슨 구간. 판 수가 적거나 승률이 0·100% 에 가까워도 구간이 0~1 을 넘지 않는다.</summary>
        public static (double Low, double High) Wilson(int wins, int count)
        {
            if (count == 0) return (0, 1);

            var p = (double)wins / count;
            var z2 = Z95 * Z95;
            var center = (p + z2 / (2 * count)) / (1 + z2 / count);
            var half = Z95 * Math.Sqrt(p * (1 - p) / count + z2 / (4.0 * count * count)) / (1 + z2 / count);
            return (Math.Max(0, center - half), Math.Min(1, center + half));
        }

        private static double? Mean(IReadOnlyList<int> values) => values.Count == 0 ? (double?)null : values.Average();

        private static double? Mean(IReadOnlyList<double> values) => values.Count == 0 ? (double?)null : values.Average();

        /// <summary>가장 가까운 순위 방식. 정렬한 값 중 하나를 그대로 준다.</summary>
        internal static int? Percentile(IReadOnlyList<int> values, int percent)
        {
            if (values.Count == 0) return null;

            var sorted = values.OrderBy(value => value).ToList();
            var rank = (int)Math.Ceiling(percent / 100.0 * sorted.Count);
            return sorted[Math.Max(0, rank - 1)];
        }
    }

    /// <summary>같은 시드 묶음을 두 방식으로 돌린 것의 짝 비교. B 에서 A 를 뺀다.</summary>
    internal sealed class Comparison
    {
        public Comparison(Summary a, Summary b)
        {
            if (a.Count != b.Count || a.Games.Zip(b.Games, (x, y) => x.Seed != y.Seed).Any(differs => differs))
            {
                throw new ArgumentException("a comparison needs the same seeds in the same order");
            }

            A = a;
            B = b;
            var pairs = a.Games.Zip(b.Games, (x, y) => (A: x, B: y)).ToList();
            BothWin = pairs.Count(pair => pair.A.Outcome == Outcome.Win && pair.B.Outcome == Outcome.Win);
            OnlyA = pairs.Count(pair => pair.A.Outcome == Outcome.Win && pair.B.Outcome != Outcome.Win);
            OnlyB = pairs.Count(pair => pair.A.Outcome != Outcome.Win && pair.B.Outcome == Outcome.Win);
            Neither = pairs.Count - BothWin - OnlyA - OnlyB;

            // 판마다의 차이(-1, 0, 1)의 평균과 그 95% 구간. 같은 시드라 판의 운이 빠진다.
            var n = pairs.Count;
            WinDiff = n == 0 ? 0 : (double)(OnlyB - OnlyA) / n;
            if (n > 1)
            {
                var sumSquares = OnlyA * Math.Pow(-1 - WinDiff, 2) + OnlyB * Math.Pow(1 - WinDiff, 2) + (BothWin + Neither) * Math.Pow(WinDiff, 2);
                var half = Summary.Z95 * Math.Sqrt(sumSquares / (n - 1) / n);
                WinDiffLow = WinDiff - half;
                WinDiffHigh = WinDiff + half;
            }
            else
            {
                WinDiffLow = -1;
                WinDiffHigh = 1;
            }

            var bothWon = pairs.Where(pair => pair.A.Outcome == Outcome.Win && pair.B.Outcome == Outcome.Win).ToList();
            HpDiffWhenBothWin = bothWon.Count == 0 ? (double?)null : bothWon.Average(pair => (double)(pair.B.PlayerHp - pair.A.PlayerHp));
            RoundDiffWhenBothWin = bothWon.Count == 0 ? (double?)null : bothWon.Average(pair => (double)(pair.B.Rounds - pair.A.Rounds));
        }

        public Summary A { get; }
        public Summary B { get; }
        public int BothWin { get; }
        public int OnlyA { get; }
        public int OnlyB { get; }
        public int Neither { get; }
        public double WinDiff { get; }
        public double WinDiffLow { get; }
        public double WinDiffHigh { get; }
        public double? HpDiffWhenBothWin { get; }
        public double? RoundDiffWhenBothWin { get; }
    }
}
