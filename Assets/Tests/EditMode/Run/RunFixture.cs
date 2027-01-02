using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using DungeonGO2.Battle;
using DungeonGO2.Run;

namespace DungeonGO2.Tests.EditMode.Run
{
    /// <summary>
    /// 런 테스트가 쓰는 데이터. 기본은 저장소의 Assets/Data/Run 과 Assets/Data/Battle 파일이고,
    /// 규칙 하나를 보려는 테스트는 카드 파일, 런 순서 파일, 판 파일을 글로 바꿔 넣는다.
    /// </summary>
    internal sealed class RunFixture
    {
        private readonly Dictionary<string, byte[]> _battles = new Dictionary<string, byte[]>();

        public string Augments { get; set; } = File.ReadAllText(Find("Data", "Run", "augments.json"));
        public string Run { get; set; } = File.ReadAllText(Find("Data", "Run", "trial-run.json"));
        public string Characters { get; set; } = File.ReadAllText(Find("Data", "Battle", "characters.json"));
        /// <summary>skills.json 뒤에 함께 읽을 스킬 파일의 글.</summary>
        public string[] MoreSkills { get; set; } = Array.Empty<string>();

        /// <summary>판 파일 하나를 글로 바꾼다. 나머지는 Assets/Data/Run 에서 읽는다.</summary>
        public RunFixture Battle(string name, string json)
        {
            _battles[name] = Encoding.UTF8.GetBytes(json);
            return this;
        }

        public RunData Read() => RunData.Read(Files());

        /// <summary>읽기에 넘기는 파일 내용. 판 파일은 Battle 로 바꾼 것이 먼저다.</summary>
        public RunFiles Files()
        {
            return new RunFiles
            {
                Config = Bytes("Battle", "battle-config.json"),
                Statuses = Bytes("Battle", "statuses.json"),
                Characters = Encoding.UTF8.GetBytes(Characters),
                Pets = Bytes("Battle", "pets.json"),
                Skills = new[] { Bytes("Battle", "skills.json") }.Concat(MoreSkills.Select(Encoding.UTF8.GetBytes)).ToList(),
                Augments = Encoding.UTF8.GetBytes(Augments),
                Run = Encoding.UTF8.GetBytes(Run),
                Battle = name => _battles.TryGetValue(name, out var bytes) ? bytes : File.Exists(RunPath(name)) ? File.ReadAllBytes(RunPath(name)) : null
            };
        }

        private static RunData _trial;

        /// <summary>저장소의 시험 런 그대로. 바뀌지 않으므로 한 번만 읽는다.</summary>
        public static RunData Trial => _trial ?? (_trial = new RunFixture().Read());

        private static RunData _trialWithoutPets;

        /// <summary>펫을 뺀 시험 런. 저장 시험은 얼려 둔 저장 파일(최대 HP 1000)과 짐 차례를 보려고 이 데이터로 읽는다.</summary>
        public static RunData TrialWithoutPetsData => _trialWithoutPets ?? (_trialWithoutPets = new RunFixture { Run = TrialWithoutPets }.Read());

        private static AugmentTexts _texts;

        /// <summary>저장소의 카드 문구(augment-texts.json)를 시험 런의 카드로 읽은 것.</summary>
        public static AugmentTexts Texts => _texts ?? (_texts = AugmentTexts.Read(File.ReadAllBytes(Find("Data", "Run", "augment-texts.json")), Trial.Catalog));

        /// <summary>
        /// 규칙 하나를 보기 좋은 작은 카드 묶음. 능동 둘(일반 회복, 전설 전체 베기), 패시브 하나(일반 반격), 스탯 셋(일반 둘, 희귀 하나).
        /// </summary>
        public static string Cards(int choices = 3, int common = 70, int rare = 25, int legendary = 5, int maxLevel = 3, string extra = "")
        {
            return "{\"choices\":" + choices + ",\"gradeWeights\":{\"Common\":" + common + ",\"Rare\":" + rare + ",\"Legendary\":" + legendary + "},\"maxLevel\":" + maxLevel +
                ",\"augments\":[" + SkillCard("aug_heal", "ActiveSkill", "Common", "skill_heal") + "," + SkillCard("aug_cleave", "ActiveSkill", "Legendary", "skill_cleave") + "," +
                SkillCard("aug_counter", "Passive", "Common", "passive_counter") + "," + StatCard("aug_atk", "Common", "Atk", "Percent", "10") + "," +
                StatCard("aug_hp", "Common", "Hp", "Percent", "10") + "," + StatCard("aug_crit", "Rare", "CritRate", "Flat", "5") + extra + "]}";
        }

