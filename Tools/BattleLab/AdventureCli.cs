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
    /// 모험 방식(--adventure)의 터미널 입력과 출력. 결과는 표준 출력에, 속도는 표준 오류에 쓴다. 결과에는 시간과 스레드 수가 들지 않아 같은 입력이면 글자까지 같다.
    /// </summary>
    internal static class AdventureCli
    {
        internal sealed class Request
        {
            public AdventureOptions Options { get; } = new AdventureOptions();
            public Func<AdventureReport, string> Write { get; set; } = WriteTable;
        }

        private static readonly Dictionary<string, Action<Request, string>> Arguments = new Dictionary<string, Action<Request, string>>
        {
            ["--adventure"] = (request, value) => request.Options.Chapter = value,
            ["--config"] = (request, value) => request.Options.Config = value,
            ["--statuses"] = (request, value) => request.Options.Statuses = value,
            ["--characters"] = (request, value) => request.Options.Characters = value,
            ["--pets"] = (request, value) => request.Options.Pets = value,
            ["--skills"] = (request, value) => request.Options.Skills = BattleFiles.Paths(value),
            ["--augments"] = (request, value) => request.Options.Augments = value,
            ["--monsters"] = (request, value) => request.Options.Monsters = value,
            ["--relics"] = (request, value) => request.Options.Relics = value,
            ["--start"] = (request, value) => request.Options.Start = value,
            ["--games"] = (request, value) => request.Options.Games = Int(value, 1),
            ["--seed"] = (request, value) => request.Options.Seed = Int(value, int.MinValue),
            ["--route"] = (request, value) => AddRoutes(request.Options, value),
            ["--challenge"] = (request, value) => AddChallenges(request.Options, value),
            ["--challenges"] = (request, value) => request.Options.Challenges = value,
            ["--threads"] = (request, value) => request.Options.Threads = Int(value, 1),
            ["--format"] = (request, value) =>
            {
                if (!Formats.TryGetValue(value, out var write)) throw new ArgumentException("--format is unknown: " + value + " (use " + string.Join(", ", Formats.Keys) + ")");
                request.Write = write;
            },
            ["--step-limit"] = (request, value) => request.Options.StepLimit = Int(value, 1),
            ["--pick"] = (request, value) =>
            {
                if (!CardPicks.Styles.TryGetValue(value, out var style)) throw new ArgumentException("--pick is unknown: " + value + " (use " + string.Join(", ", CardPicks.Styles.Keys) + ")");
                request.Options.Cards.Style = style;
            },
            ["--take"] = (request, value) => AddCards(request.Options.Cards.Take, "--take", value),
            ["--keep"] = (request, value) => AddCards(request.Options.Cards.Keep, "--keep", value),
            ["--avoid"] = (request, value) => AddCards(request.Options.Cards.Avoid, "--avoid", value)
        };

        private static void AddCards(HashSet<string> ids, string name, string value)
        {
            foreach (var id in value.Split(','))
            {
                if (id.Length == 0) throw new ArgumentException(name + " has an empty card id");
                if (!ids.Add(id)) throw new ArgumentException(name + " has " + id + " twice");
            }
        }

        internal static readonly Dictionary<string, Func<AdventureReport, string>> Formats = new Dictionary<string, Func<AdventureReport, string>>
        {
            ["table"] = WriteTable,
            ["json"] = WriteJson,
            ["runs"] = WriteRuns
        };

        public static int Run(string[] args, TextWriter output, TextWriter error)
        {
            try
            {
                var request = Parse(args);
                var watch = Stopwatch.StartNew();
                var report = AdventureExperiment.Run(request.Options);
                watch.Stop();
                output.Write(request.Write(report));
                var seconds = Math.Max(watch.Elapsed.TotalSeconds, 1e-9);
                error.WriteLine(string.Format(CultureInfo.InvariantCulture, "speed: {0} adventures in {1:F2} s, {2:F0} adventures/s, threads={3}",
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
                if (!Arguments.TryGetValue(name, out var apply)) throw new ArgumentException("unknown argument: " + name + " (the adventure mode takes " + string.Join(", ", Arguments.Keys) + ")");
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
            if (options.Routes.Count == 0) AddRoutes(options, string.Join(",", AdventureRoutes.Names));
            LabCli.CheckLastSeed(options.Seed, options.Games);
            return request;
        }

        /// <summary>쉼표로 나눈 도전 단계(0,1,2). 범위는 데이터를 읽은 뒤 본다.</summary>
        private static void AddChallenges(AdventureOptions options, string value)
        {
            foreach (var text in value.Split(','))
            {
                if (!int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var level)) throw new ArgumentException("--challenge must be whole numbers 0 or more: " + text);
                if (options.ChallengeLevels.Contains(level)) throw new ArgumentException("--challenge has " + level + " twice");
                options.ChallengeLevels.Add(level);
            }
        }

        private static void AddRoutes(AdventureOptions options, string value)
        {
            foreach (var name in value.Split(','))
            {
                if (!AdventureRoutes.TryGet(name, out var route)) throw new ArgumentException("--route is unknown: " + name + " (use " + string.Join(", ", AdventureRoutes.Names) + ")");
                if (options.Routes.Any(chosen => chosen.Name == name)) throw new ArgumentException("--route has " + name + " twice");
                options.Routes.Add((name, route));
            }
        }

        internal static string WriteTable(AdventureReport report)
        {
            var options = report.Options;
            var chapter = report.Data.Chapter;
            var text = new StringBuilder();
            text.Append(string.Format(CultureInfo.InvariantCulture, "adventures={0} seeds={1}..{2} chapter={3} rooms={4} cards={5}\n\n",
                options.Games, options.Seed, options.Seed + options.Games - 1, chapter.Id, chapter.RoomCount, options.Cards.Describe()));

            var depths = Enumerable.Range(0, chapter.RoomCount).ToList();
            var rows = new List<string[]> { new[] { "route", "runs", "win%", "95% range", "wins", "losses", "unfinished", "errors", "coins", "rounds/battle", "rounds/adventure", "round limit" }.Concat(depths.Select(d => "lost@" + d)).ToArray() };
            foreach (var s in report.Summaries)
            {
                rows.Add(new[] { s.Route, Whole(s.Runs.Count), Percent(s.WinRate, 1), Percent(s.WinLow, 1) + "-" + Percent(s.WinHigh, 1), Whole(s.Wins), Whole(s.Losses),
                    Whole(s.Unfinished), Whole(s.Errors), F(s.CoinsMean, 1), F(s.BattleRoundsMean, 2), F(s.AdventureRoundsMean, 1), Whole(s.RoundLimitLosses) }.Concat(s.LostAt.Select(n => Whole(n))).ToArray());
            }

            AppendColumns(text, rows, 1);
            text.Append("lost@N: adventures lost (died or ran out of rounds) in the room at depth N (0 is the first room, ").Append(chapter.LastDepth).Append(" the boss)\n");
            text.Append("rounds/battle: mean rounds of one battle. rounds/adventure: mean rounds summed over one adventure. round limit: adventures lost to the round limit.\n");
            foreach (var s in report.Summaries.Where(s => s.FirstError != null)) text.Append("first error ").Append(s.Route).Append(": ").Append(s.FirstError).Append('\n');

            foreach (var s in report.Summaries)
            {
                text.Append("\nrooms, route=").Append(s.Route).Append('\n');
                var kinds = new List<string[]> { new[] { "kind", "shown", "chosen", "choose%", "entered", "hp change%", "runs took", "win% took", "win% not" } };
                foreach (var k in s.RoomKinds)
                {
                    kinds.Add(new[] { k.Kind.ToString(), Whole(k.Shown), Whole(k.Chosen), Percent(k.ChooseRate, 1), Whole(k.Entered), Signed(k.HpChangeMean * 100, 1),
                        Whole(k.RunsTook), Percent(k.WinIfTook, 1), Percent(k.WinIfNotTook, 1) });
                }

                AppendColumns(text, kinds, 1);
            }

            foreach (var s in report.Summaries)
            {
                text.Append("\nencounters, route=").Append(s.Route).Append('\n');
                var encounters = new List<string[]> { new[] { "id", "node", "fights", "lost", "lost%", "rounds", "runs met", "win% met", "win% not" } };
                foreach (var e in s.Encounters)
                {
                    encounters.Add(new[] { e.Id, e.Node, Whole(e.Fights), Whole(e.Lost), Percent(e.Fights == 0 ? (double?)null : (double)e.Lost / e.Fights, 1), F(e.RoundsMean, 2),
                        Whole(e.RunsMet), Percent(e.WinIfMet, 1), Percent(e.WinIfNotMet, 1) });
                }

                AppendColumns(text, encounters, 1);
            }

            text.Append("\nshown: doors of that kind on crossroads. chosen: of those, doors taken. entered: rooms of that kind, fixed rooms too.\n");
            text.Append("hp change%: HP when leaving the room minus HP when entering, against max HP (a lost room ends at 0). win% took: adventures that took that kind of door at least once.\n");
            text.Append("win% not: the other adventures. fights, lost: battles with that encounter and battles lost there. win% met: adventures that fought it at least once.\n");

            foreach (var s in report.Summaries)
            {
                text.Append("\nrelics, route=").Append(s.Route).Append('\n');
                AppendColumns(text, PickRows(s.Relics), 1);
                text.Append("\ncards, route=").Append(s.Route).Append('\n');
                AppendColumns(text, PickRows(s.Cards), 1);
            }

            text.Append(report.Options.Cards.IsDefault
                ? "\nCards and relics are picked at random (never skipped), so pick% is about 1 in the number shown. win% picked: adventures that picked it at least once;\n"
                : "\nRelics are picked at random. Cards are picked by cards=" + report.Options.Cards.Describe() + " (see the first line), so pick% is not 1 in the number shown. win% picked: adventures that picked it at least once;\n");
            text.Append("long adventures see more offers, so this leans to what is offered late. win% not: adventures that never picked it (offered or not).\n");
            text.Append("win% passed: adventures that were offered it and never picked it. Like the pickers they lived at least to one offer, so picked against passed is fairer\n");
            text.Append("than picked against not, but it does not match when or how often each was offered.\n");
            return text.ToString();
        }

        private static List<string[]> PickRows(IEnumerable<PickRow> picks)
        {
            var rows = new List<string[]> { new[] { "id", "offered", "picked", "pick%", "runs", "win% picked", "runs not", "win% not", "runs passed", "win% passed" } };
            rows.AddRange(picks.Select(p => new[] { p.Id, Whole(p.Offered), Whole(p.Picked), Percent(p.PickRate, 1), Whole(p.Runs), Percent(p.WinIfPicked, 1),
                Whole(p.RunsNotPicked), Percent(p.WinIfNotPicked, 1), Whole(p.RunsPassed), Percent(p.WinIfPassed, 1) }));
            return rows;
        }

        /// <summary>모험마다 한 줄 JSON. 방법 순서로, 방법 안에서는 시드 순서다. 카드별로 고른 런과 아닌 런을 다른 조건으로 나눠 볼 때 쓴다.</summary>
        internal static string WriteRuns(AdventureReport report)
        {
            var text = new StringBuilder();
            foreach (var s in report.Summaries)
            {
                foreach (var run in s.Runs)
                {
                    text.Append(JsonSerializer.Serialize(new
                    {
                        route = s.Route, seed = run.Seed, outcome = run.Outcome.ToString(), lostAt = run.LostAt, error = run.Error,
                        offers = run.Offers, picked = run.CardsPicked, pickDepths = run.PickDepths, replaced = run.Replaced,
                        relicsOffered = run.RelicsOffered, relics = run.RelicsPicked, coins = run.Coins,
                        rooms = run.Rooms.Select(room => room.Kind.ToString()),
                        fights = run.Fights.Select(fight => new { depth = fight.Depth, encounter = fight.EncounterId, rounds = fight.Rounds, outcome = fight.Outcome.ToString(), reason = fight.Reason.ToString() })
                    })).Append('\n');
                }
            }

            return text.ToString();
        }

        internal static string WriteJson(AdventureReport report)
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

                void Picks(string name, IEnumerable<PickRow> rows)
                {
                    json.WriteStartArray(name);
                    foreach (var p in rows)
                    {
                        json.WriteStartObject();
                        json.WriteString("id", p.Id);
                        json.WriteNumber("offered", p.Offered);
                        json.WriteNumber("picked", p.Picked);
                        Number("pickRate", p.PickRate);
                        json.WriteNumber("runs", p.Runs);
                        Number("winRateIfPicked", p.WinIfPicked);
                        json.WriteNumber("runsNotPicked", p.RunsNotPicked);
                        Number("winRateIfNotPicked", p.WinIfNotPicked);
                        json.WriteNumber("runsPassed", p.RunsPassed);
                        Number("winRateIfPassed", p.WinIfPassed);
                        json.WriteEndObject();
                    }

                    json.WriteEndArray();
                }

                json.WriteStartObject();
                json.WriteNumber("adventures", options.Games);
                json.WriteNumber("firstSeed", options.Seed);
                json.WriteString("chapter", report.Data.Chapter.Id);
                json.WriteString("cards", options.Cards.Describe());
                json.WriteStartArray("routes");
                foreach (var s in report.Summaries)
                {
                    json.WriteStartObject();
                    json.WriteString("route", s.Route);
                    json.WriteNumber("runs", s.Runs.Count);
                    json.WriteNumber("wins", s.Wins);
                    json.WriteNumber("losses", s.Losses);
                    json.WriteNumber("unfinished", s.Unfinished);
                    json.WriteNumber("errors", s.Errors);
                    Number("winRate", s.WinRate);
                    Number("winRateLow95", s.WinRate == null ? (double?)null : s.WinLow);
                    Number("winRateHigh95", s.WinRate == null ? (double?)null : s.WinHigh);
                    Number("coinsMean", s.CoinsMean);
                    Number("battleRoundsMean", s.BattleRoundsMean);
                    json.WriteNumber("battleRoundsMax", s.BattleRoundsMax);
                    Number("adventureRoundsMean", s.AdventureRoundsMean);
                    json.WriteNumber("roundLimitLosses", s.RoundLimitLosses);
                    json.WriteStartArray("lostAt");
                    foreach (var n in s.LostAt) json.WriteNumberValue(n);
                    json.WriteEndArray();
                    json.WriteStartArray("rooms");
                    foreach (var k in s.RoomKinds)
                    {
                        json.WriteStartObject();
                        json.WriteString("kind", k.Kind.ToString());
                        json.WriteNumber("shown", k.Shown);
                        json.WriteNumber("chosen", k.Chosen);
                        Number("chooseRate", k.ChooseRate);
                        json.WriteNumber("entered", k.Entered);
                        Number("hpChangeMean", k.HpChangeMean);
                        json.WriteNumber("runsTook", k.RunsTook);
                        Number("winRateIfTook", k.WinIfTook);
                        Number("winRateIfNotTook", k.WinIfNotTook);
                        json.WriteEndObject();
                    }

                    json.WriteEndArray();
                    json.WriteStartArray("encounters");
                    foreach (var e in s.Encounters)
                    {
                        json.WriteStartObject();
                        json.WriteString("id", e.Id);
                        json.WriteString("node", e.Node);
                        json.WriteNumber("fights", e.Fights);
                        json.WriteNumber("lost", e.Lost);
                        Number("roundsMean", e.RoundsMean);
                        json.WriteNumber("runsMet", e.RunsMet);
                        Number("winRateIfMet", e.WinIfMet);
                        Number("winRateIfNotMet", e.WinIfNotMet);
                        json.WriteEndObject();
                    }

                    json.WriteEndArray();
                    Picks("relics", s.Relics);
                    Picks("cards", s.Cards);
                    json.WriteEndObject();
                }

                json.WriteEndArray();
                json.WriteEndObject();
            }

            return Encoding.UTF8.GetString(stream.ToArray()) + "\n";
        }
    }
}
