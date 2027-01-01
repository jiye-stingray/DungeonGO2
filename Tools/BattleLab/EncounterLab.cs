using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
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
        /// <summary>판을 시작할 때 플레이어 HP 를 최대 HP 의 몇 퍼센트로 둘지. 런 중간처럼 HP 가 깎인 채로 들어가는 전투를 본다.</summary>
        public int StartHpPercent { get; set; } = 100;
        /// <summary>같은 진행도·노드의 구성끼리 승률이나 잃은 HP 의 차이가 이보다 크면(퍼센트포인트) 표시한다.</summary>
        public double GapPoints { get; set; } = 20;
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
        /// <summary>붙인 엘리트 특성. 없으면 null 이다.</summary>
        public string Trait { get; set; }
        /// <summary>유물 실험에서 플레이어가 가진 유물. 없으면 null 이다.</summary>
        public string Relic { get; set; }
        public int Games { get; set; }
        /// <summary>승패가 난 판. 승률과 잃은 HP 는 이 판들만 본다.</summary>
        public int Finished { get; set; }
        public int Wins { get; set; }
        /// <summary>Step 상한까지 끝나지 않은 판.</summary>
        public int Unfinished { get; set; }
        /// <summary>예외가 난 판.</summary>
        public int Errors { get; set; }
        public string FirstError { get; set; }
        /// <summary>승패가 난 판에서 잃은 HP(시작 HP − 끝 HP)의 평균을 최대 HP 의 퍼센트로. 진 판은 끝 HP 를 0 으로 센다. 승패가 난 판이 없으면 null 이다.</summary>
        public double? HpLostPercent { get; set; }
        public double? RoundsMean { get; set; }
        /// <summary>같은 유물·진행도·노드 안에서 승률이나 잃은 HP 의 가장 큰 값과 가장 작은 값의 차이가 기준을 넘는다.</summary>
        public bool Gap { get; set; }

        /// <summary>승패가 난 판이 없으면 null 이다.</summary>
        public double? WinPercent => Finished == 0 ? (double?)null : 100.0 * Wins / Finished;
    }

    /// <summary>유물 하나(Relic 이 null 이면 유물 없음)를 가진 특성 없는 줄 묶음의 평균과, 유물 없음과의 차이.</summary>
    internal sealed class RelicLine
    {
        public string Relic { get; set; }
        public double? WinPercent { get; set; }
        public double? HpLostPercent { get; set; }
        public double? WinDiff { get; set; }
        public double? HpLostDiff { get; set; }
        /// <summary>그 묶음에서 GAP 이 붙은 줄 수.</summary>
        public int Gaps { get; set; }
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
        /// <summary>유물 없이 돌린 줄. 진행도, 노드, 구성 파일 순서, 특성 없음 뒤 특성 파일 순서다.</summary>
        public IReadOnlyList<EncounterRow> Rows { get; }
        /// <summary>유물을 하나씩 가진 판. 유물 순서, 그 안은 Rows 의 특성 없는 줄 순서다. 유물 실험을 하지 않으면 비어 있다.</summary>
        public IReadOnlyList<EncounterRow> RelicRows { get; }
        public int TotalGames => Rows.Concat(RelicRows).Sum(row => row.Games);
    }

    /// <summary>
    /// 구성표의 진행도마다 맞는 구성을 같은 시드 묶음으로 돌린다(기획서 12 규칙 2·3·7 의 숫자 확인).
    /// 플레이어는 기사, 무기 스킬 skill_fireball, 펫 셋(레벨 1)이고 카드는 없다. 결과를 쓰는 일은 <see cref="EncounterCli"/> 가 한다.
    /// </summary>
    internal static class EncounterLab
    {
        public const string Character = "char_knight";
        public const string Weapon = "skill_fireball";
        /// <summary>판 설정(전투 설정과 자동전투 정책)을 가져오는 판. 적과 플레이어는 바꾼다.</summary>
        public const string BaseBattle = "sample-battle.json";

        /// <param name="style">판마다 행동을 고르는 방식. 스레드마다 하나씩 만든다.</param>
        public static EncounterReport Run(EncounterOptions options, Func<PlayStyle> style)
        {
            if (style == null) throw new ArgumentNullException(nameof(style));
            var data = Load(options);
            var slots = Slots(data.Book, options.Table).ToArray();
            var jobs = new List<(EncounterRow Row, Func<int, BattleSetup> Make)>();
            foreach (var (depth, node, encounter) in slots)
            {
                var traits = node == EncounterNode.Elite ? data.Book.Traits.Traits.Prepend(null) : new EliteTraitDef[] { null };
                foreach (var trait in traits)
                    jobs.Add((new EncounterRow { Depth = depth, Node = node, Encounter = encounter.Id, Trait = trait?.Id },
                        seed => data.Setup(encounter, depth, options, trait, null, seed)));
            }

            var relicJobs = new List<(EncounterRow Row, Func<int, BattleSetup> Make)>();
            if (options.Relics)
            {
                foreach (var relic in data.Relics.Relics)
                foreach (var (depth, node, encounter) in slots)
                    relicJobs.Add((new EncounterRow { Depth = depth, Node = node, Encounter = encounter.Id, Relic = relic.Id },
                        seed => data.Setup(encounter, depth, options, null, relic, seed)));
            }

            // 판을 돌리기 전에 모든 판을 한 번 만들어 본다. 잘못된 입력(큰 챕터의 스탯 넘침 같은)이 병렬 실행 안이 아니라 여기서 ArgumentException 으로 나온다.
            foreach (var job in jobs.Concat(relicJobs)) BattleFiles.Start(job.Make(options.Seed));
            foreach (var job in jobs.Concat(relicJobs)) Play(options, style, job.Row, job.Make);
            var rows = jobs.Select(job => job.Row).ToArray();
            var relicRows = relicJobs.Select(job => job.Row).ToArray();
            MarkGaps(rows.Concat(relicRows).ToArray(), options.GapPoints);
            return new EncounterReport(options, rows, relicRows);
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
        /// 같은 유물·진행도·노드의 줄끼리만 비교한다. 노드가 다르면 일부러 난이도가 다르다.
        /// 한 판마다 HP 가 가득 찬 채로 시작하면 승률이 모두 100% 일 수 있으므로 잃은 HP 도 함께 본다. 승패가 난 판이 없는 줄은 비교에서 빠진다.
        /// </summary>
        internal static void MarkGaps(IReadOnlyList<EncounterRow> rows, double gapPoints)
        {
            var gapped = Gapped(rows, gapPoints);
            foreach (var row in rows) row.Gap = gapped.Contains(row);
        }

        /// <summary>같은 유물·진행도·노드 안에서 승률이나 잃은 HP 의 차이가 기준을 넘는 묶음의 줄. 주어진 줄끼리만 비교한다.</summary>
        private static HashSet<EncounterRow> Gapped(IEnumerable<EncounterRow> rows, double gapPoints)
        {
            bool Spread(IEnumerable<double?> values)
            {
                var known = values.Where(value => value.HasValue).Select(value => value.Value).ToArray();
                return known.Length > 1 && known.Max() - known.Min() > gapPoints;
            }

            return new HashSet<EncounterRow>(rows.GroupBy(row => (row.Relic, row.Depth, row.Node))
                .Where(group => Spread(group.Select(row => row.WinPercent)) || Spread(group.Select(row => row.HpLostPercent)))
                .SelectMany(group => group));
        }

        private static void Play(EncounterOptions options, Func<PlayStyle> style, EncounterRow row, Func<int, BattleSetup> make)
        {
            var games = Experiment.Play(options.Seed, options.Games, options.Threads, options.StepLimit, seed => BattleFiles.Start(make(seed)), style);
            var finished = games.Where(game => game.Finished).ToArray();
            row.Games = games.Length;
            row.Finished = finished.Length;
            row.Wins = games.Count(game => game.Outcome == Outcome.Win);
            row.Unfinished = games.Count(game => game.Outcome == Outcome.Unfinished);
            row.Errors = games.Count(game => game.Outcome == Outcome.Error);
            row.FirstError = games.FirstOrDefault(game => game.Error != null)?.Error;
            row.HpLostPercent = finished.Length == 0 ? (double?)null : finished.Average(game =>
                100.0 * (StartHp(game.PlayerMaxHp, options.StartHpPercent) - (game.Outcome == Outcome.Win ? game.PlayerHp : 0)) / game.PlayerMaxHp);
            row.RoundsMean = finished.Length == 0 ? (double?)null : finished.Average(game => game.Rounds);
        }

        /// <summary>최대 HP 의 percent 퍼센트를 버린 값. 1 보다 작아지지 않는다.</summary>
        internal static int StartHp(int maxHp, int percent) => Math.Max(1, (int)((long)maxHp * percent / 100));

        /// <summary>
        /// 유물 없음(특성 없는 줄)과 유물마다의 줄 묶음. 줄마다 판 수가 같아 줄 평균이 판 평균이다. 승패가 난 판이 없는 줄은 평균에서 빠진다.
        /// 비교 집단은 여기서만 정한다.
        /// </summary>
        internal static IReadOnlyList<RelicLine> RelicLines(EncounterReport report)
        {
            RelicLine Line(string relic, IReadOnlyList<EncounterRow> rows, RelicLine baseline)
            {
                var win = rows.Average(row => row.WinPercent);
                var hpLost = rows.Average(row => row.HpLostPercent);
                // 유물 없음 줄은 자기 자신이 기준이다. 기준에 값이 없으면 차이도 값이 없다.
                return new RelicLine
                {
                    Relic = relic,
                    WinPercent = win,
                    HpLostPercent = hpLost,
                    WinDiff = win - (baseline == null ? win : baseline.WinPercent),
                    HpLostDiff = hpLost - (baseline == null ? hpLost : baseline.HpLostPercent),
                    Gaps = Gapped(rows, report.Options.GapPoints).Count
                };
            }

            var none = Line(null, report.Rows.Where(row => row.Trait == null).ToArray(), null);
            return report.RelicRows.GroupBy(row => row.Relic).Select(group => Line(group.Key, group.ToArray(), none)).Prepend(none).ToArray();
        }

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

            if (options.Chapter < 1) throw new ArgumentException("--chapter must be 1 or more");
            try
            {
                var reader = new BattleDataReader(Bytes("skills.json"), Bytes("statuses.json"), Bytes("battle-config.json"));
                var book = reader.Monsters(Bytes("Monster", "monsters.json"), Bytes("Monster", "patterns.json"), Bytes("Monster", "encounters.json"),
                    Bytes("Monster", "elite-traits.json"));
                book.Table(options.Table);
                return new LabData
                {
                    Reader = reader,
                    BaseBattle = Bytes(BaseBattle),
                    Book = book,
                    Relics = reader.Relics(Bytes("Relic", "relics.json")),
                    Character = reader.Characters(Bytes("characters.json")).FirstOrDefault(character => character.Id == Character)
                        ?? throw new ArgumentException("characters.json has no " + Character),
                    Weapon = reader.Skills.FirstOrDefault(skill => skill.Id == Weapon) ?? throw new ArgumentException("skills.json has no " + Weapon),
                    Pets = reader.Pets(Bytes("pets.json")).Take(BattleSetup.MaxCompanions).ToArray()
                };
            }
            catch (Exception e) when (e is System.Xml.XmlException || e is FormatException || e is OverflowException || e is InvalidOperationException)
            {
                // 읽기가 ArgumentException 이 아닌 것으로 거절한 데이터도 터미널에는 한 줄 오류로 보인다.
                throw new ArgumentException(options.Data + ": " + e.Message);
            }
        }
    }
}
