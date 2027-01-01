using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using static DungeonGO2.BattleLab.LabCli;

namespace DungeonGO2.BattleLab
{
    /// <summary>
    /// 런 방식(--run)의 터미널 입력과 출력. 결과는 표준 출력에, 속도는 표준 오류에 쓴다. 결과에는 시간과 스레드 수가 들지 않아 같은 입력이면 글자까지 같다.
    /// </summary>
    internal static class RunCli
    {
        internal sealed class Request
        {
            public RunOptions Options { get; } = new RunOptions();
            public Func<RunReport, string> Write { get; set; } = WriteTable;
        }

        private static readonly Dictionary<string, Action<Request, string>> Arguments = new Dictionary<string, Action<Request, string>>
        {
            ["--run"] = (request, value) => request.Options.Run = value,
            ["--config"] = (request, value) => request.Options.Config = value,
            ["--statuses"] = (request, value) => request.Options.Statuses = value,
            ["--characters"] = (request, value) => request.Options.Characters = value,
            ["--pets"] = (request, value) => request.Options.Pets = value,
            // 전투 CLI 와 같이 쉼표로 파일을 나눈다. 인자 전체가 있는 파일이면 그 파일 하나다.
            ["--skills"] = (request, value) => request.Options.Skills = File.Exists(value) ? new[] { value } : value.Split(','),
            ["--augments"] = (request, value) => request.Options.Augments = value,
            ["--games"] = (request, value) => request.Options.Games = Int(value, 1),
            ["--seed"] = (request, value) => request.Options.Seed = Int(value, int.MinValue),
            ["--picker"] = (request, value) => AddPickers(request.Options, value),
            ["--play"] = (request, value) => AddPlays(request.Options, value),
            ["--threads"] = (request, value) => request.Options.Threads = Int(value, 1),
            ["--format"] = (request, value) =>
            {
                if (!Formats.TryGetValue(value, out var write)) throw new ArgumentException("--format is unknown: " + value + " (use " + string.Join(", ", Formats.Keys) + ")");
                request.Write = write;
            },
            ["--step-limit"] = (request, value) => request.Options.StepLimit = Int(value, 1)
        };

        internal static readonly Dictionary<string, Func<RunReport, string>> Formats = new Dictionary<string, Func<RunReport, string>>
        {
            ["table"] = WriteTable,
            ["csv"] = WriteCsv,
            ["json"] = WriteJson,
            ["trace"] = WriteTrace
        };

