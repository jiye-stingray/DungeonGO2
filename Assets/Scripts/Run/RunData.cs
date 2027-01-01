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
using DungeonGO2.Hero;

namespace DungeonGO2.Run
{
    /// <summary>런을 시작하는 플레이어의 구성(08, 09). 캐릭터, 레벨, 무기 스킬, 장착 칸 0 부터 차례로 채우는 펫.</summary>
    public sealed class RunStart
    {
        public RunStart(string characterId, int level, string weaponSkillId, IEnumerable<string> petIds)
        {
            if (string.IsNullOrEmpty(characterId)) throw new ArgumentException("characterId is empty");
            if (level < 1) throw new ArgumentException("level must be 1 or more");
            if (weaponSkillId != null && weaponSkillId.Length == 0) throw new ArgumentException("weaponSkillId is empty");
            CharacterId = characterId;
            Level = level;
            WeaponSkillId = weaponSkillId;
            PetIds = Array.AsReadOnly((petIds ?? throw new ArgumentException("pets is null")).ToArray());
            if (PetIds.Any(string.IsNullOrEmpty)) throw new ArgumentException("pets has an empty id");
            if (PetIds.Count > BattleSetup.MaxCompanions) throw new ArgumentException("pets has more than " + BattleSetup.MaxCompanions);
        }

        public string CharacterId { get; }
        public int Level { get; }
        /// <summary>없으면 null 이고, 런에서 채우는 칸이 하나 는다.</summary>
        public string WeaponSkillId { get; }
        /// <summary>장착 칸 0 부터의 펫.</summary>
        public IReadOnlyList<string> PetIds { get; }
    }

    /// <summary>런 하나의 순서. 시작 플레이어, 어떤 판을 어떤 순서로 싸우는지와 이긴 뒤의 회복량을 데이터로 둔다.</summary>
    public sealed class RunPlan
    {
        public RunPlan(string runId, RunStart start, IEnumerable<string> battles, int winHealPercent)
        {
            Start = start ?? throw new ArgumentException("start is null");
            if (string.IsNullOrEmpty(runId)) throw new ArgumentException("runId is empty");
            RunId = runId;
            Battles = Array.AsReadOnly((battles ?? throw new ArgumentException("battles is null")).ToArray());
            if (Battles.Count == 0 || Battles.Any(string.IsNullOrEmpty)) throw new ArgumentException("battles is empty or has an empty name");
            if (winHealPercent < 0 || winHealPercent > 100) throw new ArgumentException("winHealPercent must be between 0 and 100");
            WinHealPercent = winHealPercent;
        }

        /// <summary>런 순서 파일(trial-run.json 같은 것)을 읽는다. 잘못된 내용은 ArgumentException 이다.</summary>
        public static RunPlan Read(byte[] json) => RunDataReader.Guard(() => RunDataReader.Plan(json));

        public string RunId { get; }
        public RunStart Start { get; }
        /// <summary>판 파일의 이름. 이 순서로 싸운다. 판 파일에는 적만 있고 플레이어는 <see cref="Start"/> 로 조립한다.</summary>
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
        /// <summary>characters.json</summary>
        public byte[] Characters { get; set; }
        /// <summary>pets.json</summary>
        public byte[] Pets { get; set; }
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

        private readonly CharacterDef _character;
        private readonly SkillDef _weapon;
        private readonly PetDef[] _pets;

        private RunData(BattleDataReader battles, AugmentCatalog catalog, RunPlan plan, (string Name, byte[] Bytes)[] battleFiles,
            CharacterDef character, SkillDef weapon, PetDef[] pets)
        {
            _battles = battles;
            Catalog = catalog;
            Plan = plan;
            _battleFiles = battleFiles;
            _character = character;
            _weapon = weapon;
            _pets = pets;

            var first = Battle(0, 0);
            StartPlayer = first.Player;
            StatLimits = first.Config.StatLimits;
            Rules = AugmentRules.For(catalog, character, weapon);
            _rareAfter = Enumerable.Range(0, plan.Battles.Count)
                .Select(i => Enemies(i, 0).Enemies.Any(enemy => enemy.UnitType == UnitType.Elite || enemy.UnitType == UnitType.Boss))
                .ToArray();
        }

