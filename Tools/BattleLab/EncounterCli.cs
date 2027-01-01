using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;

namespace DungeonGO2.BattleLab
{
    /// <summary>
    /// --encounters 로 들어온 터미널 입력. 구성표의 진행도마다 구성별 승률과 잃은 HP 를 쓴다.
    /// 예: --encounters enc_chapter_1 --games 500 --relics all --format table
    /// </summary>
    internal static class EncounterCli
    {
        internal sealed class Request
        {
            public EncounterOptions Options { get; } = new EncounterOptions();
            public Func<EncounterReport, string> Write { get; set; } = EncounterLab.WriteTable;
        }

        private static readonly Dictionary<string, Func<EncounterReport, string>> Formats = new Dictionary<string, Func<EncounterReport, string>>
        {
            ["table"] = EncounterLab.WriteTable,
            ["csv"] = EncounterLab.WriteCsv
        };

        private static readonly Dictionary<string, Action<Request, string>> Arguments = new Dictionary<string, Action<Request, string>>
        {
            ["--encounters"] = (request, value) => request.Options.Table = value,
            ["--data"] = (request, value) => request.Options.Data = value,
            ["--chapter"] = (request, value) => request.Options.Chapter = Int(value, 1),
            ["--games"] = (request, value) => request.Options.Games = Int(value, 1),
            ["--start-hp"] = (request, value) =>
            {
                var percent = Int(value, 1);
                if (percent > 100) throw new ArgumentException("--start-hp must be between 1 and 100: " + value);
                request.Options.StartHpPercent = percent;
            },
            ["--seed"] = (request, value) => request.Options.Seed = Int(value, int.MinValue),
            ["--gap"] = (request, value) =>
            {
                if (!double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var gap) || gap < 0 || gap > 100)
                    throw new ArgumentException("--gap must be a number between 0 and 100: " + value);
                request.Options.GapPoints = gap;
            },
            ["--relics"] = (request, value) =>
            {
                if (value != "all" && value != "none") throw new ArgumentException("--relics must be all or none: " + value);
                request.Options.Relics = value == "all";
            },
            ["--threads"] = (request, value) => request.Options.Threads = Int(value, 1),
            ["--step-limit"] = (request, value) => request.Options.StepLimit = Int(value, 1),
            ["--format"] = (request, value) =>
            {
                if (!Formats.TryGetValue(value, out var write)) throw new ArgumentException("--format is unknown: " + value + " (use " + string.Join(", ", Formats.Keys) + ")");
                request.Write = write;
            }
        };

        public static int Run(string[] args, TextWriter output, TextWriter error)
        {
            try
            {
                var request = Parse(args);
                var watch = Stopwatch.StartNew();
                var report = EncounterLab.Run(request.Options);
                watch.Stop();

                output.Write(request.Write(report));
                var seconds = Math.Max(watch.Elapsed.TotalSeconds, 1e-9);
                error.WriteLine(string.Format(CultureInfo.InvariantCulture, "speed: {0} games in {1:F2} s, {2:F0} games/s, threads={3}",
                    report.TotalGames, seconds, report.TotalGames / seconds, request.Options.Threads));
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
                if (!Arguments.TryGetValue(name, out var apply)) throw new ArgumentException("unknown argument: " + name + " (use " + string.Join(", ", Arguments.Keys) + ")");
                if (i + 1 >= args.Length) throw new ArgumentException(name + " needs a value");
                if (!given.Add(name)) throw new ArgumentException(name + " is given twice");
                apply(request, args[i + 1]);
            }

            if ((long)request.Options.Seed + request.Options.Games - 1 > int.MaxValue) throw new ArgumentException("--seed plus --games goes past the largest seed");
            return request;
        }

        private static int Int(string value, int min)
        {
            if (!int.TryParse(value, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var number) || number < min)
                throw new ArgumentException("the value must be a whole number of at least " + min + ": " + value);
            return number;
        }
    }
}
