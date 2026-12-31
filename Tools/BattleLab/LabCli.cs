using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using DungeonGO2.Battle;

namespace DungeonGO2.BattleLab
{
    /// <summary>
    /// 터미널 입력을 읽어 판을 돌리고 결과를 쓴다. 결과는 표준 출력에, 속도는 표준 오류에 쓴다.
    /// 결과에는 시간과 스레드 수가 들지 않아 같은 입력이면 글자까지 같다.
    /// </summary>
    internal static class LabCli
    {
        private static readonly string[] Formats = { "table", "csv", "json" };

        internal sealed class Options
        {
            public List<string> Battles { get; } = new List<string>();
            public string Config { get; set; } = Path.Combine(AppContext.BaseDirectory, "battle-config.json");
            public int Games { get; set; } = 1000;
            public int Seed { get; set; } = 1;
            public List<string> Policies { get; } = new List<string>();
            public int Threads { get; set; } = Environment.ProcessorCount;
            public string Format { get; set; } = "table";
            public int StepLimit { get; set; } = 100000;
        }

        public static int Run(string[] args, TextWriter output, TextWriter error)
        {
            try
            {
                var options = Parse(args);
                var watch = Stopwatch.StartNew();
                var summaries = Simulate(options);
                watch.Stop();

                var comparisons = summaries
                    .GroupBy(summary => summary.Battle)
                    .SelectMany(group => group.Skip(1).Select(other => new Comparison(group.First(), other)))
                    .ToList();

                if (options.Format == "csv") output.Write(WriteCsv(summaries));
                else if (options.Format == "json") output.Write(WriteJson(options, summaries, comparisons));
                else output.Write(WriteTable(options, summaries, comparisons));

                var total = summaries.Sum(summary => summary.Count);
                var seconds = Math.Max(watch.Elapsed.TotalSeconds, 1e-9);
                error.WriteLine(string.Format(CultureInfo.InvariantCulture, "speed: {0} games in {1:F2} s, {2:F0} games/s, threads={3}",
                    total, seconds, total / seconds, options.Threads));
                return 0;
            }
            catch (ArgumentException e)
            {
                error.WriteLine(e.Message.ReplaceLineEndings(" "));
                return 1;
            }
        }

        internal static Options Parse(string[] args)
        {
            var options = new Options();
            var given = new HashSet<string>();
            var names = new[] { "--battle", "--config", "--games", "--seed", "--policy", "--threads", "--format", "--step-limit" };
            for (var i = 0; i < args.Length; i += 2)
            {
                var name = args[i];
                if (!names.Contains(name)) throw new ArgumentException("unknown argument: " + name);
                if (i + 1 == args.Length) throw new ArgumentException(name + " needs a value");
                if (name != "--battle" && !given.Add(name)) throw new ArgumentException(name + " is given twice");

                var value = args[i + 1];
                switch (name)
                {
                    case "--battle": options.Battles.Add(value); break;
                    case "--config": options.Config = value; break;
                    case "--policy":
                        foreach (var policy in value.Split(','))
                        {
                            PlayStyle.Create(policy);
                            if (options.Policies.Contains(policy)) throw new ArgumentException("--policy has " + policy + " twice");
                            options.Policies.Add(policy);
                        }

                        break;
                    case "--format":
                        if (!Formats.Contains(value)) throw new ArgumentException("--format is unknown: " + value + " (use " + string.Join(", ", Formats) + ")");
                        options.Format = value;
                        break;
                    case "--seed": options.Seed = Int(name, value, int.MinValue); break;
                    case "--games": options.Games = Int(name, value, 1); break;
                    case "--threads": options.Threads = Int(name, value, 1); break;
                    default: options.StepLimit = Int(name, value, 1); break;
                }
            }

            if (options.Battles.Count == 0) throw new ArgumentException("--battle is required");
            if (options.Battles.Distinct().Count() != options.Battles.Count) throw new ArgumentException("--battle has the same file twice");
            if (options.Policies.Count == 0) options.Policies.Add("auto");
            if ((long)options.Seed + options.Games - 1 > int.MaxValue) throw new ArgumentException("--seed plus --games goes past the largest seed");
            return options;
        }

        private static int Int(string name, string value, int min)
        {
            if (!int.TryParse(value, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var number)) throw new ArgumentException(name + " is not an int: " + value);
            if (number < min) throw new ArgumentException(name + " must be " + min + " or more");
            return number;
        }