        public static int Run(string[] args, TextWriter output, TextWriter error)
        {
            try
            {
                var request = Parse(args);
                var watch = Stopwatch.StartNew();
                var report = RunExperiment.Run(request.Options);
                watch.Stop();

                output.Write(request.Write(report));
                var seconds = Math.Max(watch.Elapsed.TotalSeconds, 1e-9);
                error.WriteLine(string.Format(CultureInfo.InvariantCulture, "speed: {0} runs in {1:F2} s, {2:F0} runs/s, threads={3}",
                    report.TotalRuns, seconds, report.TotalRuns / seconds, request.Options.Threads));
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
            var given = new HashSet<string>();
            for (var i = 0; i < args.Length; i += 2)
            {
                var name = args[i];
                if (name == "--battle" || name == "--policy") throw new ArgumentException(name + " cannot be used with --run, the run plays its own battles (choose them with --play)");
                if (!Arguments.TryGetValue(name, out var apply)) throw new ArgumentException("unknown argument: " + name);
                if (i + 1 == args.Length) throw new ArgumentException(name + " needs a value");
                if (!given.Add(name)) throw new ArgumentException(name + " is given twice");

                try
                {
                    apply(request, args[i + 1]);
                }
                catch (FormatException e)
                {
                    throw new ArgumentException(name + " " + e.Message);
                }
            }

            var options = request.Options;
            if (options.Pickers.Count == 0) AddPickers(options, string.Join(",", CardPickers.Names));
            if (options.Plays.Count == 0) AddPlays(options, "auto");
            if ((long)options.Seed + options.Games - 1 > int.MaxValue) throw new ArgumentException("--seed plus --games goes past the largest seed");
            return request;
        }

        private static void AddPickers(RunOptions options, string value)
        {
            foreach (var name in value.Split(','))
            {
                if (!CardPickers.TryGet(name, out var picker)) throw new ArgumentException("--picker is unknown: " + name + " (use " + string.Join(", ", CardPickers.Names) + ")");
                if (options.Pickers.Any(chosen => chosen.Name == name)) throw new ArgumentException("--picker has " + name + " twice");
                options.Pickers.Add((name, picker));
            }
        }

        private static void AddPlays(RunOptions options, string value)
        {
            foreach (var name in value.Split(','))
            {
                if (!RunPlays.TryGet(name, out var create)) throw new ArgumentException("--play is unknown: " + name + " (use " + string.Join(", ", RunPlays.Names) + ")");
                if (options.Plays.Any(chosen => chosen.Name == name)) throw new ArgumentException("--play has " + name + " twice");
                options.Plays.Add((name, create));
            }
        }

        internal static string WriteTable(RunReport report)
        {
            var options = report.Options;
            var text = new StringBuilder();
            text.Append(string.Format(CultureInfo.InvariantCulture, "runs={0} seeds={1}..{2} run={3} battles={4} cards={5}\n\n",
                options.Games, options.Seed, options.Seed + options.Games - 1, report.RunName, report.Data.BattleCount, report.Data.Catalog.Augments.Count));

            var battles = Enumerable.Range(1, report.Data.BattleCount).ToList();
            var header = new[] { "picker", "play", "runs", "win%", "95% range" }.Concat(battles.Select(battle => "lost@" + battle))
                .Concat(new[] { "unfinished", "errors", "rounds", "win hp%", "picks", "evolved" }).ToArray();
            var rows = new List<string[]> { header };
            foreach (var s in report.Summaries)
            {
                rows.Add(new[] { s.Picker, s.Play, Whole(s.Runs.Count), Percent(s.WinRate, 1), Percent(s.WinLow, 1) + "-" + Percent(s.WinHigh, 1) }
                    .Concat(s.LostAt.Select(lost => Whole(lost)))
                    .Concat(new[] { Whole(s.Unfinished), Whole(s.Errors), F(s.RoundsMean, 1), F(s.WinHpPercentMean, 1), F(s.PicksMean, 2), F(s.EvolvedMean, 2) }).ToArray());
            }

            AppendColumns(text, rows, 2);
            text.Append("win%, lost@N (runs lost at battle N), rounds (all battles of a run added), picks and evolved count only the runs that ended in a win or a loss\n");
            text.Append("win hp%: HP left after the last battle of the runs that won, against max HP\n");
            foreach (var s in report.Summaries.Where(s => s.FirstError != null)) text.Append("first error ").Append(s.Label).Append(": ").Append(s.FirstError).Append('\n');

            if (report.Comparisons.Count > 0)
            {
                text.Append("\nsame run seeds, B minus A. Pickers are set against the first picker, plays against the first play with the same picker\n");
                var pairs = new List<string[]> { new[] { "A", "B", "pairs", "both win", "only A", "only B", "neither", "win% diff", "95% range" } };
                foreach (var c in report.Comparisons)
                {
                    pairs.Add(new[]
                    {
                        c.A.Style, c.B.Style, Whole(c.Pairs), Whole(c.BothWin), Whole(c.OnlyA), Whole(c.OnlyB), Whole(c.Neither),
                        Signed(100 * c.WinDiff, 2), Signed(100 * c.WinDiffLow, 2) + ".." + Signed(100 * c.WinDiffHigh, 2)
                    });
                }

                AppendColumns(text, pairs, 2);
            }

            foreach (var s in report.Summaries)
            {
                text.Append("\ncards, picker=").Append(s.Picker).Append(" play=").Append(s.Play).Append('\n');
                var cards = new List<string[]>
                {
                    new[] { "card", "grade", "kind", "offered", "picked", "pick%", "runs", "win% raw", "uses/run", "first: took", "win%", "left", "win%", "pick effect", "95% range" }
                };
                foreach (var c in s.Cards)
                {
                    cards.Add(new[]
                    {
                        c.Card.Id, c.Card.Grade.ToString(), c.Card.Kind.ToString(), Whole(c.Offered), Whole(c.Picked), Percent(c.PickRate, 1), Whole(c.RunsPicked),
                        Percent(c.WinIfPicked, 1), c.Card.IsSkill ? F(c.UsesPerRun, 2) : "-", Whole(c.FirstTook), Percent(c.FirstTookWin, 1), Whole(c.FirstLeft),
                        Percent(c.FirstLeftWin, 1), Signed(100 * c.PickEffect, 1), Signed(100 * c.PickEffectLow, 1) + ".." + Signed(100 * c.PickEffectHigh, 1)
                    });
                }

                AppendColumns(text, cards, 3);
            }

            text.Append("\nwin% raw: runs that picked the card at least once. Long runs see more offers and pick more cards, so this leans to cards that live long.\n");
            text.Append("first: the first offer of a run that showed the card. took = picked it there, left = did not. Only offers with the same offer number are compared,\n");
            text.Append("and the differences are joined with weights. pick effect = win% of took minus left. With picker=random it estimates what taking the card does;\n");
            text.Append("with grade and tag the other cards on the offer decide the pick, so it is not an effect. \"-\" means no pair to compare.\n");
            text.Append("uses/run: times the card's skill was chosen or went off, or its conditional damage was added to a hit, in the runs that picked it. A card with 0 uses was never played by that play,\n");
            text.Append("so its numbers say nothing about how strong the card is.\n");
            return text.ToString();
        }

        internal static string WriteCsv(RunReport report)
        {
            var text = new StringBuilder("picker,play,seed,outcome,lostAt,battlesWon,rounds,hp,picks,error\n");
            foreach (var s in report.Summaries)
            {
                foreach (var run in s.Runs)
                {
                    var picks = string.Join(" ", run.Offers.Select(offer => offer.PickedId + ":" + offer.LevelAfter + (offer.Replaced == null ? "" : ">" + offer.Replaced)));
                    text.Append(string.Join(",", s.Picker, s.Play, Whole(run.Seed), run.Outcome, run.LostAt == null ? "" : Whole(run.LostAt.Value),
                        Whole(run.Battles.Count(battle => battle.Outcome == Outcome.Win)), Whole(run.Battles.Sum(battle => battle.Rounds)),
                        Whole(run.Battles.LastOrDefault()?.HpLeft ?? 0), Csv(picks), Csv(run.Error ?? "")));
                    text.Append('\n');
                }
            }

            return text.ToString();
        }

        internal static string WriteJson(RunReport report)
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
                json.WriteNumber("runs", options.Games);
                json.WriteNumber("firstSeed", options.Seed);
                json.WriteString("run", report.RunName);
                json.WriteStartArray("pickers");
                foreach (var s in report.Summaries)
                {
                    json.WriteStartObject();
                    json.WriteString("picker", s.Picker);
                    json.WriteString("play", s.Play);
                    json.WriteNumber("runs", s.Runs.Count);
                    json.WriteNumber("finished", s.Finished);
                    json.WriteNumber("wins", s.Wins);
                    Number("winRate", s.WinRate);
                    Number("winRateLow95", s.WinLow);
                    Number("winRateHigh95", s.WinHigh);
                    json.WriteStartArray("lostAt");
                    foreach (var lost in s.LostAt) json.WriteNumberValue(lost);
                    json.WriteEndArray();
                    json.WriteNumber("unfinished", s.Unfinished);
                    json.WriteNumber("errors", s.Errors);
                    Number("picksMean", s.PicksMean);
                    Number("evolvedMean", s.EvolvedMean);
                    Number("roundsMean", s.RoundsMean);
                    Number("winHpPercentMean", s.WinHpPercentMean);
                    json.WriteStartArray("cards");
                    foreach (var c in s.Cards)
                    {
                        json.WriteStartObject();
                        json.WriteString("card", c.Card.Id);
                        json.WriteNumber("offered", c.Offered);
                        json.WriteNumber("picked", c.Picked);
                        Number("pickRate", c.PickRate);
                        json.WriteNumber("runsPicked", c.RunsPicked);
                        Number("winRateIfPickedRaw", c.WinIfPicked);
                        Number("usesPerRun", c.UsesPerRun);
                        json.WriteNumber("firstTook", c.FirstTook);
                        Number("firstTookWinRate", c.FirstTookWin);
                        json.WriteNumber("firstLeft", c.FirstLeft);
                        Number("firstLeftWinRate", c.FirstLeftWin);
                        Number("pickEffect", c.PickEffect);
                        Number("pickEffectLow95", c.PickEffectLow);
                        Number("pickEffectHigh95", c.PickEffectHigh);
                        json.WriteEndObject();
                    }

                    json.WriteEndArray();
                    json.WriteEndObject();
                }

                json.WriteEndArray();
                json.WriteStartArray("comparisons");
                foreach (var c in report.Comparisons)
                {
                    json.WriteStartObject();
                    json.WriteString("a", c.A.Style);
                    json.WriteString("b", c.B.Style);
                    json.WriteNumber("pairs", c.Pairs);
                    json.WriteNumber("onlyA", c.OnlyA);
                    json.WriteNumber("onlyB", c.OnlyB);
                    Number("winRateDiff", c.WinDiff);
                    Number("winRateDiffLow95", c.WinDiffLow);
                    Number("winRateDiffHigh95", c.WinDiffHigh);
                    json.WriteEndObject();
                }

                json.WriteEndArray();
                json.WriteEndObject();
            }

