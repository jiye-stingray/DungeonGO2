using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using System.Runtime.Serialization.Json;
using System.Xml;
using System.Xml.Linq;
using DungeonGO2.Battle;
using DungeonGO2.Battle.Data;

namespace DungeonGO2.Run
{
    /// <summary>런 하나의 순서. 어떤 판을 어떤 순서로 싸우는지와 이긴 뒤의 회복량을 데이터로 둔다.</summary>
    public sealed class RunPlan
    {
        public RunPlan(string runId, IEnumerable<string> battles, int winHealPercent)
        {
            if (string.IsNullOrEmpty(runId)) throw new ArgumentException("runId is empty");
            RunId = runId;
            Battles = Array.AsReadOnly((battles ?? throw new ArgumentException("battles is null")).ToArray());
            if (Battles.Count == 0 || Battles.Any(string.IsNullOrEmpty)) throw new ArgumentException("battles is empty or has an empty name");
            if (winHealPercent < 0 || winHealPercent > 100) throw new ArgumentException("winHealPercent must be between 0 and 100");
            WinHealPercent = winHealPercent;
        }

        public string RunId { get; }
        /// <summary>판 파일의 이름. 이 순서로 싸운다.</summary>
        public IReadOnlyList<string> Battles { get; }
        /// <summary>전투에서 이기면 최대 HP 의 몇 % 를 회복하는가(11 규칙 3-3).</summary>
        public int WinHealPercent { get; }
    }

    /// <summary>런이 읽는 파일의 내용. 파일을 찾는 일은 부르는 쪽(테스트, 터미널 도구, 화면)이 한다.</summary>
    public sealed class RunFiles
    {
        /// <summary>battle-config.json</summary>
        public byte[] Config { get; set; }
        /// <summary>statuses.json</summary>
        public byte[] Statuses { get; set; }
        /// <summary>skills.json 과 더 읽을 스킬 파일. 판 파일의 스킬, 카드의 스킬과 진화한 스킬을 모두 여기서 찾는다.</summary>
        public IReadOnlyList<byte[]> Skills { get; set; }
        /// <summary>augments.json</summary>
        public byte[] Augments { get; set; }
        /// <summary>trial-run.json 같은 런 순서 파일.</summary>
        public byte[] Run { get; set; }
        /// <summary>런 순서 파일에 적힌 판 이름으로 그 판 파일의 내용을 준다.</summary>
        public Func<string, byte[]> Battle { get; set; }
    }

    /// <summary>
    /// 런에 필요한 정적 데이터를 한 번에 읽어 둔 것. 만든 뒤 바뀌지 않아 여러 런이 함께 써도 된다.
    /// 판은 부를 때마다 읽은 바이트에서 새 <see cref="BattleSetup"/> 으로 만든다.
    /// </summary>
    public sealed class RunData
    {
        private readonly BattleDataReader _battles;
        /// <summary>판 순서대로 판 파일의 이름과, 읽을 때 복사해 둔 내용.</summary>
        private readonly (string Name, byte[] Bytes)[] _battleFiles;
        private readonly bool[] _rareAfter;

        private RunData(BattleDataReader battles, AugmentCatalog catalog, RunPlan plan, (string Name, byte[] Bytes)[] battleFiles)
        {
            _battles = battles;
            Catalog = catalog;
            Plan = plan;
            _battleFiles = battleFiles;
            CheckSamePlayer(battleFiles);

            var first = Battle(0, 0);
            StartPlayer = first.Player;
            StatLimits = first.Config.StatLimits;
            CheckStartPlayer(StartPlayer);
            var own = StartPlayer.Skills.Where(skill => skill.Source == SkillSource.Character || skill.Source == SkillSource.Weapon).Select(skill => skill.Def.Id).ToList();
            OwnSkillIds = new ReadOnlyCollection<string>(own);
            RunSlotCount = SkillSlots.Count - StartPlayer.Skills.Count(skill => skill.Def.Kind == SkillKind.Active);
            _rareAfter = Enumerable.Range(0, plan.Battles.Count)
                .Select(i => Battle(i, 0).Enemies.Any(enemy => enemy.UnitType == UnitType.Elite || enemy.UnitType == UnitType.Boss))
                .ToArray();
        }

