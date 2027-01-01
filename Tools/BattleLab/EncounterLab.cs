using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using DungeonGO2.Battle;
using DungeonGO2.Battle.Data;
using DungeonGO2.Battle.Monsters;
using DungeonGO2.Battle.Relics;
using DungeonGO2.Hero;

namespace DungeonGO2.BattleLab
{
    /// <summary>구성 실험에 줄 것. 데이터 폴더는 BattleLab 출력 폴더의 복사본이다.</summary>
    internal sealed class EncounterOptions
    {
        public string Data { get; set; } = AppContext.BaseDirectory;
        public string Table { get; set; } = "enc_chapter_1";
        public int Chapter { get; set; } = 1;
        public int Games { get; set; } = 500;
        public int Seed { get; set; } = 1;
        /// <summary>같은 진행도·노드의 구성끼리 승률이나 잃은 HP 의 차이가 이보다 크면(퍼센트포인트) 표시한다.</summary>
        public double GapPoints { get; set; } = 20;
        /// <summary>판을 시작할 때 플레이어 HP 를 최대 HP 의 몇 퍼센트로 둘지. 런 중간처럼 HP 가 깎인 채로 들어가는 전투를 본다.</summary>
        public int StartHpPercent { get; set; } = 100;
        /// <summary>유물마다 같은 판을 다시 돌려 차이를 낸다.</summary>
        public bool Relics { get; set; }
        public int Threads { get; set; } = Environment.ProcessorCount;
        public int StepLimit { get; set; } = 100000;
    }

    /// <summary>구성 하나(엘리트면 특성까지)를 한 진행도에서 돌린 숫자.</summary>
    internal sealed class EncounterRow
    {
        public int Depth { get; set; }
        public EncounterNode Node { get; set; }
        public string Encounter { get; set; }
        /// <summary>특성이 없으면 "-" 다.</summary>
        public string Trait { get; set; }
        /// <summary>유물 실험에서 플레이어가 가진 유물. 없으면 "-" 다.</summary>
        public string Relic { get; set; }
        public int Games { get; set; }
        public int Wins { get; set; }
        public int Errors { get; set; }
        public string FirstError { get; set; }
        /// <summary>모든 판에서 잃은 HP(시작 HP − 끝 HP)의 평균을 최대 HP 의 퍼센트로. 진 판은 끝 HP 를 0 으로 센다.</summary>
        public double HpLostPercent { get; set; }
        public double RoundsMean { get; set; }
        /// <summary>같은 진행도·노드 안에서 승률이나 잃은 HP 의 가장 큰 값과 가장 작은 값의 차이가 기준을 넘는다.</summary>
        public bool Gap { get; set; }

        public double WinPercent => Games == 0 ? 0 : 100.0 * Wins / Games;
    }

    internal sealed class EncounterReport
    {
        public EncounterReport(EncounterOptions options, IReadOnlyList<EncounterRow> rows, IReadOnlyList<EncounterRow> relicRows)
        {
            Options = options;
            Rows = rows;
            RelicRows = relicRows;
        }

        public EncounterOptions Options { get; }
        /// <summary>진행도, 노드, 구성 파일 순서, 특성 파일 순서다.</summary>
        public IReadOnlyList<EncounterRow> Rows { get; }
        /// <summary>유물을 하나씩 가진 판. 유물 순서, 그 안은 Rows 의 특성 없는 줄 순서다. 유물 실험을 하지 않으면 비어 있다.</summary>
        public IReadOnlyList<EncounterRow> RelicRows { get; }
        public int TotalGames => Rows.Concat(RelicRows).Sum(row => row.Games);
    }