        public static string SkillCard(string id, string kind, string grade, string skill, string tags = "[]") =>
            "{\"id\":\"" + id + "\",\"kind\":\"" + kind + "\",\"grade\":\"" + grade + "\",\"tags\":" + tags + ",\"skillId\":\"" + skill + "\",\"evolvedSkillId\":\"" + skill + "_evolved\"}";

        public static string StatCard(string id, string grade, string stat, string kind, string value, string tags = "[]") =>
            "{\"id\":\"" + id + "\",\"kind\":\"Stat\",\"grade\":\"" + grade + "\",\"tags\":" + tags + ",\"name\":\"" + id + "\",\"modifiers\":[{\"stat\":\"" + stat +
            "\",\"kind\":\"" + kind + "\",\"value\":" + value + "}]}";

        /// <summary>판 이름들로 된 런 순서 파일.</summary>
        /// <summary>시험 런과 같은 시작 구성(기사, 레벨 1, 화염구, 펫 없음).</summary>
        public const string TrialStart = "{\"characterId\":\"char_knight\",\"level\":1,\"weaponSkillId\":\"skill_fireball\",\"pets\":[]}";

        /// <summary>시험 런 순서 파일에서 펫만 뺀 것. HP 를 기사의 1000 에서 손으로 세는 규칙 시험이 쓴다.</summary>
        public static string TrialWithoutPets => System.Text.RegularExpressions.Regex.Replace(
            File.ReadAllText(Find("Data", "Run", "trial-run.json")), "\"pets\":\\s*\\[[^\\]]*\\]", "\"pets\": []");

        /// <summary>시험 런의 판 파일 이름.</summary>
        public static string[] TrialBattles => Enumerable.Range(1, 5).Select(i => "trial-" + i + "-battle.json").ToArray();

        public static string Plan(int winHealPercent, params string[] battles) => Plan(TrialStart, winHealPercent, battles);

        public static string Plan(string start, int winHealPercent, params string[] battles) =>
            "{\"runId\":\"test\",\"start\":" + start + ",\"battles\":[" + string.Join(",", battles.Select(name => "\"" + name + "\"")) + "],\"winHealPercent\":" + winHealPercent + "}";

        /// <summary>시험 런의 판 파일 글.</summary>
        public static string TrialBattle(int number) => File.ReadAllText(RunPath("trial-" + number + "-battle.json"));

        /// <summary>런을 판 수만큼 이기며 늘 first 자리를 고른다. 교체가 뜨면 첫 런 칸을 버린다.</summary>
        public static RunSession WinAll(RunData data, int seed, int first = 0, int untilBattle = int.MaxValue)
        {
            var run = new RunSession(data, seed);
            while (!run.IsOver && run.State.BattleIndex < untilBattle)
            {
                if (run.Phase == RunPhase.Battle) run.FinishBattle(Result.Win, run.State.Hp);
                else if (run.Phase == RunPhase.Offer) run.Submit(RunChoice.Pick(first));
                else run.Submit(run.Choices()[0]);
            }

            return run;
        }

        private static byte[] Bytes(string folder, string name) => File.ReadAllBytes(Find("Data", folder, name));

        private static string RunPath(string name) => Path.Combine(Path.GetDirectoryName(Find("Data", "Run", "trial-run.json")), name);

        internal static string Find(params string[] path)
        {
            for (var folder = new DirectoryInfo(Directory.GetCurrentDirectory()); folder != null; folder = folder.Parent)
            {
                var candidate = Path.Combine(new[] { folder.FullName, "Assets" }.Concat(path).ToArray());
                if (File.Exists(candidate)) return candidate;
            }

            throw new FileNotFoundException(string.Join("/", path));
        }
    }
}