        /// <summary>전투마다, 방식마다 같은 시드 묶음을 돌린다. 판의 결과는 시드 순서의 자리에 넣는다.</summary>
        internal static List<Summary> Simulate(Options options)
        {
            var summaries = new List<Summary>();
            foreach (var battlePath in options.Battles)
            {
                Func<int, BattleSimulation> create = seed => BattleFiles.Load(options.Config, battlePath, seed);
                create(options.Seed);

                foreach (var policy in options.Policies)
                {
                    var games = new GameResult[options.Games];
                    Parallel.For(0, options.Games, new ParallelOptions { MaxDegreeOfParallelism = options.Threads },
                        () => PlayStyle.Create(policy),
                        (i, _, style) =>
                        {
                            games[i] = GameRunner.Play(create, style, options.Seed + i, options.StepLimit);
                            return style;
                        },
                        _ => { });
                    summaries.Add(new Summary(BattleName(battlePath), policy, games));
                }
            }

            return summaries;
        }

        private static string BattleName(string path) => Path.GetFileNameWithoutExtension(path);

        private static string F(double? value, int digits) => value == null ? "-" : value.Value.ToString("F" + digits, CultureInfo.InvariantCulture);

        /// <summary>보이는 자리에서 0 이 되는 값은 +0 으로 쓴다.</summary>
        private static string Signed(double? value, int digits)
        {
            if (value == null) return "-";

            var shown = Math.Round(value.Value, digits, MidpointRounding.AwayFromZero);
            return (shown >= 0 ? "+" : "") + F(shown == 0 ? 0 : shown, digits);
        }

        internal static string WriteTable(Options options, IReadOnlyList<Summary> summaries, IReadOnlyList<Comparison> comparisons)
        {
            var text = new StringBuilder();
            text.Append(string.Format(CultureInfo.InvariantCulture, "games={0} seeds={1}..{2} config={3}\n",
                options.Games, options.Seed, options.Seed + options.Games - 1, Path.GetFileName(options.Config)));
            text.Append('\n');

            var rows = new List<string[]>
            {
                new[] { "battle", "policy", "games", "win%", "95% range", "died", "roundLimit", "unfinished", "errors",
                    "rounds mean", "median", "p10-p90", "win rounds", "win hp mean", "median", "hp%" }
            };
            foreach (var s in summaries)
            {
                rows.Add(new[]
                {
                    s.Battle, s.Style, s.Count.ToString(CultureInfo.InvariantCulture), F(100 * s.WinRate, 1),
                    F(100 * s.WinLow, 1) + "-" + F(100 * s.WinHigh, 1),
                    s.PlayerDied.ToString(CultureInfo.InvariantCulture), s.RoundLimit.ToString(CultureInfo.InvariantCulture),
                    s.Unfinished.ToString(CultureInfo.InvariantCulture), s.Errors.ToString(CultureInfo.InvariantCulture),
                    F(s.RoundsMean, 2), F(s.RoundsMedian, 0), F(s.RoundsP10, 0) + "-" + F(s.RoundsP90, 0),
                    F(s.WinRoundsMean, 2), F(s.WinHpMean, 1), F(s.WinHpMedian, 0), F(s.WinHpPercentMean, 1)
                });
            }

            AppendColumns(text, rows);

            foreach (var s in summaries.Where(s => s.FirstError != null))
            {
                text.Append("\nfirst error ").Append(s.Battle).Append(' ').Append(s.Style).Append(": ").Append(s.FirstError).Append('\n');
            }

            if (comparisons.Count > 0)
            {
                text.Append("\nsame seeds, B minus A\n");
                var pairs = new List<string[]>
                {
                    new[] { "battle", "A", "B", "both win", "only A", "only B", "neither", "win% diff", "95% range", "hp diff", "round diff" }
                };
                foreach (var c in comparisons)
                {
                    pairs.Add(new[]
                    {
                        c.A.Battle, c.A.Style, c.B.Style,
                        c.BothWin.ToString(CultureInfo.InvariantCulture), c.OnlyA.ToString(CultureInfo.InvariantCulture),
                        c.OnlyB.ToString(CultureInfo.InvariantCulture), c.Neither.ToString(CultureInfo.InvariantCulture),
                        Signed(100 * c.WinDiff, 1), Signed(100 * c.WinDiffLow, 1) + ".." + Signed(100 * c.WinDiffHigh, 1),
                        Signed(c.HpDiffWhenBothWin, 1), Signed(c.RoundDiffWhenBothWin, 2)
                    });
                }

                AppendColumns(text, pairs);
                text.Append("hp diff and round diff count only the seeds both won\n");
            }

            return text.ToString();
        }

