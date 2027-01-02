using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using DungeonGO2.Battle;
using DungeonGO2.Run;

namespace DungeonGO2.BattleLab
{
    /// <summary>런 방식에서 무엇을 몇 번 어떻게 돌릴지. 스레드 수는 결과를 바꾸지 않는다.</summary>
    internal sealed class RunOptions
    {
        public string Run { get; set; }
        public string Config { get; set; } = Path.Combine(AppContext.BaseDirectory, "battle-config.json");
        public string Statuses { get; set; } = Path.Combine(AppContext.BaseDirectory, "statuses.json");
        public string Characters { get; set; } = Path.Combine(AppContext.BaseDirectory, "characters.json");
        public string Pets { get; set; } = Path.Combine(AppContext.BaseDirectory, "pets.json");
        /// <summary>함께 읽는 스킬 파일. 카드의 스킬과 진화한 스킬도 여기서 찾는다.</summary>
        public IReadOnlyList<string> Skills { get; set; } = new[] { Path.Combine(AppContext.BaseDirectory, "skills.json") };
        public string Augments { get; set; } = Path.Combine(AppContext.BaseDirectory, "Run", "augments.json");
        public int Games { get; set; } = 1000;
        public int Seed { get; set; } = 1;
        /// <summary>첫 방법이 비교의 기준이다.</summary>
        public List<(string Name, CardPicker Picker)> Pickers { get; } = new List<(string, CardPicker)>();
        /// <summary>전투를 치르는 방식. 고르는 방법 × 전투 방식마다 같은 시드 묶음을 돌린다. 방법은 첫 방법과, 방식은 같은 방법의 첫 방식과 견준다.</summary>
        public List<(string Name, Func<AutoBattlePolicy, AutoBattlePolicy> Create)> Plays { get; } = new List<(string, Func<AutoBattlePolicy, AutoBattlePolicy>)>();
        public int Threads { get; set; } = Environment.ProcessorCount;
        public int StepLimit { get; set; } = 100000;
    }

    /// <summary>런 안의 판 하나.</summary>
    internal sealed class BattleRecord
    {
        public int BattleIndex { get; set; }
        public int Seed { get; set; }
        public Outcome Outcome { get; set; }
        public EndReason Reason { get; set; }
        public int Rounds { get; set; }
        public int StartHp { get; set; }
        public int HpLeft { get; set; }
        public int MaxHp { get; set; }
    }

    /// <summary>런 안의 3택 하나와 그때 고른 것. 고른 카드·레벨·버린 카드는 런이 확정한 <see cref="RunPick"/> 하나에서 읽는다.</summary>
    internal sealed class OfferRecord
    {
        public OfferRecord(IReadOnlyList<string> ids, RunPick result)
        {
            Ids = ids;
            Result = result;
            Picked = ids.ToList().IndexOf(result.AugmentId);
            if (Picked < 0) throw new ArgumentException("the pick " + result.AugmentId + " is not on the offer");
        }

        public IReadOnlyList<string> Ids { get; }
        public RunPick Result { get; }
        /// <summary>고른 자리.</summary>
        public int Picked { get; }
        public int OfferIndex => Result.OfferIndex;
        public int LevelAfter => Result.Level;
        /// <summary>칸을 비우려고 버린 카드. 없으면 null 이다.</summary>
        public string Replaced => Result.ReplacedAugmentId;
        public string PickedId => Result.AugmentId;
    }

    /// <summary>런 하나가 끝난 모습. Outcome 이 Unfinished 나 Error 면 기록은 멈춘 때까지다.</summary>
    internal sealed class RunResult
    {
        public int Seed { get; set; }
        public Outcome Outcome { get; set; }
        public bool Finished => Outcome == Outcome.Win || Outcome == Outcome.Lose;
        /// <summary>진 판의 번호(1 부터). 지지 않았으면 null 이다.</summary>
        public int? LostAt { get; set; }
        public List<BattleRecord> Battles { get; } = new List<BattleRecord>();
        public List<OfferRecord> Offers { get; } = new List<OfferRecord>();
        /// <summary>카드마다 그 카드의 스킬이 전투에서 쓰이거나 발동한 횟수.</summary>
        public Dictionary<string, int> Uses { get; } = new Dictionary<string, int>();
        public int Evolved { get; set; }
        public string Error { get; set; }

        /// <summary>방법끼리의 짝 비교(<see cref="Comparison"/>)에 쓰는 꼴. 라운드는 런 전체의 합, HP 는 끝난 때의 것이다.</summary>
        public GameResult AsGame() => new GameResult
        {
            Seed = Seed,
            Outcome = Outcome,
            Reason = Battles.LastOrDefault()?.Reason ?? EndReason.None,
            Rounds = Battles.Sum(battle => battle.Rounds),
            PlayerHp = Battles.LastOrDefault()?.HpLeft ?? 0,
            PlayerMaxHp = Math.Max(1, Battles.LastOrDefault()?.MaxHp ?? 1),
            Error = Error
        };
    }

