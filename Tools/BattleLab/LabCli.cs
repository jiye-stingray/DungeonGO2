using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;

namespace DungeonGO2.BattleLab
{
    /// <summary>
    /// 터미널 입력을 읽어 실험을 돌리고 결과를 쓴다. 결과는 표준 출력에, 속도는 표준 오류에 쓴다.
    /// 결과에는 시간과 스레드 수가 들지 않아 같은 입력이면 글자까지 같다.
    /// </summary>
    internal static class LabCli
    {
        /// <summary>터미널이 받은 것: 무엇을 돌릴지와 결과를 어떻게 쓸지.</summary>
        internal sealed class Request
        {
            public Options Options { get; } = new Options();
            public Func<LabReport, string> Write { get; set; } = WriteTable;
        }

        /// <summary>인자 이름과 그 값을 요청에 넣는 일. 여러 번 줄 수 있는 것은 --battle 뿐이다.</summary>
        private static readonly Dictionary<string, Action<Request, string>> Arguments = new Dictionary<string, Action<Request, string>>
        {
            ["--battle"] = (request, value) => request.Options.Battles.Add(value),
            ["--config"] = (request, value) => request.Options.Config = value,
            ["--statuses"] = (request, value) => request.Options.Statuses = value,
            ["--skills"] = (request, value) => request.Options.Skills = value,
            ["--games"] = (request, value) => request.Options.Games = Int(value, 1),
            ["--seed"] = (request, value) => request.Options.Seed = Int(value, int.MinValue),
            ["--policy"] = (request, value) => AddPolicies(request.Options, value),
            ["--threads"] = (request, value) => request.Options.Threads = Int(value, 1),
            ["--format"] = (request, value) =>
            {
                if (!Formats.TryGetValue(value, out var write)) throw new ArgumentException("--format is unknown: " + value + " (use " + string.Join(", ", Formats.Keys) + ")");
                request.Write = write;
            },
            ["--step-limit"] = (request, value) => request.Options.StepLimit = Int(value, 1)
        };

        internal static readonly Dictionary<string, Func<LabReport, string>> Formats = new Dictionary<string, Func<LabReport, string>>
        {
            ["table"] = WriteTable,
            ["csv"] = WriteCsv,
            ["json"] = WriteJson
        };

        public static int Run(string[] args, TextWriter output, TextWriter error)
        {
            if (args.Contains("--adventure")) return AdventureCli.Run(args, output, error);
            if (args.Contains("--run")) return RunCli.Run(args, output, error);
            if (args.Contains("--encounters")) return EncounterCli.Run(args, output, error);
            try
            {
                var request = Parse(args);
                var options = request.Options;
                var watch = Stopwatch.StartNew();
                var report = Experiment.Run(options);
                watch.Stop();

                output.Write(request.Write(report));
                var seconds = Math.Max(watch.Elapsed.TotalSeconds, 1e-9);
                error.WriteLine(string.Format(CultureInfo.InvariantCulture, "speed: {0} games in {1:F2} s, {2:F0} games/s, threads={3}",
                    report.TotalGames, seconds, report.TotalGames / seconds, options.Threads));
                return 0;
            }
            catch (ArgumentException e)
            {
                error.WriteLine(e.Message.ReplaceLineEndings(" "));
                return 1;
            }
        }

        internal static Request Parse(string[] args)
        {
            var request = new Request();
            var options = request.Options;
            var given = new HashSet<string>();
            for (var i = 0; i < args.Length; i += 2)
            {
                var name = args[i];
                if (!Arguments.TryGetValue(name, out var apply)) throw new ArgumentException("unknown argument: " + name);
                if (i + 1 == args.Length) throw new ArgumentException(name + " needs a value");
                if (name != "--battle" && !given.Add(name)) throw new ArgumentException(name + " is given twice");

                try
                {
                    apply(request, args[i + 1]);
                }
                catch (FormatException e)
                {
                    throw new ArgumentException(name + " " + e.Message);
                }
            }

            if (options.Battles.Count == 0) throw new ArgumentException("--battle is required");
            var repeated = options.Battles.GroupBy(Experiment.DisplayName).FirstOrDefault(group => group.Count() > 1);
            if (repeated != null) throw new ArgumentException("--battle has two files named " + repeated.Key);
            if (options.Policies.Count == 0) AddPolicies(options, "auto");
            CheckLastSeed(options.Seed, options.Games);
            return request;
        }

