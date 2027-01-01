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
            var finished = games.Where(game => game.Finished).ToList();
            Finished = finished.Count;
            if (Finished > 0)
            {
                var (low, high) = Wilson(Wins, Finished);
                WinLow = low;
                WinHigh = high;
            }

            var rounds = finished.Select(game => game.Rounds).ToList();
            RoundsMean = Mean(rounds);
            RoundsMedian = Percentile(rounds, 50);
            RoundsP10 = Percentile(rounds, 10);
            RoundsP90 = Percentile(rounds, 90);

            var won = games.Where(game => game.Outcome == Outcome.Win).ToList();
            WinRoundsMean = Mean(won.Select(game => game.Rounds).ToList());
            WinHpMean = Mean(won.Select(game => game.PlayerHp).ToList());
            WinHpPercentMean = Mean(won.Select(game => 100.0 * game.PlayerHp / game.PlayerMaxHp).ToList());
            WinHpMedian = Percentile(won.Select(game => game.PlayerHp).ToList(), 50);
            HealsMean = Mean(finished.Select(game => game.Heals).ToList());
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
        /// <summary>승패가 난 판. 승률과 라운드는 이 판들만 본다. 멈춘 판과 예외 난 판은 따로 센다.</summary>
        public int Finished { get; }
        /// <summary>끝난 판이 없으면 null 이다.</summary>
        public double? WinRate => Finished == 0 ? (double?)null : (double)Wins / Finished;
        public double? WinLow { get; }
        public double? WinHigh { get; }
        /// <summary>끝난 판이 없으면 null 이다.</summary>
        public double? RoundsMean { get; }
        public int? RoundsMedian { get; }
        public int? RoundsP10 { get; }
        public int? RoundsP90 { get; }
        /// <summary>이긴 판만 본다. 이긴 판이 없으면 null 이다.</summary>
        public double? WinRoundsMean { get; }
        public double? WinHpMean { get; }
        public double? WinHpPercentMean { get; }
        public int? WinHpMedian { get; }
        /// <summary>승패가 난 판에서 플레이어가 회복 스킬을 쓴 평균 횟수. 끝난 판이 없으면 null 이다.</summary>
        public double? HealsMean { get; }

        /// <summary>승률의 95% 윌슨 구간. 판 수가 적거나 승률이 0·100% 에 가까워도 구간이 0~1 을 넘지 않는다.</summary>
        public static (double Low, double High) Wilson(int wins, int count)
        {
            if (count <= 0) throw new ArgumentException("count must be 1 or more");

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

    /// <summary>
    /// 같은 시드 묶음을 두 방식으로 돌린 것의 짝 비교. B 에서 A 를 뺀다. 두 방식 모두 승패가 난 시드만 짝으로 본다.
    /// 같은 시드에서 시작해도 행동이 갈리면 그 뒤로 뽑는 난수의 쓰임이 달라지므로, 운이 같아지는 것은 갈리기 전까지다.
    /// </summary>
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
            var pairs = a.Games.Zip(b.Games, (x, y) => (A: x, B: y)).Where(pair => pair.A.Finished && pair.B.Finished).ToList();
            Pairs = pairs.Count;
            BothWin = pairs.Count(pair => pair.A.Outcome == Outcome.Win && pair.B.Outcome == Outcome.Win);
            OnlyA = pairs.Count(pair => pair.A.Outcome == Outcome.Win && pair.B.Outcome != Outcome.Win);
            OnlyB = pairs.Count(pair => pair.A.Outcome != Outcome.Win && pair.B.Outcome == Outcome.Win);
            Neither = pairs.Count - BothWin - OnlyA - OnlyB;

            // 승률 차는 시드마다의 차이(-1, 0, 1)의 평균이다. 95% 구간은 Agresti-Min 방식으로, 네 칸에 0.5 씩 더해
            // 정규 근사한다. 두 방식의 승패가 모두 같아도 판 수가 적으면 구간이 넓게 나온다.
            var n = pairs.Count;
            if (n > 0)
            {
                WinDiff = (double)(OnlyB - OnlyA) / n;
                var adjusted = n + 2.0;
                var onlyA = OnlyA + 0.5;
                var onlyB = OnlyB + 0.5;
                var center = (onlyB - onlyA) / adjusted;
                var half = Summary.Z95 * Math.Sqrt((onlyA + onlyB - adjusted * center * center) / (adjusted * adjusted));
                WinDiffLow = Math.Max(-1, center - half);
                WinDiffHigh = Math.Min(1, center + half);
            }

            var bothWon = pairs.Where(pair => pair.A.Outcome == Outcome.Win && pair.B.Outcome == Outcome.Win).ToList();
            HpDiffWhenBothWin = bothWon.Count == 0 ? (double?)null : bothWon.Average(pair => (double)(pair.B.PlayerHp - pair.A.PlayerHp));
            RoundDiffWhenBothWin = bothWon.Count == 0 ? (double?)null : bothWon.Average(pair => (double)(pair.B.Rounds - pair.A.Rounds));
        }

        public Summary A { get; }
        public Summary B { get; }
        /// <summary>두 방식 모두 승패가 난 시드 수.</summary>
        public int Pairs { get; }
        public int BothWin { get; }
        public int OnlyA { get; }
        public int OnlyB { get; }
        public int Neither { get; }
        /// <summary>짝이 없으면 null 이다.</summary>
        public double? WinDiff { get; }
        public double? WinDiffLow { get; }
        public double? WinDiffHigh { get; }
        public double? HpDiffWhenBothWin { get; }
        public double? RoundDiffWhenBothWin { get; }
    }
}
