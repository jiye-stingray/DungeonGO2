using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using DungeonGO2.Battle;

namespace DungeonGO2.BattleLab
{
    /// <summary>무엇을 몇 판 어떻게 돌릴지. 스레드 수는 결과를 바꾸지 않는다.</summary>
    internal sealed class Options
    {
        public List<string> Battles { get; } = new List<string>();
        public string Config { get; set; } = Path.Combine(AppContext.BaseDirectory, "battle-config.json");
        public int Games { get; set; } = 1000;
        public int Seed { get; set; } = 1;
        /// <summary>첫 방식이 비교의 기준이다.</summary>
        public List<string> Policies { get; } = new List<string>();
        public int Threads { get; set; } = Environment.ProcessorCount;
        public string Format { get; set; } = "table";
        public int StepLimit { get; set; } = 100000;
    }

    /// <summary>한 번 돌린 실험의 결과. 요약은 전투 순서, 방식 순서다.</summary>
    internal sealed class LabReport
    {
        public LabReport(Options options, IReadOnlyList<Summary> summaries, IReadOnlyList<Comparison> comparisons)
        {
            Options = options;
            Summaries = summaries;
            Comparisons = comparisons;
        }

        public Options Options { get; }
        public IReadOnlyList<Summary> Summaries { get; }
        /// <summary>전투마다 첫 방식과 나머지 방식의 짝 비교.</summary>
        public IReadOnlyList<Comparison> Comparisons { get; }
        public int TotalGames => Summaries.Sum(summary => summary.Count);
    }

    internal static class Experiment
    {
        /// <summary>
        /// 전투마다, 방식마다 같은 시드 묶음을 돌린다. 판의 결과는 시드 순서의 자리에 넣으므로 병렬로 돌려도 같다.
        /// 전투 파일이 잘못되었으면 판을 돌리기 전에 ArgumentException 이다.
        /// </summary>
        public static LabReport Run(Options options)
        {
            var summaries = new List<Summary>();
            var comparisons = new List<Comparison>();
            foreach (var battlePath in options.Battles)
            {
                Func<int, BattleSimulation> create = seed => BattleFiles.Load(options.Config, battlePath, seed);
                create(options.Seed);

                var name = DisplayName(battlePath);
                var perPolicy = options.Policies.Select(policy => new Summary(name, policy, Play(options, create, policy))).ToList();
                summaries.AddRange(perPolicy);
                comparisons.AddRange(perPolicy.Skip(1).Select(other => new Comparison(perPolicy[0], other)));
            }

            return new LabReport(options, summaries, comparisons);
        }

        /// <summary>표와 CSV 에 쓰는 전투 이름. 파일 이름에서 확장자를 뺀 것이다.</summary>
        public static string DisplayName(string battlePath) => Path.GetFileNameWithoutExtension(battlePath);

        private static GameResult[] Play(Options options, Func<int, BattleSimulation> create, string policy)
        {
            var games = new GameResult[options.Games];
            Parallel.For(0, options.Games, new ParallelOptions { MaxDegreeOfParallelism = options.Threads },
                () => PlayStyles.Create(policy),
                (i, _, style) =>
                {
                    games[i] = GameRunner.Play(create, style, options.Seed + i, options.StepLimit);
                    return style;
                },
                _ => { });
            return games;
        }
    }
}