        public AugmentCatalog Catalog { get; }
        public RunPlan Plan { get; }
        public int BattleCount => Plan.Battles.Count;
        /// <summary>런을 시작하는 플레이어(<see cref="StartLoadout"/> 를 조립한 것). 런 카드가 붙기 전이다. 바꾸지 않는다.</summary>
        internal UnitSetup StartPlayer { get; }
        /// <summary>전투 밖에서 최대 HP 를 구할 때 쓰는 스탯 범위. 전투와 같은 설정 파일의 것이다.</summary>
        internal StatLimits StatLimits { get; }
        /// <summary>시작 구성의 카드 규칙(뽑기, 고르기, 칸, 진화).</summary>
        public AugmentRules Rules { get; }
        /// <summary>캐릭터와 무기가 이미 가진 스킬. 이 스킬을 주는 카드는 나오지 않는다(규칙 4-1). 다른 출처(재능, 펫)의 스킬은 넣지 않는다.</summary>
        public IReadOnlyCollection<string> OwnSkillIds => Rules.OwnSkillIds;
        /// <summary>런에서 채우는 능동 스킬 칸 수. 4칸에서 잠긴 칸을 뺀 것이다(08 규칙 2).</summary>
        public int RunSlotCount => Rules.RunSlotCount;

        /// <summary>판 번호(0 부터)의 판을 그 시드로 새로 만든다. 플레이어와 펫은 시작 구성이고 런 카드가 붙기 전이다.</summary>
        public BattleSetup Battle(int battleIndex, int seed) => PartyAssembler.Assemble(StartLoadout()).ApplyTo(Enemies(battleIndex, seed));

        /// <summary>판 번호의 판. 적과 설정만 있고 플레이어와 펫 자리는 비어 있다. 런이 조립한 파티를 넣는다.</summary>
        internal BattleSetup Enemies(int battleIndex, int seed)
        {
            if (battleIndex < 0 || battleIndex >= BattleCount) throw new ArgumentException("battleIndex is out of range");
            return _battles.Battle(_battleFiles[battleIndex].Bytes, seed);
        }

        /// <summary>시작 구성(<see cref="RunPlan.Start"/>)의 새 로드아웃. 런 스킬·런 보정·시작 HP 는 비어 있어 부르는 쪽이 채운다.</summary>
        public PlayerLoadout StartLoadout() => Loadout(_character, Plan.Start.Level, _weapon, _pets);

        /// <summary>캐릭터, 레벨, 무기와 앞 칸부터 채운 펫(레벨 1, 진화 0)의 로드아웃. 읽을 때의 확인과 런이 같은 것을 쓴다.</summary>
        private static PlayerLoadout Loadout(CharacterDef character, int level, SkillDef weapon, IReadOnlyList<PetDef> pets)
        {
            var loadout = new PlayerLoadout { Character = character, Level = level, WeaponSkill = weapon };
            for (var slot = 0; slot < pets.Count; slot++) loadout.Pets[slot] = new PetInstance(pets[slot]);
            return loadout;
        }

        /// <summary>그 판에 엘리트나 보스가 있어, 이기면 희귀 이상을 보장하는가(규칙 1-2).</summary>
        public bool GuaranteesRare(int battleIndex) => _rareAfter[battleIndex];

        /// <summary>
        /// 파일 내용을 읽어 확인한다. 잘못된 내용은 ArgumentException 이다. 받은 바이트는 복사해 두므로, 부른 쪽이 나중에 배열을 바꿔도 읽은 데이터는 그대로다.
        /// </summary>
        public static RunData Read(RunFiles files)
        {
            if (files == null) throw new ArgumentException("files is null");
            return RunDataReader.Guard(() =>
            {
                if (files.Skills == null || files.Skills.Count == 0) throw new ArgumentException("skills is null or empty");
                var battles = new BattleDataReader(files.Skills, new[] { Need(files.Statuses, "statuses") }, Need(files.Config, "config"));
                var skills = battles.Skills.ToDictionary(skill => skill.Id);
                var characters = battles.Characters(Need(files.Characters, "characters")).ToDictionary(character => character.Id);
                var pets = battles.Pets(Need(files.Pets, "pets")).ToDictionary(pet => pet.Id);

                var catalog = RunDataReader.Catalog(Need(files.Augments, "augments"), skills);
                var plan = RunDataReader.Plan(Need(files.Run, "run"));
                if (files.Battle == null) throw new ArgumentException("battle is null");
                var battleFiles = plan.Battles
                    .Select(name => (Name: name, Bytes: (byte[])(files.Battle(name) ?? throw new ArgumentException("battle " + name + " is missing")).Clone()))
                    .ToArray();
                foreach (var battle in battleFiles) RunDataReader.CheckEnemiesOnly(battle.Name, battle.Bytes);

                var start = plan.Start;
                if (!characters.TryGetValue(start.CharacterId, out var character)) throw new ArgumentException("start: unknown character " + start.CharacterId);
                SkillDef weapon = null;
                if (start.WeaponSkillId != null && !skills.TryGetValue(start.WeaponSkillId, out weapon)) throw new ArgumentException("start: unknown weapon skill " + start.WeaponSkillId);
                var startPets = start.PetIds.Select(id => pets.TryGetValue(id, out var pet) ? pet : throw new ArgumentException("start: unknown pet " + id)).ToArray();
                // 조립이 한 번 되는지(무기가 능동인지, 같은 펫이 두 칸인지) 읽을 때 본다.
                try
                {
                    PartyAssembler.Assemble(Loadout(character, start.Level, weapon, startPets));
                }
                catch (ArgumentException e)
                {
                    throw new ArgumentException("start: " + e.Message);
                }

                return new RunData(battles, catalog, plan, battleFiles, character, weapon, startPets);
            });
        }