        private static void AddPolicies(Options options, string value)
        {
            foreach (var policy in value.Split(','))
            {
                if (policy == "search")
                {
                    throw new ArgumentException("--policy search is not available: the battle has no public way to copy its state with a new random seed, " +
                        "so a search could only look ahead with the real future rolls");
                }

                if (!PlayStyles.TryGet(policy, out var choice)) throw new ArgumentException("--policy is unknown: " + policy + " (use " + string.Join(", ", PlayStyles.Names) + ")");
                if (options.Policies.Any(chosen => chosen.Name == policy)) throw new ArgumentException("--policy has " + policy + " twice");
                options.Policies.Add(choice);
            }
        }

        /// <summary>판의 시드는 seed 부터 games 개다. 마지막 시드가 int 를 넘으면 거절한다.</summary>
        internal static void CheckLastSeed(int seed, int games)
        {
            if ((long)seed + games - 1 > int.MaxValue) throw new ArgumentException("--seed plus --games goes past the largest seed");
        }

        /// <summary>틀린 값은 FormatException 이고, Parse 가 인자 이름을 앞에 붙인다.</summary>
        internal static int Int(string value, int min)
        {
            if (!int.TryParse(value, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var number)) throw new FormatException("is not an int: " + value);
            if (number < min) throw new FormatException("must be " + min + " or more");
            return number;
        }

        internal static string Whole(long value) => value.ToString(CultureInfo.InvariantCulture);

        internal static string F(double? value, int digits) => value == null ? "-" : value.Value.ToString("F" + digits, CultureInfo.InvariantCulture);

        internal static string Percent(double? value, int digits) => F(value * 100, digits);

        /// <summary>보이는 자리에서 0 이 되는 값은 +0 으로 쓴다.</summary>
        internal static string Signed(double? value, int digits)
        {
            if (value == null) return "-";

            var shown = Math.Round(value.Value, digits, MidpointRounding.AwayFromZero);
            return (shown >= 0 ? "+" : "") + F(shown == 0 ? 0 : shown, digits);
        }