        private static void AppendColumns(StringBuilder text, IReadOnlyList<string[]> rows)
        {
            var widths = Enumerable.Range(0, rows[0].Length).Select(column => rows.Max(row => row[column].Length)).ToArray();
            foreach (var row in rows)
            {
                text.Append(string.Join("  ", row.Select((cell, column) => column < 2 ? cell.PadRight(widths[column]) : cell.PadLeft(widths[column]))).TrimEnd());
                text.Append('\n');
            }
        }

        internal static string WriteCsv(IReadOnlyList<Summary> summaries)
        {
            var text = new StringBuilder("battle,policy,seed,outcome,reason,rounds,playerHp,playerMaxHp,enemyHpLeft,decisions,error\n");
            foreach (var s in summaries)
            {
                foreach (var g in s.Games)
                {
                    text.Append(string.Join(",", Csv(s.Battle), s.Style, g.Seed.ToString(CultureInfo.InvariantCulture), g.Outcome, g.Reason,
                        g.Rounds.ToString(CultureInfo.InvariantCulture), g.PlayerHp.ToString(CultureInfo.InvariantCulture),
                        g.PlayerMaxHp.ToString(CultureInfo.InvariantCulture), g.EnemyHpLeft.ToString(CultureInfo.InvariantCulture),
                        g.Decisions.ToString(CultureInfo.InvariantCulture), Csv(g.Error ?? "")));
                    text.Append('\n');
                }
            }

            return text.ToString();
        }

        private static string Csv(string value) =>
            value.IndexOfAny(new[] { ',', '"', '\n', '\r' }) < 0 ? value : "\"" + value.Replace("\"", "\"\"") + "\"";

        internal static string WriteJson(Options options, IReadOnlyList<Summary> summaries, IReadOnlyList<Comparison> comparisons)
        {
            using var stream = new MemoryStream();
            using (var json = new Utf8JsonWriter(stream, new JsonWriterOptions { Indented = true, NewLine = "\n" }))
            {
                void Number(string name, double? value)
                {
                    if (value == null) json.WriteNull(name);
                    else json.WriteNumber(name, Math.Round(value.Value, 6));
                }

                json.WriteStartObject();
                json.WriteNumber("games", options.Games);
                json.WriteNumber("firstSeed", options.Seed);
                json.WriteString("config", Path.GetFileName(options.Config));
                json.WriteStartArray("summaries");
                foreach (var s in summaries)
                {
                    json.WriteStartObject();
                    json.WriteString("battle", s.Battle);
                    json.WriteString("policy", s.Style);
                    json.WriteNumber("games", s.Count);
                    json.WriteNumber("wins", s.Wins);
                    Number("winRate", s.WinRate);
                    Number("winRateLow95", s.WinLow);
                    Number("winRateHigh95", s.WinHigh);
                    json.WriteNumber("playerDied", s.PlayerDied);
                    json.WriteNumber("roundLimit", s.RoundLimit);
                    json.WriteNumber("unfinished", s.Unfinished);
                    json.WriteNumber("errors", s.Errors);
                    if (s.FirstError == null) json.WriteNull("firstError");
                    else json.WriteString("firstError", s.FirstError);
                    Number("roundsMean", s.RoundsMean);
                    Number("roundsMedian", s.RoundsMedian);
                    Number("roundsP10", s.RoundsP10);
                    Number("roundsP90", s.RoundsP90);
                    Number("winRoundsMean", s.WinRoundsMean);
                    Number("winHpMean", s.WinHpMean);
                    Number("winHpMedian", s.WinHpMedian);
                    Number("winHpPercentMean", s.WinHpPercentMean);
                    json.WriteEndObject();
                }

                json.WriteEndArray();
                json.WriteStartArray("comparisons");
                foreach (var c in comparisons)
                {
                    json.WriteStartObject();
                    json.WriteString("battle", c.A.Battle);
                    json.WriteString("a", c.A.Style);
                    json.WriteString("b", c.B.Style);
                    json.WriteNumber("bothWin", c.BothWin);
                    json.WriteNumber("onlyA", c.OnlyA);
                    json.WriteNumber("onlyB", c.OnlyB);
                    json.WriteNumber("neither", c.Neither);
                    Number("winRateDiff", c.WinDiff);
                    Number("winRateDiffLow95", c.WinDiffLow);
                    Number("winRateDiffHigh95", c.WinDiffHigh);
                    Number("hpDiffWhenBothWin", c.HpDiffWhenBothWin);
                    Number("roundDiffWhenBothWin", c.RoundDiffWhenBothWin);
                    json.WriteEndObject();
                }

                json.WriteEndArray();
                json.WriteEndObject();
            }

            return Encoding.UTF8.GetString(stream.ToArray()) + "\n";
        }
    }
}
