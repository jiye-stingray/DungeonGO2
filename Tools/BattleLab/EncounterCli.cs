using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using DungeonGO2.Battle;

namespace DungeonGO2.BattleLab
{
    /// <summary>
    /// --encounters 로 들어온 터미널 입력을 읽고 결과를 쓴다. 구성표의 진행도마다 구성별 승률과 잃은 HP 다.
    /// 예: --encounters enc_chapter_1 --games 500 --start-hp 30 --relics all --format table
    /// </summary>
    internal static class EncounterCli
    {
        internal sealed class Request
        {
            public EncounterOptions Options { get; } = new EncounterOptions();
            public Func<EncounterReport, string> Write { get; set; } = WriteTable;
        }

        private static readonly Dictionary<string, Func<EncounterReport, string>> Formats = new Dictionary<string, Func<EncounterReport, string>>
        {
            ["table"] = WriteTable,
            ["csv"] = WriteCsv
        };

        private static readonly Dictionary<string, Action<Request, string>> Arguments = new Dictionary<string, Action<Request, string>>
        {
            ["--encounters"] = (request, value) => request.Options.Table = value,
            ["--data"] = (request, value) => request.Options.Data = value,
            ["--chapter"] = (request, value) => request.Options.Chapter = LabCli.Int(value, 1),
            ["--games"] = (request, value) => request.Options.Games = LabCli.Int(value, 1),
            ["--seed"] = (request, value) => request.Options.Seed = LabCli.Int(value, int.MinValue),
            ["--start-hp"] = (request, value) =>
            {
                var percent = LabCli.Int(value, 1);
                if (percent > 100) throw new FormatException("must be 100 or less");
                request.Options.StartHpPercent = percent;
            },
            ["--gap"] = (request, value) =>
            {
                // NaN 은 어떤 비교도 참이 아니라 표시가 사라지므로 범위 비교를 참으로 통과해야만 받는다.
                if (!double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var gap) || !(gap >= 0 && gap <= 100))
                    throw new FormatException("must be a number from 0 to 100: " + value);
                request.Options.GapPoints = gap;
            },
            ["--relics"] = (request, value) =>
            {
                if (value != "all" && value != "none") throw new FormatException("must be all or none: " + value);
                request.Options.Relics = value == "all";
            },
            ["--threads"] = (request, value) => request.Options.Threads = LabCli.Int(value, 1),
            ["--step-limit"] = (request, value) => request.Options.StepLimit = LabCli.Int(value, 1),
            ["--format"] = (request, value) =>
            {
                if (!Formats.TryGetValue(value, out var write)) throw new FormatException("is unknown: " + value + " (use " + string.Join(", ", Formats.Keys) + ")");
                request.Write = write;
            }
        };

        public static int Run(string[] args, TextWriter output, TextWriter error)
        {
            try
            {
                var request = Parse(args);
                var watch = Stopwatch.StartNew();
                var report = EncounterLab.Run(request.Options, () => new AutoStyle());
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
                try
                {
                    apply(request, args[i + 1]);
                }
                catch (FormatException e)
                {
                    throw new ArgumentException(name + " " + e.Message);
                }
            }

            LabCli.CheckLastSeed(request.Options.Seed, request.Options.Games);
            return request;
        }

        // 쓰기

        private const string None = "-";

        private static string Percent(double value) => value.ToString("F1", CultureInfo.InvariantCulture);

        private static string Signed(double value) => (value >= 0 ? "+" : "") + Percent(value);

        private static string Stopped(EncounterRow row) =>
            (row.Unfinished > 0 ? " unfinished=" + row.Unfinished : "") + (row.Errors > 0 ? " errors=" + row.Errors + " " + row.FirstError : "");

        internal static string WriteTable(EncounterReport report)
        {
            var text = new StringBuilder();
            var options = report.Options;
            text.AppendLine(string.Format(CultureInfo.InvariantCulture, "encounters table={0} chapter={1} games={2} seed={3} gap>{4}%p",
                options.Table, options.Chapter, options.Games, options.Seed, Percent(options.GapPoints)));
            text.AppendLine($"player={EncounterLab.Character} weapon={EncounterLab.Weapon} pets=first {BattleSetup.MaxCompanions} of pets.json, no cards, start HP {options.StartHpPercent}% each battle");
            text.AppendLine();
            text.AppendLine("depth  node   encounter                 trait            win%   hpLost%  rounds  gap");
            foreach (var row in report.Rows)
                text.AppendLine(string.Format(CultureInfo.InvariantCulture, "{0,5}  {1,-6} {2,-25} {3,-15} {4,6}  {5,7}  {6,6:F1}  {7}{8}",
                    row.Depth, row.Node, row.Encounter, row.Trait ?? None, Percent(row.WinPercent), Percent(row.HpLostPercent), row.RoundsMean,
                    row.Gap ? "GAP" : "", Stopped(row)));

            if (report.RelicRows.Count > 0)
            {
                text.AppendLine();
                text.AppendLine("relic                win%   diff%p  hpLost%  diff%p  gaps   (all rows without a trait, same seeds)");
                foreach (var line in EncounterLab.RelicLines(report))
                {
                    var gaps = line.Relic == null ? report.Rows.Count(row => row.Trait == null && row.Gap) : report.RelicRows.Count(row => row.Relic == line.Relic && row.Gap);
                    text.AppendLine(string.Format(CultureInfo.InvariantCulture, "{0,-18} {1,6}  {2,6}  {3,7}  {4,6}  {5,4}",
                        line.Relic ?? None, Percent(line.Win), Signed(line.Win - line.BaseWin), Percent(line.HpLost), Signed(line.HpLost - line.BaseHpLost), gaps));
                }

                foreach (var row in report.RelicRows.Where(row => row.Unfinished + row.Errors > 0))
                    text.AppendLine(string.Format(CultureInfo.InvariantCulture, "{0} depth {1} {2}:{3}", row.Relic, row.Depth, row.Encounter, Stopped(row)));
            }

            return text.ToString();
        }

        internal static string WriteCsv(EncounterReport report)
        {
            var text = new StringBuilder();
            text.AppendLine("depth,node,encounter,trait,relic,games,finished,wins,unfinished,errors,winPercent,hpLostPercent,roundsMean,gap");
            foreach (var row in report.Rows.Concat(report.RelicRows))
                text.AppendLine(string.Join(",", LabCli.Whole(row.Depth), row.Node, row.Encounter, row.Trait ?? None, row.Relic ?? None,
                    LabCli.Whole(row.Games), LabCli.Whole(row.Finished), LabCli.Whole(row.Wins), LabCli.Whole(row.Unfinished), LabCli.Whole(row.Errors),
                    Percent(row.WinPercent), Percent(row.HpLostPercent), row.RoundsMean.ToString("F2", CultureInfo.InvariantCulture), row.Gap ? "1" : "0"));
            return text.ToString();
        }
    }
}