        public AugmentCatalog Catalog { get; }
        public RunPlan Plan { get; }
        public int BattleCount => Plan.Battles.Count;
        /// <summary>런을 시작하는 플레이어. 런 카드가 붙기 전이다. 바꾸지 않는다.</summary>
        internal UnitSetup StartPlayer { get; }
        /// <summary>전투 밖에서 최대 HP 를 구할 때 쓰는 스탯 범위. 전투와 같은 설정 파일의 것이다.</summary>
        internal StatLimits StatLimits { get; }
        /// <summary>캐릭터와 무기가 이미 가진 스킬. 이 스킬을 주는 카드는 나오지 않는다(규칙 4-1). 다른 출처(재능, 펫)의 스킬은 넣지 않는다.</summary>
        public IReadOnlyCollection<string> OwnSkillIds { get; }
        /// <summary>런에서 채우는 능동 스킬 칸 수. 4칸에서 잠긴 칸을 뺀 것이다(08 규칙 2).</summary>
        public int RunSlotCount { get; }

        /// <summary>판 번호(0 부터)의 판을 그 시드로 새로 만든다. 플레이어는 런 카드가 붙기 전이다.</summary>
        public BattleSetup Battle(int battleIndex, int seed)
        {
            if (battleIndex < 0 || battleIndex >= BattleCount) throw new ArgumentException("battleIndex is out of range");
            return _battles.Battle(_battleFiles[battleIndex].Bytes, seed);
        }

        /// <summary>그 판에 엘리트나 보스가 있어, 이기면 희귀 이상을 보장하는가(규칙 1-2).</summary>
        public bool GuaranteesRare(int battleIndex) => _rareAfter[battleIndex];

        /// <summary>
        /// 파일 내용을 읽어 확인한다. 잘못된 내용은 ArgumentException 이다. 받은 바이트는 복사해 두므로, 부른 쪽이 나중에 배열을 바꿔도 읽은 데이터는 그대로다.
        /// </summary>
        public static RunData Read(RunFiles files)
        {
            if (files == null) throw new ArgumentException("files is null");
            try
            {
                if (files.Skills == null || files.Skills.Count == 0) throw new ArgumentException("skills is null or empty");
                var battles = new BattleDataReader(files.Skills, new[] { Need(files.Statuses, "statuses") }, Need(files.Config, "config"));
                var skills = battles.Skills.ToDictionary(skill => skill.Id);

                var catalog = RunDataReader.Catalog(Need(files.Augments, "augments"), skills);
                var plan = RunDataReader.Plan(Need(files.Run, "run"));
                if (files.Battle == null) throw new ArgumentException("battle is null");
                var battleFiles = plan.Battles
                    .Select(name => (name, (byte[])(files.Battle(name) ?? throw new ArgumentException("battle " + name + " is missing")).Clone()))
                    .ToArray();
                return new RunData(battles, catalog, plan, battleFiles);
            }
            catch (Exception e) when (e is KeyNotFoundException || e is FormatException || e is OverflowException || e is InvalidCastException ||
                                      e is NullReferenceException || e is XmlException)
            {
                // 전투 데이터 읽기(BattleDataReader)는 잘못된 내용을 이 예외들로 알린다. 부르는 쪽은 ArgumentException 하나만 받는다.
                throw new ArgumentException(e.GetType().Name + ": " + e.Message);
            }
        }

        private static byte[] Need(byte[] bytes, string name) => bytes ?? throw new ArgumentException(name + " is null");

        /// <summary>플레이어 조립(08)이 들어오기 전까지 판 파일의 player 가 시작 플레이어다. 판마다 다르면 런이 어느 것을 쓸지 모른다.</summary>
        private static void CheckSamePlayer((string Name, byte[] Bytes)[] battleFiles)
        {
            var first = RunDataReader.Player(battleFiles[0].Bytes);
            foreach (var other in battleFiles.Skip(1))
            {
                if (!XNode.DeepEquals(first, RunDataReader.Player(other.Bytes))) throw new ArgumentException("battle " + other.Name + " has another player than " + battleFiles[0].Name);
            }
        }