        private static byte[] Need(byte[] bytes, string name) => bytes ?? throw new ArgumentException(name + " is null");
    }

    /// <summary>
    /// 런 데이터의 JSON 형식을 읽는다. 카드 파일과 런 순서 파일은 모르는 키와 빠진 키를 거절한다.
    /// 판 파일에 적만 있는지 본다. 런 규칙은 모른다.
    /// </summary>
    internal static class RunDataReader
    {
        /// <summary>
        /// 읽기를 돌리고, 잘못된 내용이 낸 다른 예외를 ArgumentException 으로 바꾼다.
        /// JSON 읽기와 전투 데이터 읽기(BattleDataReader)는 잘못된 내용을 이 예외들로 알린다. 부르는 쪽은 ArgumentException 하나만 받는다.
        /// </summary>
        public static T Guard<T>(Func<T> read)
        {
            try
            {
                return read();
            }
            catch (Exception e) when (e is KeyNotFoundException || e is FormatException || e is OverflowException || e is InvalidCastException ||
                                      e is NullReferenceException || e is XmlException)
            {
                throw new ArgumentException(e.GetType().Name + ": " + e.Message);
            }
        }

        /// <summary>런의 판 파일에는 적만 둔다. 플레이어와 펫은 런의 시작 구성으로 조립한다.</summary>
        public static void CheckEnemiesOnly(string name, byte[] battle)
        {
            var root = RunJson.Parse(battle);
            if (root.Element("player") != null) throw new ArgumentException("battle " + name + " has a player; a run builds the player from its start");
            if (root.Element("companions") != null) throw new ArgumentException("battle " + name + " has companions; a run builds the pets from its start");
        }