    /// <summary>
    /// 구성표의 진행도마다 맞는 구성을 같은 시드 묶음으로 돌린다(기획서 12 규칙 2·3·7 의 숫자 확인).
    /// 플레이어는 기사, 무기 스킬 skill_fireball, 펫 셋(레벨 1)이고 카드는 없다. 한 판마다 HP 가 가득 찬 채로 시작한다.
    /// </summary>
    internal static class EncounterLab
    {
        public const string Character = "char_knight";
        public const string Weapon = "skill_fireball";
        /// <summary>판 설정(전투 설정과 자동전투 정책)을 가져오는 판. 적과 플레이어는 바꾼다.</summary>
        public const string BaseBattle = "sample-battle.json";

        public static EncounterReport Run(EncounterOptions options)
        {
            var data = Load(options);
            var jobs = new List<(EncounterRow Row, Func<int, BattleSetup> Make)>();
            foreach (var (depth, node, encounter) in Slots(data.Book, options.Table))
            {
                var traits = node == EncounterNode.Elite ? new EliteTraitDef[] { null }.Concat(data.Book.Traits.Traits) : new EliteTraitDef[] { null };
                foreach (var trait in traits)
                    jobs.Add((new EncounterRow { Depth = depth, Node = node, Encounter = encounter.Id, Trait = trait?.Id ?? "-", Relic = "-" },
                        seed => data.Setup(encounter, depth, options, trait, null, seed)));
            }

            var relicJobs = new List<(EncounterRow Row, Func<int, BattleSetup> Make)>();
            if (options.Relics)
            {
                var plain = Slots(data.Book, options.Table).ToArray();
                foreach (var relic in data.Relics.Relics)
                foreach (var (depth, node, encounter) in plain)
                    relicJobs.Add((new EncounterRow { Depth = depth, Node = node, Encounter = encounter.Id, Trait = "-", Relic = relic.Id },
                        seed => data.Setup(encounter, depth, options, null, relic, seed)));
            }

            foreach (var job in jobs.Concat(relicJobs)) Play(options, job.Row, job.Make);
            MarkGaps(jobs.Select(job => job.Row).ToArray(), options.GapPoints);
            return new EncounterReport(options, jobs.Select(job => job.Row).ToArray(), relicJobs.Select(job => job.Row).ToArray());
        }

        /// <summary>구성표가 정한 노드와 진행도마다 후보 구성. 진행도, 노드, 파일 순서다.</summary>
        private static IEnumerable<(int Depth, EncounterNode Node, EncounterDef Encounter)> Slots(MonsterBook book, string tableId)
        {
            var table = book.Table(tableId);
            var depths = table.Required.Values.SelectMany(range => Enumerable.Range(range.Min, range.Max - range.Min + 1)).Distinct().OrderBy(depth => depth);
            foreach (var depth in depths)
            foreach (var node in table.Required.Keys.OrderBy(node => node).Where(node => table.Required[node].Contains(depth)))
            foreach (var encounter in book.Candidates(tableId, node, depth))
                yield return (depth, node, encounter);
        }

        /// <summary>
        /// 같은 진행도·노드의 줄끼리만 비교한다. 노드가 다르면 일부러 난이도가 다르다.
        /// 한 판마다 HP 가 가득 찬 채로 시작해 승률이 모두 100% 일 수 있으므로 잃은 HP 도 함께 본다.
        /// </summary>
        internal static void MarkGaps(IReadOnlyList<EncounterRow> rows, double gapPoints)
        {
            foreach (var group in rows.GroupBy(row => (row.Depth, row.Node)))
            {
                var gap = group.Max(row => row.WinPercent) - group.Min(row => row.WinPercent) > gapPoints
                    || group.Max(row => row.HpLostPercent) - group.Min(row => row.HpLostPercent) > gapPoints;
                foreach (var row in group) row.Gap = gap;
            }
        }