    /// <summary>시드 하나로 런 하나를 끝까지 돌린다. 전투는 판마다 play 로 만든 방식이 치른다.</summary>
    internal static class RunRunner
    {
        /// <summary>AI 가 쓰는 난수 줄기의 번호. 방법이 달라도 같은 줄기에서 시작한다.</summary>
        private const int PickerSalt = 1;

        public static RunResult Play(RunData data, CardPicker picker, Func<AutoBattlePolicy, AutoBattlePolicy> play, int seed, int stepLimit)
        {
            var result = new RunResult { Seed = seed };
            var random = RunSeeds.Player(seed, PickerSalt);
            try
            {
                var run = new RunSession(data, seed);
                while (!run.IsOver)
                {
                    if (run.Phase == RunPhase.Battle)
                    {
                        if (!Fight(run, result, play, stepLimit)) return result;
                        continue;
                    }

                    var offer = run.Offer;
                    var at = picker.Pick(run, random);
                    if (!run.Submit(RunChoice.Pick(at))) throw new InvalidOperationException("the run did not accept the pick of the picker");
                    if (run.Phase == RunPhase.Replace && !run.Submit(RunChoice.Replace(CardPicker.Replace(run))))
                    {
                        throw new InvalidOperationException("the run did not accept the replace of the picker");
                    }

                    result.Offers.Add(new OfferRecord(offer.AugmentIds, run.Picks[run.Picks.Count - 1]));
                }

                result.Outcome = run.Phase == RunPhase.Won ? Outcome.Win : Outcome.Lose;
                // 끝난 런은 카드를 비우므로, 진화는 고른 기록에서 센다. 진화는 카드마다 한 번이다.
                var maxLevel = data.Catalog.Config.MaxLevel;
                result.Evolved = run.Picks.Count(pick => pick.AugmentId != null && data.Catalog[pick.AugmentId].IsSkill && pick.Level >= maxLevel);
            }
            catch (Exception e) when (!(e is OutOfMemoryException))
            {
                result.Outcome = Outcome.Error;
                result.Error = e.GetType().Name + ": " + e.Message.ReplaceLineEndings(" ");
            }

            return result;
        }

        /// <summary>판 하나를 싸우고 런에 결과를 넣는다. 멈추거나 예외가 난 판이면 런을 그 결과로 끝내고 false 다.</summary>
        private static bool Fight(RunSession run, RunResult result, Func<AutoBattlePolicy, AutoBattlePolicy> play, int stepLimit)
        {
            var setup = run.PrepareBattle();
            setup.AutoBattlePolicy = play(setup.AutoBattlePolicy);
            var battle = BattleFiles.Start(setup);
            var startHp = battle.State.Units[0].CurrentHp;
            var game = GameRunner.Play(_ => battle, new AutoStyle(), setup.Seed, stepLimit);
            result.Battles.Add(new BattleRecord
            {
                BattleIndex = run.State.BattleIndex, Seed = setup.Seed, Outcome = game.Outcome, Reason = game.Reason, Rounds = game.Rounds,
                StartHp = startHp, HpLeft = game.PlayerHp, MaxHp = game.PlayerMaxHp
            });
            CountUses(run, battle, result.Uses);
            if (!game.Finished)
            {
                result.Outcome = game.Outcome;
                result.Error = game.Error;
                return false;
            }

            if (game.Outcome == Outcome.Lose) result.LostAt = run.State.BattleIndex + 1;
            run.FinishBattle(game.Outcome == Outcome.Win ? Result.Win : Result.Lose, game.PlayerHp);
            return true;
        }

        /// <summary>
        /// 플레이어가 고른 런 스킬, 발동한 런 패시브, 플레이어의 피해에 붙은 런 패시브의 조건부 피해를 카드별로 센다.
        /// 조건부 피해는 붙은 피해 하나를 한 번으로 센다. 맹독 사냥꾼은 일반 공격마다 발동하고, 독이 쌓인 적에게 붙은 스킬 피해도 센다.
        /// </summary>
        internal static void CountUses(RunSession run, BattleSimulation battle, Dictionary<string, int> uses)
        {
            var player = battle.State.Units[0];
            var cards = player.Skills.Where(skill => skill.Source == SkillSource.Run)
                .ToDictionary(skill => skill.InstanceId, skill => run.Data.Catalog.OfSkill(skill.Def.Id).Id);
            void Count(int id)
            {
                if (cards.TryGetValue(id, out var card)) uses[card] = uses.TryGetValue(card, out var count) ? count + 1 : 1;
            }

            foreach (var e in battle.State.Events)
            {
                if (e.Type == EventType.ActionChosen && e.ActorId == player.UnitId) Count(((ActionChosenPayload)e.Payload).SkillInstanceId ?? -1);
                else if (e.Type == EventType.PassiveTriggered) Count(((PassiveTriggeredPayload)e.Payload).SkillInstanceId);
                else if (e.Type == EventType.Damaged && e.ActorId == player.UnitId)
                {
                    foreach (var bonus in ((DamageResult)e.Payload).ConditionalBonuses) Count(bonus.SkillInstanceId);
                }
            }
        }
    }