        public static AugmentCatalog Catalog(byte[] json, IReadOnlyDictionary<string, SkillDef> skills)
        {
            var root = RunJson.Parse(json);
            RunJson.Keys(root, "augments file", "choices", "gradeWeights", "maxLevel", "augments");
            var weights = RunJson.Need(root, "gradeWeights");
            RunJson.Keys(weights, "gradeWeights", Enum.GetNames(typeof(AugmentGrade)));
            var config = new AugmentConfig(RunJson.Whole(root, "choices"),
                weights.Elements().ToDictionary(weight => RunJson.Named<AugmentGrade>("gradeWeights", RunJson.Name(weight)), weight => RunJson.Whole(RunJson.NumberText(weights, weight.Name.LocalName))),
                RunJson.Whole(root, "maxLevel"));
            var augments = RunJson.Items(root, "augments").Select((augment, i) =>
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
            var root = RunJson.Parse(json);
            RunJson.Keys(root, "augment text file", "augments");
            var texts = RunJson.Items(root, "augments").Select((text, i) =>
            {
                var id = (string)text.Element("id");
                try
                {
                    RunJson.Keys(text, "augment text", "id", "line", "change", "evolved", "newChip");
                    var change = RunJson.Need(text, "change");
                    RunJson.Keys(change, "change", "label", "value");
                    return new AugmentTextDef(RunJson.Text(text, "id"), RunJson.Text(text, "line"), change.Element("label") == null ? null : RunJson.Text(change, "label"), RunJson.Text(change, "value"),
                        text.Element("evolved") == null ? null : RunJson.Text(text, "evolved"), text.Element("newChip") == null ? null : RunJson.Text(text, "newChip"));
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
            var root = RunJson.Parse(json);
            RunJson.Keys(root, "run file", "runId", "start", "battles", "winHealPercent");
            var start = RunJson.Need(root, "start");
            RunJson.Keys(start, "start", "characterId", "level", "weaponSkillId", "pets");
            var runStart = new RunStart(RunJson.Text(start, "characterId"), RunJson.Whole(start, "level"), start.Element("weaponSkillId") == null ? null : RunJson.Text(start, "weaponSkillId"),
                RunJson.Items(start, "pets").Select(pet =>
                {
                    if ((string)pet.Attribute("type") != "string") throw new ArgumentException("pets must hold strings");
                    return pet.Value;
                }));
            return new RunPlan(RunJson.Text(root, "runId"), runStart, RunJson.Items(root, "battles").Select(name =>
            {
                if ((string)name.Attribute("type") != "string") throw new ArgumentException("battles must hold strings");
                return name.Value;
            }), RunJson.Whole(root, "winHealPercent"));
        }

        private static AugmentDef ToAugment(XElement augment, IReadOnlyDictionary<string, SkillDef> skills)
        {
            RunJson.Keys(augment, "augment", "id", "kind", "grade", "tags", "skillId", "evolvedSkillId", "modifiers", "name");
            SkillDef Skill(string key)
            {
                if (augment.Element(key) == null) return null;
                var id = RunJson.Text(augment, key);
                return skills.TryGetValue(id, out var skill) ? skill : throw new ArgumentException(key + " is unknown: " + id);
            }

            var modifiers = (augment.Element("modifiers") == null ? null : RunJson.Items(augment, "modifiers"))?.Select(modifier =>
            {
                RunJson.Keys(modifier, "modifier", "stat", "kind", "value");
                return new StatChange(RunJson.Named<StatType>("stat", RunJson.Text(modifier, "stat")), RunJson.Named<ModifierKind>("kind", RunJson.Text(modifier, "kind")),
                    BattleDataReader.Number(RunJson.NumberText(modifier, "value")));
            });
            return new AugmentDef(RunJson.Text(augment, "id"), RunJson.Named<AugmentKind>("kind", RunJson.Text(augment, "kind")), RunJson.Named<AugmentGrade>("grade", RunJson.Text(augment, "grade")),
                RunJson.Items(augment, "tags").Select(tag =>
                {
                    if ((string)tag.Attribute("type") != "string") throw new ArgumentException("tags must hold strings");
                    return RunJson.Named<AugmentTag>("tags", tag.Value);
                }), Skill("skillId"), Skill("evolvedSkillId"), modifiers,
                augment.Element("name") == null ? null : RunJson.Text(augment, "name"));
        }
    }

    /// <summary>
    /// 런·모험 데이터 JSON 을 엄격하게 읽는 도우미. 모르는 키, 겹친 키, 빠진 키, 다른 종류의 값을 거절하고 이유를 ArgumentException 으로 알린다.
    /// JSON 은 DataContractJson 으로 읽어 XML 로 다룬다.
    /// </summary>
    public static class RunJson
    {
        public static XElement Parse(byte[] json)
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
        public static string Name(XElement element) => (string)element.Attribute("item") ?? element.Name.LocalName;

        public static void Keys(XElement element, string what, params string[] allowed)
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

        public static XElement Need(XElement parent, string key)
        {
            var element = parent.Element(key);
            if (element == null || (string)element.Attribute("type") == "null") throw new ArgumentException(key + " is required");
            return element;
        }

        public static IEnumerable<XElement> Items(XElement parent, string key)
        {
            var element = Need(parent, key);
            if ((string)element.Attribute("type") != "array") throw new ArgumentException(key + " must be an array");
            return element.Elements();
        }

        public static string Text(XElement parent, string key)
        {
            var element = Need(parent, key);
            if ((string)element.Attribute("type") != "string" || element.Value.Length == 0) throw new ArgumentException(key + " must be a non-empty string");
            return element.Value;
        }

        public static int Whole(XElement parent, string key) => Whole(NumberText(parent, key));

        public static string NumberText(XElement parent, string key) => NumberOf(Need(parent, key), key);

        /// <summary>JSON 숫자인 값의 글자. 문자열로 적은 숫자("45")는 거절한다. what 은 오류에 쓸 이름이다.</summary>
        public static string NumberOf(XElement element, string what)
        {
            if ((string)element.Attribute("type") != "number") throw new ArgumentException(what + " must be a number");
            return element.Value;
        }

        public static int Whole(string text)
        {
            if (!int.TryParse(text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var value)) throw new ArgumentException("not a whole number: " + text);
            return value;
        }

        public static T Named<T>(string key, string text) where T : struct
        {
            // 숫자나 쉼표로 묶은 이름은 Enum.TryParse 가 받아들이므로 이름 목록과 그대로 맞춘다.
            if (!Enum.GetNames(typeof(T)).Contains(text)) throw new ArgumentException(key + " is unknown: " + text);
            return (T)Enum.Parse(typeof(T), text);
        }
    }
}