        private static void Play(EncounterOptions options, EncounterRow row, Func<int, BattleSetup> make)
        {
            if (!PlayStyles.TryGet("auto", out var auto)) throw new InvalidOperationException("the auto play style is missing");
            var games = new GameResult[options.Games];
            Parallel.For(0, options.Games, new ParallelOptions { MaxDegreeOfParallelism = options.Threads },
                () => auto.Create(),
                (i, _, style) =>
                {
                    games[i] = GameRunner.Play(seed => BattleFiles.Start(make(seed)), style, options.Seed + i, options.StepLimit);
                    return style;
                },
                _ => { });

            var finished = games.Where(game => game.Finished).ToArray();
            row.Games = games.Length;
            row.Wins = games.Count(game => game.Outcome == Outcome.Win);
            row.Errors = games.Length - finished.Length;
            row.FirstError = games.FirstOrDefault(game => game.Error != null)?.Error;
            row.HpLostPercent = finished.Length == 0 ? 0 : finished.Average(game =>
                100.0 * (StartHp(game.PlayerMaxHp, options.StartHpPercent) - (game.Outcome == Outcome.Win ? game.PlayerHp : 0)) / game.PlayerMaxHp);
            row.RoundsMean = finished.Length == 0 ? 0 : finished.Average(game => game.Rounds);
        }

        /// <summary>최대 HP 의 percent 퍼센트를 버린 값. 1 보다 작아지지 않는다.</summary>
        internal static int StartHp(int maxHp, int percent) => Math.Max(1, (int)((long)maxHp * percent / 100));

        private sealed class LabData
        {
            public BattleDataReader Reader;
            public byte[] BaseBattle;
            public MonsterBook Book;
            public RelicBook Relics;
            public CharacterDef Character;
            public SkillDef Weapon;
            public PetDef[] Pets;

            public BattleSetup Setup(EncounterDef encounter, int depth, EncounterOptions options, EliteTraitDef trait, RelicDef relic, int seed)
            {
                var setup = Reader.Battle(BaseBattle, seed);
                var loadout = new PlayerLoadout { Character = Character, WeaponSkill = Weapon, Pets = Pets.Select(pet => new PetInstance(pet)).ToArray() };
                if (relic != null)
                {
                    loadout.RunSkills = relic.RunSkills().ToList();
                    loadout.RunModifiers = relic.RunModifiers(0).ToList();
                }

                var party = PartyAssembler.Assemble(loadout);
                if (options.StartHpPercent < 100)
                {
                    var maxHp = new StatSheet(party.Player.BaseStats, party.Player.Modifiers, setup.Config.StatLimits).Final[StatType.Hp].Whole;
                    party.Player.StartHp = StartHp(maxHp, options.StartHpPercent);
                }

                party.ApplyTo(setup);
                return EncounterAssembler.Assemble(Book, encounter, depth, options.Chapter, trait).ApplyTo(setup);
            }
        }

        private static LabData Load(EncounterOptions options)
        {
            byte[] Bytes(params string[] path)
            {
                var file = Path.Combine(new[] { options.Data }.Concat(path).ToArray());
                try
                {
                    return File.ReadAllBytes(file);
                }
                catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
                {
                    throw new ArgumentException(file + ": " + e.Message);
                }
            }

            var reader = new BattleDataReader(Bytes("skills.json"), Bytes("statuses.json"), Bytes("battle-config.json"));
            var book = reader.Monsters(Bytes("Monster", "monsters.json"), Bytes("Monster", "patterns.json"), Bytes("Monster", "encounters.json"),
                Bytes("Monster", "elite-traits.json"));
            book.Table(options.Table);
            if (options.Chapter < 1) throw new ArgumentException("--chapter must be 1 or more");
            var data = new LabData
            {
                Reader = reader,
                BaseBattle = Bytes(BaseBattle),
                Book = book,
                Relics = reader.Relics(Bytes("Relic", "relics.json")),
                Character = reader.Characters(Bytes("characters.json")).Single(character => character.Id == Character),
                Weapon = reader.Skills.Single(skill => skill.Id == Weapon),
                Pets = reader.Pets(Bytes("pets.json")).Take(BattleSetup.MaxCompanions).ToArray()
            };
            return data;
        }

