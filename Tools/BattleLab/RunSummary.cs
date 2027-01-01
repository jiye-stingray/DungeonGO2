using System;
using System.Collections.Generic;
using System.Linq;
using DungeonGO2.Run;

namespace DungeonGO2.BattleLab
{
    /// <summary>방법 하나로 돌린 런 묶음의 숫자. 결과 배열의 순서만 보므로 병렬로 돌려도 같다.</summary>
    internal sealed class RunSummary
    {
        public RunSummary(string picker, string play, RunData data, IReadOnlyList<RunResult> runs)
        {
            Picker = picker;
            Play = play;
            Runs = runs;
            Wins = runs.Count(run => run.Outcome == Outcome.Win);
            Unfinished = runs.Count(run => run.Outcome == Outcome.Unfinished);
            Errors = runs.Count(run => run.Outcome == Outcome.Error);
            FirstError = runs.FirstOrDefault(run => run.Error != null)?.Error;
            var finished = runs.Where(run => run.Finished).ToList();
            Finished = finished.Count;
            if (Finished > 0)
            {
                var (low, high) = Summary.Wilson(Wins, Finished);
                WinLow = low;
                WinHigh = high;
                PicksMean = finished.Average(run => (double)run.Offers.Count);
                EvolvedMean = finished.Average(run => (double)run.Evolved);
                RoundsMean = finished.Average(run => (double)run.Battles.Sum(battle => battle.Rounds));
            }

            var won = finished.Where(run => run.Outcome == Outcome.Win).ToList();
            if (won.Count > 0) WinHpPercentMean = won.Average(run => 100.0 * run.Battles[run.Battles.Count - 1].HpLeft / run.Battles[run.Battles.Count - 1].MaxHp);

            LostAt = Enumerable.Range(1, data.BattleCount).Select(battle => finished.Count(run => run.LostAt == battle)).ToList();
            Cards = data.Catalog.Augments.Select(card => new CardSummary(card, finished)).ToList();
        }

        public string Picker { get; }
        public string Play { get; }
        /// <summary>비교 표에 쓰는 이름. 방법/방식이다.</summary>
        public string Label => Picker + "/" + Play;
        public IReadOnlyList<RunResult> Runs { get; }
        public int Wins { get; }
        public int Unfinished { get; }
        public int Errors { get; }
        public string FirstError { get; }
        /// <summary>끝까지 간 런(이기거나 진 런). 승률과 카드 숫자는 이 런들만 본다.</summary>
        public int Finished { get; }
        public double? WinRate => Finished == 0 ? (double?)null : (double)Wins / Finished;
        public double? WinLow { get; }
        public double? WinHigh { get; }
        /// <summary>판마다 그 판에서 진 런 수. 0 번 자리가 1판이다.</summary>
        public IReadOnlyList<int> LostAt { get; }
        public double? PicksMean { get; }
        public double? EvolvedMean { get; }
        /// <summary>끝까지 간 런의 판 라운드를 모두 더한 것의 평균.</summary>
        public double? RoundsMean { get; }
        /// <summary>이긴 런이 마지막 판을 끝낸 HP 의 최대 HP 대비 평균(%). 이긴 런이 없으면 null 이다.</summary>
        public double? WinHpPercentMean { get; }
        /// <summary>카드 묶음의 순서.</summary>
        public IReadOnlyList<CardSummary> Cards { get; }
    }