    /// <summary>한 번 돌린 런 실험의 결과. 요약은 방법 순서다.</summary>
    internal sealed class RunReport
    {
        public RunReport(RunOptions options, RunData data, IReadOnlyList<RunSummary> summaries, IReadOnlyList<Comparison> comparisons)
        {
            Options = options;
            Data = data;
            Summaries = summaries;
            Comparisons = comparisons;
        }

        public RunOptions Options { get; }
        public RunData Data { get; }
        public IReadOnlyList<RunSummary> Summaries { get; }
        public IReadOnlyList<Comparison> Comparisons { get; }
        public int TotalRuns => Summaries.Sum(summary => summary.Runs.Count);
        public string RunName => Path.GetFileNameWithoutExtension(Options.Run);
    }

    internal static class RunExperiment
    {
        /// <summary>
        /// 방법마다 같은 시드 묶음을 돌린다. 런의 결과는 시드 순서의 자리에 넣으므로 병렬로 돌려도 같다.
        /// 모든 파일을 먼저 읽고 확인한 뒤 그 바이트만 쓴다. 도는 중에 원본이 바뀌어도 섞이지 않는다.
        /// </summary>
        public static RunReport Run(RunOptions options)
        {
            var files = ReadFiles(options);
            var data = RunData.Read(files);
            var summaries = options.Plays.SelectMany(play => options.Pickers.Select(picker =>
                new RunSummary(picker.Name, play.Name, data, Play(options, files, picker.Picker, play.Create)))).ToList();
            var games = summaries.Select(summary => new Summary(Path.GetFileNameWithoutExtension(options.Run), summary.Label, summary.Runs.Select(run => run.AsGame()).ToList())).ToList();
            // 첫 방식 안에서는 방법끼리 첫 방법과, 다른 방식은 같은 방법의 첫 방식과 견준다.
            var pickers = options.Pickers.Count;
            var comparisons = games.Select((game, i) => i < pickers ? (i == 0 ? null : new Comparison(games[0], game)) : new Comparison(games[i % pickers], game))
                .Where(comparison => comparison != null).ToList();
            return new RunReport(options, data, summaries, comparisons);
        }

        /// <summary>읽지 못하는 파일은 경로를 붙인 ArgumentException 이다. 판 파일은 런 순서 파일과 같은 폴더에서 찾는다.</summary>
        internal static RunFiles ReadFiles(RunOptions options)
        {
            var folder = Path.GetDirectoryName(Path.GetFullPath(options.Run));
            var plan = Read(options.Run);
            var battles = new Dictionary<string, byte[]>();
            var files = new RunFiles
            {
                Config = Read(options.Config),
                Statuses = Read(options.Statuses),
                Characters = Read(options.Characters),
                Pets = Read(options.Pets),
                Skills = options.Skills.Select(Read).ToList(),
                Augments = Read(options.Augments),
                Run = plan,
                Battle = name => battles.TryGetValue(name, out var bytes) ? bytes : battles[name] = Read(Path.Combine(folder, name))
            };
            try
            {
                RunData.Read(files);
            }
            catch (ArgumentException e)
            {
                throw new ArgumentException(options.Run + ": " + e.Message);
            }

            // 읽을 때 한 번 본 판 파일만 남겨, 돌리는 동안 다시 읽지 않는다.
            var snapshot = new Dictionary<string, byte[]>(battles);
            files.Battle = name => snapshot.TryGetValue(name, out var bytes) ? bytes : null;
            return files;
        }

        private static byte[] Read(string path)
        {
            try
            {
                return File.ReadAllBytes(path);
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is ArgumentException || e is NotSupportedException)
            {
                throw new ArgumentException(path + ": " + e.Message);
            }
        }

        private static RunResult[] Play(RunOptions options, RunFiles files, CardPicker picker, Func<AutoBattlePolicy, AutoBattlePolicy> play)
        {
            var runs = new RunResult[options.Games];
            // 읽은 데이터는 스레드마다 따로 만든다. 판을 만들 때 읽기가 XML 트리를 읽는데, 그 트리는 여러 스레드가 함께 읽어도 된다고 약속하지 않는다.
            Parallel.For(0, options.Games, new ParallelOptions { MaxDegreeOfParallelism = options.Threads },
                () => RunData.Read(files),
                (i, _, data) =>
                {
                    runs[i] = RunRunner.Play(data, picker, play, options.Seed + i, options.StepLimit);
                    return data;
                },
                _ => { });
            return runs;
        }
    }
}