            return Encoding.UTF8.GetString(stream.ToArray()) + "\n";
        }

        /// <summary>런 하나를 따라가는 글. 판마다 시작·끝 HP 와 결과, 3택마다 세 장과 고른 것을 한 줄씩 쓴다.</summary>
        internal static string WriteTrace(RunReport report)
        {
            var text = new StringBuilder();
            foreach (var s in report.Summaries)
            {
                foreach (var run in s.Runs)
                {
                    text.Append("run picker=").Append(s.Picker).Append(" play=").Append(s.Play).Append(" seed=").Append(Whole(run.Seed)).Append('\n');
                    var offers = run.Offers.ToDictionary(offer => offer.OfferIndex);
                    foreach (var battle in run.Battles)
                    {
                        text.Append(string.Format(CultureInfo.InvariantCulture, "  battle {0} seed={1} {2} rounds={3} hp={4}->{5}/{6}\n",
                            battle.BattleIndex + 1, battle.Seed, battle.Outcome, battle.Rounds, battle.StartHp, battle.HpLeft, battle.MaxHp));
                        if (!offers.TryGetValue(battle.BattleIndex, out var offer)) continue;
                        text.Append("  offer ").Append(string.Join(" ", offer.Ids.Select((id, at) => (at == offer.Picked ? "*" : "") + id)))
                            .Append(" -> ").Append(offer.PickedId).Append(" Lv").Append(Whole(offer.LevelAfter));
                        if (offer.Replaced != null) text.Append(" replaces ").Append(offer.Replaced);
                        text.Append('\n');
                    }

                    text.Append("  end ").Append(run.Outcome);
                    if (run.Error != null) text.Append(' ').Append(run.Error);
                    text.Append('\n');
                }
            }

            return text.ToString();
        }
    }
}