        /// <summary>런 카드가 주는 것은 카드에서만 온다.</summary>
        private static void CheckStartPlayer(UnitSetup player)
        {
            var run = player.Skills.FirstOrDefault(skill => skill.Source == SkillSource.Run);
            if (run != null) throw new ArgumentException("the start player cannot have the Run skill " + run.Def.Id);
            if (player.Modifiers.Any(modifier => modifier.Source.Kind == StatSourceKind.Run)) throw new ArgumentException("the start player cannot have a Run modifier");
        }
    }

    /// <summary>
    /// 런 데이터의 JSON 형식을 읽는다. 카드 파일과 런 순서 파일은 모르는 키와 빠진 키를 거절한다.
    /// 판 파일에서 플레이어 부분을 꺼낸다. 런 규칙은 모른다.
    /// </summary>
    internal static class RunDataReader
    {
        /// <summary>판 파일의 player 를 키 순서와 상관없이 견줄 수 있게 객체의 키를 이름순으로 늘어놓은 것. 없으면 null 이다.</summary>
        public static XElement Player(byte[] battle)
        {
            var player = Parse(battle).Element("player");
            return player == null ? null : Sorted(player);
        }

        /// <summary>JSON 객체는 키 순서가 뜻이 없으므로 이름순으로, 배열은 그대로 둔다.</summary>
        private static XElement Sorted(XElement element)
        {
            var children = element.Elements().Select(Sorted);
            if ((string)element.Attribute("type") == "object") children = children.OrderBy(Name, StringComparer.Ordinal);
            return new XElement(element.Name, element.Attributes(), children, element.HasElements ? null : element.Value);
        }

        public static AugmentCatalog Catalog(byte[] json, IReadOnlyDictionary<string, SkillDef> skills)
        {
            var root = Parse(json);
            Keys(root, "augments file", "choices", "gradeWeights", "maxLevel", "augments");
            var weights = Need(root, "gradeWeights");
            Keys(weights, "gradeWeights", Enum.GetNames(typeof(AugmentGrade)));
            var config = new AugmentConfig(Whole(root, "choices"),
                weights.Elements().ToDictionary(weight => Named<AugmentGrade>("gradeWeights", Name(weight)), weight => Whole(NumberText(weights, weight.Name.LocalName))),
                Whole(root, "maxLevel"));
            var augments = Items(root, "augments").Select((augment, i) =>
            {
                var id = (string)augment.Element("id");
                try
                {
                    return ToAugment(augment, skills);
                }
                catch (ArgumentException e)
                {
                    throw new ArgumentException("augment " + (id ?? "augments[" + i + "]") + ": " + e.Message);
                }
            });
            return new AugmentCatalog(config, augments);
        }

        public static AugmentTexts Texts(byte[] json, AugmentCatalog catalog)
        {
            var root = Parse(json);
            Keys(root, "augment text file", "augments");
            var texts = Items(root, "augments").Select((text, i) =>
            {
                var id = (string)text.Element("id");
                try
                {
                    Keys(text, "augment text", "id", "line", "change", "evolved", "newChip");
                    var change = Need(text, "change");
                    Keys(change, "change", "label", "value");
                    return new AugmentTextDef(Text(text, "id"), Text(text, "line"), change.Element("label") == null ? null : Text(change, "label"), Text(change, "value"),
                        text.Element("evolved") == null ? null : Text(text, "evolved"), text.Element("newChip") == null ? null : Text(text, "newChip"));
                }
                catch (ArgumentException e)
                {
                    throw new ArgumentException("augment text " + (id ?? "augments[" + i + "]") + ": " + e.Message);
                }
            });
            return new AugmentTexts(catalog, texts);
        }

        public static RunPlan Plan(byte[] json)
        {
            var root = Parse(json);
            Keys(root, "run file", "runId", "battles", "winHealPercent");
            return new RunPlan(Text(root, "runId"), Items(root, "battles").Select(name =>
            {
                if ((string)name.Attribute("type") != "string") throw new ArgumentException("battles must hold strings");
                return name.Value;
            }), Whole(root, "winHealPercent"));
        }

