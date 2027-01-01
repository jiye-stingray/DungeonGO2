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
        public string Statuses { get; set; } = Path.Combine(AppContext.BaseDirectory, "statuses.json");
        public string Skills { get; set; } = Path.Combine(AppContext.BaseDirectory, "skills.json");
        public int Games { get; set; } = 1000;
        public int Seed { get; set; } = 1;
        /// <summary>첫 방식이 비교의 기준이다.</summary>
        public List<PolicyChoice> Policies { get; } = new List<PolicyChoice>();
        public int Threads { get; set; } = Environment.ProcessorCount;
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
        /// 판마다 파일을 다시 읽으므로, 시작할 때 설정, 상태, 스킬, 전투 파일을 임시 폴더에 복사해 그것만 읽는다. 도는 중에 원본이 바뀌어도 섞이지 않는다.
        /// </summary>
        public static LabReport Run(Options options)
        {
            var snapshot = Directory.CreateTempSubdirectory("battlelab-");
            try
            {
                // 판을 돌리기 전에 모든 입력을 확인하고 복사한다. 오류 문구에 원래 경로가 나오게 원본으로 먼저 확인한다.
                var config = Copy(options.Config, snapshot, "config.json");
                var statuses = Copy(options.Statuses, snapshot, "statuses.json");
                var skills = Copy(options.Skills, snapshot, "skills.json");
                var inputs = new List<(string Name, Func<int, BattleSetup> Load)>();
                for (var i = 0; i < options.Battles.Count; i++)
                {
                    BattleFiles.Load(options.Config, options.Statuses, options.Skills, options.Battles[i], options.Seed);
                    var battlePath = Copy(options.Battles[i], snapshot, "battle-" + i + ".json");
                    Func<int, BattleSetup> load = seed => BattleFiles.LoadSetup(config, statuses, skills, battlePath, seed);
                    foreach (var policy in options.Policies) Create(load, policy)(options.Seed);
                    inputs.Add((DisplayName(options.Battles[i]), load));
                }

                var summaries = new List<Summary>();
                var comparisons = new List<Comparison>();
                foreach (var input in inputs)
                {
                    var perPolicy = options.Policies.Select(policy => new Summary(input.Name, policy.Name, Play(options, Create(input.Load, policy), policy))).ToList();
                    summaries.AddRange(perPolicy);
                    comparisons.AddRange(perPolicy.Skip(1).Select(other => new Comparison(perPolicy[0], other)));
                }

                return new LabReport(options, summaries, comparisons);
            }
            finally
            {
                snapshot.Delete(true);
            }
        }

        /// <summary>방식이 바꾼 자동전투 정책으로 판을 만든다.</summary>
        internal static Func<int, BattleSimulation> Create(Func<int, BattleSetup> load, PolicyChoice policy)
        {
            return seed =>
            {
                var setup = load(seed);
                setup.AutoBattlePolicy = policy.Policy(setup.AutoBattlePolicy);
                return BattleFiles.Start(setup);
            };
        }

        /// <summary>읽지 못하는 파일은 BattleFiles 와 같은 꼴의 ArgumentException 이다.</summary>
        private static string Copy(string path, DirectoryInfo folder, string name)
        {
            var copy = Path.Combine(folder.FullName, name);
            try
            {
                File.Copy(path, copy);
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                throw new ArgumentException(path + ": " + e.Message);
            }

            return copy;
        }

        /// <summary>표와 CSV 에 쓰는 전투 이름. 파일 이름에서 확장자를 뺀 것이다.</summary>
        public static string DisplayName(string battlePath) => Path.GetFileNameWithoutExtension(battlePath);

        private static GameResult[] Play(Options options, Func<int, BattleSimulation> create, PolicyChoice policy) =>
            Play(options.Seed, options.Games, options.Threads, options.StepLimit, create, policy.Create);

        /// <summary>시드 firstSeed 부터 games 판을 병렬로 돌린다. 결과는 시드 순서의 자리에 넣으므로 스레드 수와 상관없이 같다. 플레이 방식은 스레드마다 하나 만든다.</summary>
        internal static GameResult[] Play(int firstSeed, int games, int threads, int stepLimit, Func<int, BattleSimulation> create, Func<PlayStyle> style)
        {
            var results = new GameResult[games];
            Parallel.For(0, games, new ParallelOptions { MaxDegreeOfParallelism = threads },
                style,
                (i, _, own) =>
                {
                    results[i] = GameRunner.Play(create, own, firstSeed + i, stepLimit);
                    return own;
                },
                _ => { });
            return results;
        }
    }
}