    /// <summary>
    /// 카드 하나의 숫자. 끝까지 간 런만 본다.
    /// "골랐을 때의 승률"은 오래 산 런일수록 3택을 많이 보고 카드를 많이 고르는 쏠림을 그대로 가진다.
    /// 그래서 그 카드가 런에서 처음 나온 3택에서 고른 런과 고르지 않은 런을 나누고, 처음 나온 3택 번호가 같은 런끼리만 견준다.
    /// 두 묶음 모두 그 3택까지 살아남았고 같은 판 뒤의 같은 보장을 받았다. 번호마다의 승률 차를 묶음 크기로 무게를 주어 합친다.
    /// random 방법에서는 고르는 것이 무작위라 이 차가 "그 카드를 고른 효과"의 추정이다. grade·tag 는 함께 나온 카드가 고르는 것을 정해 효과로 읽을 수 없다.
    /// </summary>
    internal sealed class CardSummary
    {
        public CardSummary(AugmentDef card, IReadOnlyList<RunResult> finished)
        {
            Card = card;
            var offers = finished.SelectMany(run => run.Offers).Where(offer => offer.Ids.Contains(card.Id)).ToList();
            Offered = offers.Count;
            Picked = offers.Count(offer => offer.PickedId == card.Id);

            var picked = finished.Where(run => run.Offers.Any(offer => offer.PickedId == card.Id)).ToList();
            RunsPicked = picked.Count;
            if (RunsPicked > 0) WinIfPicked = (double)picked.Count(run => run.Outcome == Outcome.Win) / RunsPicked;
            if (RunsPicked > 0 && card.IsSkill) UsesPerRun = picked.Average(run => run.Uses.TryGetValue(card.Id, out var uses) ? uses : 0);

            var firsts = finished
                .Select(run => (Run: run, First: run.Offers.FirstOrDefault(offer => offer.Ids.Contains(card.Id))))
                .Where(pair => pair.First != null)
                .Select(pair => (Stratum: pair.First.OfferIndex, Took: pair.First.PickedId == card.Id, Won: pair.Run.Outcome == Outcome.Win))
                .ToList();
            var strata = firsts.GroupBy(first => first.Stratum)
                .Select(group => new Stratum(group.Count(first => first.Took), group.Count(first => first.Took && first.Won),
                    group.Count(first => !first.Took), group.Count(first => !first.Took && first.Won)))
                .Where(stratum => stratum.Took > 0 && stratum.Left > 0)
                .ToList();
            FirstTook = strata.Sum(stratum => stratum.Took);
            FirstLeft = strata.Sum(stratum => stratum.Left);
            if (strata.Count == 0) return;

            FirstTookWin = (double)strata.Sum(stratum => stratum.TookWins) / FirstTook;
            FirstLeftWin = (double)strata.Sum(stratum => stratum.LeftWins) / FirstLeft;
            var weights = strata.Sum(stratum => stratum.Weight);
            var diff = strata.Sum(stratum => stratum.Weight * stratum.Diff) / weights;
            var half = Summary.Z95 * Math.Sqrt(strata.Sum(stratum => stratum.Weight * stratum.Weight * stratum.Variance)) / weights;
            PickEffect = diff;
            PickEffectLow = Math.Max(-1, diff - half);
            PickEffectHigh = Math.Min(1, diff + half);
        }

        public AugmentDef Card { get; }
        /// <summary>이 카드가 나온 3택 수. 한 런에서 여러 번 나오면 그만큼 센다.</summary>
        public int Offered { get; }
        /// <summary>이 카드를 고른 3택 수. 레벨업으로 다시 고른 것도 센다.</summary>
        public int Picked { get; }
        public double? PickRate => Offered == 0 ? (double?)null : (double)Picked / Offered;
        /// <summary>이 카드를 한 번이라도 고른 런 수.</summary>
        public int RunsPicked { get; }
        /// <summary>이 카드를 한 번이라도 고른 런의 승률. 오래 산 런 쪽으로 쏠린 날것이다.</summary>
        public double? WinIfPicked { get; }
        /// <summary>고른 런에서 이 카드의 스킬이 전투에서 쓰이거나 발동한 평균 횟수. 스킬이 없는 스탯 카드와 고른 런이 없는 카드는 null 이다.</summary>
        public double? UsesPerRun { get; }
        /// <summary>처음 나온 3택에서 고른 런 수. 견줄 상대가 있는 3택 번호의 것만 센다.</summary>
        public int FirstTook { get; }
        public int FirstLeft { get; }
        public double? FirstTookWin { get; }
        public double? FirstLeftWin { get; }
        /// <summary>처음 나온 3택에서 고른 런과 고르지 않은 런의 승률 차(3택 번호별로 나눠 합친 것). 견줄 상대가 없으면 null 이다.</summary>
        public double? PickEffect { get; }
        public double? PickEffectLow { get; }
        public double? PickEffectHigh { get; }

        /// <summary>처음 나온 3택 번호가 같은 런의 묶음. 무게는 두 묶음 크기의 조화 평균 꼴이다.</summary>
        private readonly struct Stratum
        {
            public Stratum(int took, int tookWins, int left, int leftWins)
            {
                Took = took;
                TookWins = tookWins;
                Left = left;
                LeftWins = leftWins;
            }

            public int Took { get; }
            public int TookWins { get; }
            public int Left { get; }
            public int LeftWins { get; }
            private double TookRate => (double)TookWins / Took;
            private double LeftRate => (double)LeftWins / Left;
            public double Diff => TookRate - LeftRate;
            public double Weight => (double)Took * Left / (Took + Left);
            /// <summary>승률이 0 이나 1 이어도 구간이 0 폭이 되지 않게 승패에 0.5 씩 더한 비율로 구한다.</summary>
            public double Variance => Spread(TookWins, Took) + Spread(LeftWins, Left);

            private static double Spread(int wins, int count)
            {
                var rate = (wins + 0.5) / (count + 1);
                return rate * (1 - rate) / count;
            }
        }
    }
}