        private static AugmentDef ToAugment(XElement augment, IReadOnlyDictionary<string, SkillDef> skills)
        {
            Keys(augment, "augment", "id", "kind", "grade", "tags", "skillId", "evolvedSkillId", "modifiers", "name");
            SkillDef Skill(string key)
            {
                if (augment.Element(key) == null) return null;
                var id = Text(augment, key);
                return skills.TryGetValue(id, out var skill) ? skill : throw new ArgumentException(key + " is unknown: " + id);
            }

            var modifiers = (augment.Element("modifiers") == null ? null : Items(augment, "modifiers"))?.Select(modifier =>
            {
                Keys(modifier, "modifier", "stat", "kind", "value");
                return new StatChange(Named<StatType>("stat", Text(modifier, "stat")), Named<ModifierKind>("kind", Text(modifier, "kind")),
                    BattleDataReader.Number(NumberText(modifier, "value")));
            });
            return new AugmentDef(Text(augment, "id"), Named<AugmentKind>("kind", Text(augment, "kind")), Named<AugmentGrade>("grade", Text(augment, "grade")),
                Items(augment, "tags").Select(tag =>
                {
                    if ((string)tag.Attribute("type") != "string") throw new ArgumentException("tags must hold strings");
                    return Named<AugmentTag>("tags", tag.Value);
                }), Skill("skillId"), Skill("evolvedSkillId"), modifiers,
                augment.Element("name") == null ? null : Text(augment, "name"));
        }

        internal static XElement Parse(byte[] json)
        {
            // 전투 데이터 읽기처럼 UTF-8 BOM 으로 시작하는 파일도 읽는다.
            if (json.Length >= 3 && json[0] == 0xEF && json[1] == 0xBB && json[2] == 0xBF) json = json.Skip(3).ToArray();
            try
            {
                using (var reader = JsonReaderWriterFactory.CreateJsonReader(json, XmlDictionaryReaderQuotas.Max)) return XElement.Load(reader);
            }
            catch (XmlException e)
            {
                throw new ArgumentException("the JSON cannot be read: " + e.Message);
            }
        }

        /// <summary>JSON 객체의 키. XML 이름이 될 수 없는 키는 item 속성에 온다.</summary>
        private static string Name(XElement element) => (string)element.Attribute("item") ?? element.Name.LocalName;

        private static void Keys(XElement element, string what, params string[] allowed)
        {
            if ((string)element.Attribute("type") != "object") throw new ArgumentException(what + " must be an object");
            // 객체 첫 칸의 "__type" 은 형식 힌트로 읽혀 키가 아니라 속성에 온다. 전투 데이터 읽기처럼 모르는 키로 거절한다.
            if (element.Attribute("__type") != null) throw new ArgumentException(what + " has an unknown key: __type");
            var keys = element.Elements().Select(Name).ToList();
            var unknown = keys.FirstOrDefault(key => !allowed.Contains(key));
            if (unknown != null) throw new ArgumentException(what + " has an unknown key: " + unknown);
            var twice = keys.GroupBy(key => key).FirstOrDefault(group => group.Count() > 1);
            if (twice != null) throw new ArgumentException(what + " has the key " + twice.Key + " twice");
        }

        private static XElement Need(XElement parent, string key)
        {
            var element = parent.Element(key);
            if (element == null || (string)element.Attribute("type") == "null") throw new ArgumentException(key + " is required");
            return element;
        }

        private static IEnumerable<XElement> Items(XElement parent, string key)
        {
            var element = Need(parent, key);
            if ((string)element.Attribute("type") != "array") throw new ArgumentException(key + " must be an array");
            return element.Elements();
        }

        private static string Text(XElement parent, string key)
        {
            var element = Need(parent, key);
            if ((string)element.Attribute("type") != "string" || element.Value.Length == 0) throw new ArgumentException(key + " must be a non-empty string");
            return element.Value;
        }

        private static int Whole(XElement parent, string key) => Whole(NumberText(parent, key));

        private static string NumberText(XElement parent, string key)
        {
            var element = Need(parent, key);
            if ((string)element.Attribute("type") != "number") throw new ArgumentException(key + " must be a number");
            return element.Value;
        }

        private static int Whole(string text)
        {
            if (!int.TryParse(text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var value)) throw new ArgumentException("not a whole number: " + text);
            return value;
        }

        private static T Named<T>(string key, string text) where T : struct
        {
            // 숫자나 쉼표로 묶은 이름은 Enum.TryParse 가 받아들이므로 이름 목록과 그대로 맞춘다.
            if (!Enum.GetNames(typeof(T)).Contains(text)) throw new ArgumentException(key + " is unknown: " + text);
            return (T)Enum.Parse(typeof(T), text);
        }
    }
}