        // 쓰기

        private static string Percent(double value) => value.ToString("F1", CultureInfo.InvariantCulture);

        public static string WriteTable(EncounterReport report)
        {
            var text = new StringBuilder();
            var options = report.Options;
            text.AppendLine($"encounters table={options.Table} chapter={options.Chapter} games={options.Games} seed={options.Seed} gap>{Percent(options.GapPoints)}%p");
            text.AppendLine($"player={Character} weapon={Weapon} pets=first {BattleSetup.MaxCompanions} of pets.json, no cards, start HP {options.StartHpPercent}% each battle");
            text.AppendLine();
            text.AppendLine("depth  node   encounter                 trait            win%   hpLost%  rounds  gap");
            foreach (var row in report.Rows)
                text.AppendLine(string.Format(CultureInfo.InvariantCulture, "{0,5}  {1,-6} {2,-25} {3,-15} {4,6}  {5,7}  {6,6:F1}  {7}{8}",
                    row.Depth, row.Node, row.Encounter, row.Trait, Percent(row.WinPercent), Percent(row.HpLostPercent), row.RoundsMean, row.Gap ? "GAP" : "",
                    row.Errors > 0 ? " errors=" + row.Errors + " " + row.FirstError : ""));

            if (report.RelicRows.Count > 0)
            {
                text.AppendLine();
                text.AppendLine("relic                win%   diff%p  hpLost%  diff%p   (all rows without a trait, same seeds)");
                var baseline = report.Rows.Where(row => row.Trait == "-").ToArray();
                foreach (var line in RelicLines(baseline, report.RelicRows))
                    text.AppendLine(string.Format(CultureInfo.InvariantCulture, "{0,-18} {1,6}  {2,6}  {3,7}  {4,6}",
                        line.Relic, Percent(line.Win), Signed(line.Win - line.BaseWin), Percent(line.HpLost), Signed(line.HpLost - line.BaseHpLost)));
            }

            return text.ToString();
        }

        private static string Signed(double value) => (value >= 0 ? "+" : "") + Percent(value);

        /// <summary>유물 없음과 유물마다, 같은 줄 묶음의 승률과 잃은 HP 평균. 줄마다 판 수가 같아 줄 평균이 판 평균이다.</summary>
        internal static IEnumerable<(string Relic, double Win, double HpLost, double BaseWin, double BaseHpLost)> RelicLines(IReadOnlyList<EncounterRow> baseline,
            IReadOnlyList<EncounterRow> relicRows)
        {
            var baseWin = baseline.Average(row => row.WinPercent);
            var baseHp = baseline.Average(row => row.HpLostPercent);
            yield return ("-", baseWin, baseHp, baseWin, baseHp);
            foreach (var group in relicRows.GroupBy(row => row.Relic))
                yield return (group.Key, group.Average(row => row.WinPercent), group.Average(row => row.HpLostPercent), baseWin, baseHp);
        }

        public static string WriteCsv(EncounterReport report)
        {
            var text = new StringBuilder();
            text.AppendLine("depth,node,encounter,trait,relic,games,wins,winPercent,hpLostPercent,roundsMean,gap,errors");
            foreach (var row in report.Rows.Concat(report.RelicRows))
                text.AppendLine(string.Join(",", row.Depth.ToString(CultureInfo.InvariantCulture), row.Node, row.Encounter, row.Trait, row.Relic,
                    row.Games.ToString(CultureInfo.InvariantCulture), row.Wins.ToString(CultureInfo.InvariantCulture), Percent(row.WinPercent), Percent(row.HpLostPercent),
                    row.RoundsMean.ToString("F2", CultureInfo.InvariantCulture), row.Gap ? "1" : "0", row.Errors.ToString(CultureInfo.InvariantCulture)));
            return text.ToString();
        }
    }
}