        internal static string WriteTable(LabReport report)
        {
            var options = report.Options;
            var text = new StringBuilder();
            text.Append(string.Format(CultureInfo.InvariantCulture, "games={0} seeds={1}..{2} config={3}\n",
                options.Games, options.Seed, options.Seed + options.Games - 1, Path.GetFileName(options.Config)));
            text.Append('\n');

            var rows = new List<string[]>
            {
                new[] { "battle", "policy", "games", "win%", "95% range", "died", "roundLimit", "unfinished", "errors",
                    "rounds mean", "median", "p10-p90", "win rounds", "win hp mean", "median", "hp%", "heals" }
            };
            foreach (var s in report.Summaries)
            {
                rows.Add(new[]
                {
                    s.Battle, s.Style, Whole(s.Count), Percent(s.WinRate, 1), Percent(s.WinLow, 1) + "-" + Percent(s.WinHigh, 1),
                    Whole(s.PlayerDied), Whole(s.RoundLimit), Whole(s.Unfinished), Whole(s.Errors),
                    F(s.RoundsMean, 2), F(s.RoundsMedian, 0), F(s.RoundsP10, 0) + "-" + F(s.RoundsP90, 0),
                    F(s.WinRoundsMean, 2), F(s.WinHpMean, 1), F(s.WinHpMedian, 0), F(s.WinHpPercentMean, 1), F(s.HealsMean, 2)
                });
            }

            AppendColumns(text, rows, 2);
            text.Append("win%, rounds and heals count only the games that ended in a win or a loss\n");

            foreach (var s in report.Summaries.Where(s => s.FirstError != null))
            {
                text.Append("first error ").Append(s.Battle).Append(' ').Append(s.Style).Append(": ").Append(s.FirstError).Append('\n');
            }

            if (report.Comparisons.Count > 0)
            {
                text.Append("\nsame seeds, B minus A\n");
                var pairs = new List<string[]>
                {
                    new[] { "battle", "A", "B", "pairs", "both win", "only A", "only B", "neither", "win% diff", "95% range", "hp diff", "round diff" }
                };
                foreach (var c in report.Comparisons)
                {
                    pairs.Add(new[]
                    {
                        c.A.Battle, c.A.Style, c.B.Style, Whole(c.Pairs), Whole(c.BothWin), Whole(c.OnlyA), Whole(c.OnlyB), Whole(c.Neither),
                        Signed(100 * c.WinDiff, 2), Signed(100 * c.WinDiffLow, 2) + ".." + Signed(100 * c.WinDiffHigh, 2),
                        Signed(c.HpDiffWhenBothWin, 1), Signed(c.RoundDiffWhenBothWin, 2)
                    });
                }

                AppendColumns(text, pairs, 3);
                text.Append("pairs are the seeds both policies finished; hp diff and round diff count only the seeds both won\n");
            }

            return text.ToString();
        }

        /// <summary>앞의 textColumns 칸은 왼쪽에, 나머지 숫자 칸은 오른쪽에 붙인다.</summary>
        internal static void AppendColumns(StringBuilder text, IReadOnlyList<string[]> rows, int textColumns)
        {
            var widths = Enumerable.Range(0, rows[0].Length).Select(column => rows.Max(row => row[column].Length)).ToArray();
            foreach (var row in rows)
            {
                text.Append(string.Join("  ", row.Select((cell, column) => column < textColumns ? cell.PadRight(widths[column]) : cell.PadLeft(widths[column]))).TrimEnd());
                text.Append('\n');
            }
        }

        internal static string WriteCsv(LabReport report)
        {
            var text = new StringBuilder("battle,policy,seed,outcome,reason,rounds,playerHp,playerMaxHp,enemyHpLeft,decisions,heals,error\n");
            foreach (var s in report.Summaries)
            {
                foreach (var g in s.Games)
                {
                    text.Append(string.Join(",", Csv(s.Battle), s.Style, Whole(g.Seed), g.Outcome, g.Reason, Whole(g.Rounds),
                        Whole(g.PlayerHp), Whole(g.PlayerMaxHp), Whole(g.EnemyHpLeft), Whole(g.Decisions), Whole(g.Heals), Csv(g.Error ?? "")));
                    text.Append('\n');
                }
            }

            return text.ToString();
        }

        internal static string Csv(string value) =>
            value.IndexOfAny(new[] { ',', '"', '\n', '\r' }) < 0 ? value : "\"" + value.Replace("\"", "\"\"") + "\"";

        internal static string WriteJson(LabReport report)
        {
            var options = report.Options;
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
                foreach (var s in report.Summaries)
                {
                    json.WriteStartObject();
                    json.WriteString("battle", s.Battle);
                    json.WriteString("policy", s.Style);
                    json.WriteNumber("games", s.Count);
                    json.WriteNumber("finished", s.Finished);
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
                    Number("healsMean", s.HealsMean);
                    json.WriteEndObject();
                }

                json.WriteEndArray();
                json.WriteStartArray("comparisons");
                foreach (var c in report.Comparisons)
                {
                    json.WriteStartObject();
                    json.WriteString("battle", c.A.Battle);
                    json.WriteString("a", c.A.Style);
                    json.WriteString("b", c.B.Style);
                    json.WriteNumber("pairs", c.Pairs);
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
