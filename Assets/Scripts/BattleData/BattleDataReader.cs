using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using System.Runtime.Serialization.Json;
using System.Xml;
using System.Xml.Linq;

namespace DungeonGO2.Battle.Data
{
    /// <summary>
    /// Assets/Data/Battle 형식의 JSON 을 전투 설정으로 읽는다. 파일을 찾지 않고 내용만 받아, 테스트는 파일에서, 화면은 에셋에서 같은 읽기를 쓴다.
    /// 스킬·상태 파일과 판 파일의 유닛은 터미널 도구(Tools/BattleCli)처럼 모르는 칸, 겹친 칸, 자리에 맞지 않는 값을 거절한다.
    /// </summary>
    public sealed partial class BattleDataReader
    {
        private readonly XElement _config;
        private readonly IReadOnlyDictionary<string, StatusDef> _statuses;
        private readonly Dictionary<string, SkillDef> _skills;
        private readonly SkillDef[] _skillsInOrder;

        /// <param name="skillsJson">skills.json 의 내용.</param>
        /// <param name="statusesJson">statuses.json 의 내용. 스킬의 상태 부여가 이 정의를 가리킨다.</param>
        /// <param name="configJson">battle-config.json 의 내용.</param>
        public BattleDataReader(byte[] skillsJson, byte[] statusesJson, byte[] configJson) : this(new[] { skillsJson }, new[] { statusesJson }, configJson) { }

        /// <summary>
        /// 스킬 파일과 상태 파일을 여러 개 읽는다(skills.json 과 런 카드의 스킬 파일처럼). 스킬은 모든 상태 파일의 정의를 함께 쓴다.
        /// 스킬이나 상태의 id 가 겹치면 같은 파일이든 다른 파일이든 거절한다. 스킬 순서는 파일 순서, 그 안의 순서다.
        /// </summary>
        public BattleDataReader(IReadOnlyList<byte[]> skillsJsons, IReadOnlyList<byte[]> statusesJsons, byte[] configJson)
        {
            if (skillsJsons == null || statusesJsons == null || skillsJsons.Contains(null) || statusesJsons.Contains(null)) throw new ArgumentException("a skill or status file is null");
            _config = Parse(configJson);
            var statuses = new Dictionary<string, StatusDef>();
            foreach (var status in statusesJsons.SelectMany(json => ParseList(json, "statuses")).Select(ToStatus))
            {
                if (statuses.ContainsKey(status.Id)) throw new ArgumentException("status " + status.Id + " is defined twice");
                statuses.Add(status.Id, status);
            }

            _statuses = new ReadOnlyDictionary<string, StatusDef>(statuses);
            _skillsInOrder = skillsJsons.SelectMany(json => ParseList(json, "skills")).Select(ToSkill).ToArray();
            _skills = new Dictionary<string, SkillDef>();
            foreach (var skill in _skillsInOrder)
            {
                if (_skills.ContainsKey(skill.Id)) throw new ArgumentException("skill " + skill.Id + " is defined twice");
                _skills.Add(skill.Id, skill);
            }
        }

        /// <summary>파일에 적힌 스킬. 파일의 순서다.</summary>
        public IEnumerable<SkillDef> Skills => _skillsInOrder.Select(skill => skill);

        /// <summary>파일에 적힌 상태 정의.</summary>
        public IReadOnlyDictionary<string, StatusDef> Statuses => _statuses;

        /// <summary>판 하나를 주어진 시드의 자동전투로.</summary>
        public BattleSetup Battle(byte[] battleJson, int seed)
        {
            var battle = Parse(battleJson);
            return new BattleSetup
            {
                BattleId = Text(battle, "battleId"),
                Seed = seed,
                Speed = Whole(battle, "speed"),
                AutoBattle = true,
                AutoBattlePolicy = Policy(),
                // 런의 판 파일은 적만 두고 플레이어를 조립해 넣는다. 그런 파일은 player 가 없어 null 이다.
                Player = battle.Element("player") == null ? null : ToUnit(battle.Element("player"), "player", UnitKeys),
                Enemies = Items(battle, "enemies").Select(ToEnemy).ToList(),
                Companions = Items(battle, "companions").Select(ToCompanion).ToList(),
                Config = Config()
            };
        }

        public BattleConfig Config()
        {
            var damage = _config.Element("damage");
            return new BattleConfig
            {
                MaxEnemies = Whole(_config, "maxEnemies"),
                MaxRounds = Whole(_config, "maxRounds"),
                SpeedOptions = Items(_config, "speedOptions").Select(speed => Whole(speed.Value)).ToArray(),
                StatLimits = new StatLimits(Limit),
                Damage = new DamageConfig(Number(damage, "defenseConstant"), Whole(damage, "minDamage"), Number(damage, "variancePercent"))
            };
        }

        public StatRange Limit(StatType stat)
        {
            var range = _config.Element("statLimits").Element(Key(stat));
            return new StatRange(Number(range, "min"), OptionalNumber(range, "max"));
        }

        private AutoBattlePolicy Policy()
        {
            var policy = _config.Element("autoBattlePolicy");
            return new AutoBattlePolicy(Named<SkillPriority>(policy, "skillPriority"), Whole(policy, "healThresholdPercent"), Whole(policy, "preferAoeWhenEnemies"),
                Named<EnergyUse>(policy, "energyUse"), Flag(policy, "healFirst"));
        }

        private static readonly string[] UnitKeys = { "sourceId", "stats", "modifiers", "initialEnergy", "startHp", "skills", "immuneCategories" };
        private static readonly string[] EnemyKeys = UnitKeys.Concat(new[] { "unitType", "slotIndex" }).ToArray();
        private static readonly string[] OwnedSkillKeys = { "id", "source", "level" };

        private UnitSetup ToUnit(XElement unit, string name, string[] keys)
        {
            CheckObject(unit, name, keys);
            NotNull(unit, "modifiers", "skills", "immuneCategories");
            return new UnitSetup
            {
                SourceId = Text(unit, "sourceId"),
                BaseStats = new StatBlock(stat => Number(unit.Element("stats"), Key(stat))),
                Modifiers = List(unit, "modifiers").Select(ToModifier).ToList(),
                InitialEnergy = OptionalWhole(unit, "initialEnergy"),
                StartHp = OptionalWhole(unit, "startHp"),
                Skills = List(unit, "skills").Select(skill => OwnedSkill(skill)).Select(skill => new SkillSetup(_skills[Text(skill, "id")], Named<SkillSource>(skill, "source"), OptionalWhole(skill, "level")))
                    .ToList(),
                ImmuneCategories = List(unit, "immuneCategories").Select(name => Parse<StatusCategory>("immuneCategories", ItemText(name, "immuneCategories"))).ToList()
            };
        }

        private UnitSetup ToEnemy(XElement enemy)
        {
            var unit = ToUnit(enemy, "enemies", EnemyKeys);
            unit.UnitType = Named<UnitType>(enemy, "unitType");
            unit.SlotIndex = Whole(enemy, "slotIndex");
            return unit;
        }

        private static XElement OwnedSkill(XElement skill)
        {
            CheckObject(skill, "skills", OwnedSkillKeys);
            return skill;
        }

        private CompanionSetup ToCompanion(XElement companion)
        {
            return new CompanionSetup
            {
                Slot = Whole(companion, "slot"),
                PetId = Text(companion, "petId"),
                Skills = Items(companion, "skills").Select(id => _skills[id.Value]).ToList()
            };
        }

        private static StatModifier ToModifier(XElement modifier)
        {
            return new StatModifier(Named<StatType>(modifier, "stat"), Named<ModifierKind>(modifier, "kind"), Number(modifier, "value"),
                new StatSource(Named<StatSourceKind>(modifier, "source"), Whole(modifier, "sourceId")));
        }

        private static readonly string[] StatusKeys =
        {
            "id", "name", "category", "isDebuff", "refreshMode", "maxStacks", "defaultDurationTurns", "tickCoefPercent", "tickStepPercent", "controlType", "failChance",
            "thawPerTurn", "healTakenPercent", "statModifier", "removedBy", "targetFilter", "dispellable", "iconKey"
        };

        private static readonly string[] StatChangeKeys = { "stat", "kind", "value" };

        private static StatusDef ToStatus(XElement status)
        {
            CheckObject(status, "statuses", StatusKeys);
            foreach (var field in new[] { "failChance", "thawPerTurn", "healTakenPercent", "targetFilter" })
            {
                if (Has(status, field)) throw new ArgumentException(field + " is not supported yet");
            }

            if (List(status, "removedBy").Any()) throw new ArgumentException("a removedBy with values is not supported yet");
            return new StatusDef(Text(status, "id"), Named<StatusCategory>(status, "category"), Flag(status, "isDebuff"), Named<RefreshMode>(status, "refreshMode"),
                OptionalWhole(status, "maxStacks"), OptionalWhole(status, "defaultDurationTurns"), OptionalNumber(status, "tickCoefPercent"),
                Has(status, "controlType") ? Named<ControlType>(status, "controlType") : (ControlType?)null,
                Has(status, "statModifier") ? ToChange(status.Element("statModifier")) : null,
                Has(status, "dispellable") ? Flag(status, "dispellable") : (bool?)null, Text(status, "name"), OptionalText(status, "iconKey"),
                OptionalNumber(status, "tickStepPercent"));
        }

        /// <summary>stat, kind, value 세 칸의 보정. name 은 오류 문구에 쓰는 칸 이름이다.</summary>
        private static StatChange ToChange(XElement modifier, string name = "statModifier")
        {
            CheckObject(modifier, name, StatChangeKeys);
            return new StatChange(Named<StatType>(modifier, "stat"), Named<ModifierKind>(modifier, "kind"), Number(modifier, "value"));
        }

        private static readonly string[] SkillKeys =
        {
            "id", "name", "kind", "trigger", "triggerParam", "cost", "targetType", "effects", "chance", "maxTriggersPerTurn", "cooldownTurns",
            "levelTable", "conditionalDamage", "triggerAction", "vfxKey"
        };

        private static readonly string[] EffectKeys =
        {
            "type", "targetType", "coefPercent", "maxHpPercent", "hits", "damageKind", "damageOptions", "statusId", "chance", "stacks",
            "statModifier", "maxStacks", "durationTurns", "energyAmount"
        };

        private static readonly string[] DamageOptionKeys = { "unavoidable", "ignoreDefensePercent", "piercesShield" };

        /// <summary>효과 종류마다 쓰는 값. type 과 targetType 은 모든 종류가 쓴다.</summary>
        private static string[] Uses(EffectType type)
        {
            switch (type)
            {
                case EffectType.Damage: return new[] { "coefPercent", "hits", "damageKind", "damageOptions" };
                case EffectType.Heal: return new[] { "coefPercent", "maxHpPercent" };
                case EffectType.Shield: return new[] { "coefPercent", "maxHpPercent", "durationTurns" };
                case EffectType.ApplyStatus: return new[] { "statusId", "chance", "stacks", "durationTurns" };
                case EffectType.StatMod: return new[] { "statModifier", "maxStacks", "durationTurns" };
                case EffectType.EnergyMod: return new[] { "energyAmount" };
                default: return new string[0];
            }
        }

        private static readonly string[] LevelKeys = { "coefPercent", "maxHpPercent", "chance", "bonusPercent", "effects" };
        private static readonly string[] EffectLevelKeys = { "coefPercent", "maxHpPercent", "hits", "chance", "stacks", "energyAmount" };
        private static readonly string[] ConditionalKeys = { "statusId", "minStacks", "damageKind", "bonusPercent" };

        private SkillDef ToSkill(XElement skill)
        {
            CheckObject(skill, "skills", SkillKeys);
            if (!Has(skill, "effects")) throw new ArgumentException("effects is null");
            NotNull(skill, "cooldownTurns");
            if (OptionalWhole(skill, "cooldownTurns") is int cooldown && cooldown != 0) throw new ArgumentException("cooldownTurns is not supported, it must be 0");
            var def = new SkillDef(Text(skill, "id"), Named<SkillTrigger>(skill, "trigger"), Named<TargetType>(skill, "targetType"),
                List(skill, "effects").Select(ToEffect), Whole(skill, "cost"), OptionalWhole(skill, "triggerParam"),
                OptionalWhole(skill, "chance"), OptionalWhole(skill, "maxTriggersPerTurn"), Text(skill, "name"), OptionalText(skill, "vfxKey"),
                Map(skill, "levelTable").ToDictionary(level => Index(level, "levelTable"), ToLevel),
                Has(skill, "conditionalDamage") ? ToConditional(skill.Element("conditionalDamage")) : null,
                Has(skill, "triggerAction") ? Named<ActionType>(skill, "triggerAction") : (ActionType?)null);
            if (def.Kind != Named<SkillKind>(skill, "kind")) throw new ArgumentException("kind of " + def.Trigger + " must be " + def.Kind);
            return def;
        }

        // 숫자로 시작하는 이름(레벨, 효과 자리)은 item 속성에 온다.
        private static SkillLevel ToLevel(XElement level)
        {
            if (IsNull(level)) return null;
            CheckObject(level, "levelTable", LevelKeys);
            return new SkillLevel(OptionalNumber(level, "coefPercent"), OptionalNumber(level, "maxHpPercent"), OptionalWhole(level, "chance"), OptionalNumber(level, "bonusPercent"),
                Map(level, "effects").ToDictionary(effect => Index(effect, "levelTable effects"), ToEffectLevel));
        }

        private static EffectLevel ToEffectLevel(XElement effect)
        {
            if (IsNull(effect)) return null;
            CheckObject(effect, "levelTable effects", EffectLevelKeys);
            return new EffectLevel(OptionalNumber(effect, "coefPercent"), OptionalNumber(effect, "maxHpPercent"), OptionalWhole(effect, "hits"),
                OptionalWhole(effect, "chance"), OptionalWhole(effect, "stacks"), OptionalWhole(effect, "energyAmount"));
        }

        private StatusDef Status(string id)
        {
            if (!_statuses.TryGetValue(id, out var status)) throw new ArgumentException("statusId is unknown: " + id);
            return status;
        }

        private ConditionalDamage ToConditional(XElement conditional)
        {
            CheckObject(conditional, "conditionalDamage", ConditionalKeys);
            return new ConditionalDamage(Status(Text(conditional, "statusId")), Whole(conditional, "minStacks"), Named<DamageKind>(conditional, "damageKind"),
                Number(conditional, "bonusPercent"));
        }

        private EffectDef ToEffect(XElement effect)
        {
            CheckObject(effect, "effects", EffectKeys);
            var type = Named<EffectType>(effect, "type");
            var unused = effect.Elements().Where(value => !IsNull(value)).Select(KeyOf).Except(new[] { "type", "targetType" }).Except(Uses(type)).ToList();
            if (unused.Count > 0) throw new ArgumentException(type + " does not use " + string.Join(", ", unused));
            var target = Has(effect, "targetType") ? Named<TargetType>(effect, "targetType") : (TargetType?)null;
            switch (type)
            {
                case EffectType.Damage:
                    var options = Has(effect, "damageOptions") ? effect.Element("damageOptions") : new XElement("none", new XAttribute("type", "object"));
                    CheckObject(options, "damageOptions", DamageOptionKeys);
                    NotNull(options, DamageOptionKeys);
                    return new DamageEffect(Number(effect, "coefPercent"), OptionalWhole(effect, "hits"),
                        Has(effect, "damageKind") ? Named<DamageKind>(effect, "damageKind") : (DamageKind?)null, OptionalFlag(options, "unavoidable"),
                        OptionalNumber(options, "ignoreDefensePercent") ?? 0, OptionalFlag(options, "piercesShield"), target);
                case EffectType.Heal:
                    return new HealEffect(OptionalNumber(effect, "coefPercent"), OptionalNumber(effect, "maxHpPercent"), target);
                case EffectType.Shield:
                    return new ShieldEffect(OptionalNumber(effect, "coefPercent"), OptionalNumber(effect, "maxHpPercent"), OptionalWhole(effect, "durationTurns"), target);
                case EffectType.ApplyStatus:
                    return new ApplyStatusEffect(Status(Text(effect, "statusId")), OptionalWhole(effect, "chance"), OptionalWhole(effect, "stacks"),
                        OptionalWhole(effect, "durationTurns"), target);
                case EffectType.StatMod:
                    return new StatModEffect(ToChange(Value(effect, "statModifier")), OptionalWhole(effect, "maxStacks"), OptionalWhole(effect, "durationTurns"), target);
                case EffectType.EnergyMod:
                    return new EnergyEffect(Whole(effect, "energyAmount"), target);
                default:
                    throw new ArgumentException("the effect cannot run: " + effect);
            }
        }

        private static XElement Parse(byte[] json)
        {
            // 터미널 도구처럼 UTF-8 BOM 으로 시작하는 파일도 읽는다.
            if (json.Length >= 3 && json[0] == 0xEF && json[1] == 0xBB && json[2] == 0xBF) json = json.Skip(3).ToArray();
            XElement root;
            using (var reader = JsonReaderWriterFactory.CreateJsonReader(json, XmlDictionaryReaderQuotas.Max)) root = XElement.Load(reader);
            // XML 이름으로 읽지 못한 칸 이름(이스케이프를 쓴 이름 등)은 item 속성에 온다. XML 이름이 될 수 있는 것은 그 이름으로 옮겨 같은 칸으로 찾는다.
            foreach (var element in root.DescendantsAndSelf().Where(element => element.Attribute("item") != null).ToList())
            {
                var key = element.Attribute("item").Value;
                if (!IsXmlName(key)) continue;
                element.Name = key;
                element.Attribute("item").Remove();
            }

            return root;
        }

        private static bool IsXmlName(string key)
        {
            if (key.Length == 0) return false;
            try
            {
                XmlConvert.VerifyNCName(key);
                return true;
            }
            catch (XmlException)
            {
                return false;
            }
        }

        /// <summary>맨 위가 목록인 파일(skills.json, statuses.json)의 항목.</summary>
        private static IEnumerable<XElement> ParseList(byte[] json, string name)
        {
            var root = Parse(json);
            if ((string)root.Attribute("type") != "array") throw new ArgumentException(name + " must be a list");
            return root.Elements();
        }

        /// <summary>JSON 칸의 이름. 숫자로 시작하는 이름처럼 XML 이름이 될 수 없으면 item 속성에 온다.</summary>
        private static string KeyOf(XElement element) => (string)element.Attribute("item") ?? element.Name.LocalName;

        /// <summary>레벨, 효과 자리처럼 숫자로 적는 칸 이름.</summary>
        private static int Index(XElement element, string name)
        {
            var key = KeyOf(element);
            if (!int.TryParse(key, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var index)) throw new ArgumentException(name + " key must be a number: " + key);
            return index;
        }

        /// <summary>지역 설정과 상관없이 읽는 정수.</summary>
        public static int Whole(string text) => int.Parse(text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture);

        /// <summary>"12.5" 를 스탯 값으로. 소수는 한 자리까지이고 뒤에 붙은 0 은 값이 같아 받는다("5.50").</summary>
        public static StatNumber Number(string text)
        {
            var parts = text.Split('.');
            var tenths = Whole(parts[0]) * 10L;
            if (parts.Length == 1) return StatNumber.FromTenths(tenths);

            var fraction = parts[1].TrimEnd('0');
            if (parts.Length != 2 || parts[1].Length == 0 || fraction.Length > 1) throw new ArgumentException("a stat number has one decimal place: " + text);
            if (fraction.Length == 0) return StatNumber.FromTenths(tenths);
            return StatNumber.FromTenths(text.StartsWith("-") ? tenths - Whole(fraction) : tenths + Whole(fraction));
        }

        private static string Key(StatType stat) => stat.ToString().Substring(0, 1).ToLowerInvariant() + stat.ToString().Substring(1);

        private static bool Has(XElement parent, string name) => parent.Element(name) != null && (string)parent.Element(name).Attribute("type") != "null";

        /// <summary>글자로 적은 값. 목록·객체·숫자·참거짓은 거절한다.</summary>
        private static string Text(XElement parent, string name)
        {
            var type = (string)Value(parent, name).Attribute("type");
            if (type != null && type != "string") throw new ArgumentException(name + " must be a text in " + parent);
            return parent.Element(name).Value;
        }

        private static XElement Value(XElement parent, string name)
        {
            if (!Has(parent, name)) throw new ArgumentException(name + " is missing in " + parent);
            return parent.Element(name);
        }

        /// <summary>글자 목록의 항목. 목록·객체·숫자·참거짓·null 은 거절한다.</summary>
        private static string ItemText(XElement item, string name)
        {
            var type = (string)item.Attribute("type");
            if (type != null && type != "string") throw new ArgumentException(name + " must have texts: " + item);
            return item.Value;
        }

        private static string OptionalText(XElement parent, string name) => Has(parent, name) ? Text(parent, name) : null;

        private static IEnumerable<XElement> Items(XElement parent, string name) => parent.Element(name)?.Elements() ?? Enumerable.Empty<XElement>();

        /// <summary>목록 칸의 항목. 적지 않았거나 null 이면 비어 있다.</summary>
        private static IEnumerable<XElement> List(XElement parent, string name) => Container(parent, name, "array", "a list");

        /// <summary>이름마다 값을 적는 객체 칸의 항목. 적지 않았거나 null 이면 비어 있다.</summary>
        private static IEnumerable<XElement> Map(XElement parent, string name) => Container(parent, name, "object", "an object");

        private static IEnumerable<XElement> Container(XElement parent, string name, string type, string what)
        {
            if (!Has(parent, name)) return Enumerable.Empty<XElement>();
            if ((string)parent.Element(name).Attribute("type") != type) throw new ArgumentException(name + " must be " + what + " in " + parent);
            if (parent.Element(name).Attribute("__type") != null) throw new ArgumentException(name + " has an unknown field: __type");
            return parent.Element(name).Elements();
        }

        private static bool IsNull(XElement element) => (string)element.Attribute("type") == "null";

        /// <summary>적지 않아도 되지만 null 로 적을 수는 없는 칸(터미널 도구에서 null 이 없는 값).</summary>
        private static void NotNull(XElement parent, params string[] names)
        {
            foreach (var name in names)
            {
                if (parent.Element(name) != null && IsNull(parent.Element(name))) throw new ArgumentException(name + " cannot be null in " + parent);
            }
        }

        /// <summary>객체이고, 아는 칸만 한 번씩 적었는지 본다. 터미널 도구의 읽기처럼 모르는 칸과 겹친 칸을 거절한다.</summary>
        private static void CheckObject(XElement element, string name, string[] keys)
        {
            if ((string)element.Attribute("type") != "object") throw new ArgumentException(name + " must have objects: " + element);
            // 객체 첫 칸의 "__type" 은 형식 힌트로 읽혀 속성에 온다. 터미널 도구에는 모르는 칸이다.
            if (element.Attribute("__type") != null) throw new ArgumentException(name + " has an unknown field: __type");
            var seen = new HashSet<string>();
            foreach (var key in element.Elements().Select(KeyOf))
            {
                if (!keys.Contains(key)) throw new ArgumentException(name + " has an unknown field: " + key);
                if (!seen.Add(key)) throw new ArgumentException(name + " has " + key + " twice");
            }
        }

        /// <summary>이름 그대로만 받는다. 숫자("0")와 쉼표로 묶은 이름("A,B")은 Enum.Parse 가 받지만 거절한다.</summary>
        private static T Named<T>(XElement parent, string name) where T : struct => Parse<T>(name, Text(parent, name));

        private static T Parse<T>(string name, string text) where T : struct
        {
            if (!Enum.GetNames(typeof(T)).Contains(text)) throw new ArgumentException(name + " is not a " + typeof(T).Name + ": " + text);
            return (T)Enum.Parse(typeof(T), text);
        }

        private static int Whole(XElement parent, string name) => Whole(NumberText(parent, name));

        /// <summary>숫자로 적은 값만 받는다. "2" 처럼 글자로 적은 숫자는 거절한다.</summary>
        private static string NumberText(XElement parent, string name)
        {
            var text = Value(parent, name).Value;
            if ((string)parent.Element(name).Attribute("type") != "number") throw new ArgumentException(name + " must be a number in " + parent);
            return text;
        }

        private static bool Flag(XElement parent, string name)
        {
            if (!Has(parent, name) || (string)parent.Element(name).Attribute("type") != "boolean") throw new ArgumentException(name + " must be true or false in " + parent);
            return parent.Element(name).Value == "true";
        }

        private static bool OptionalFlag(XElement parent, string name) => Has(parent, name) && Flag(parent, name);

        private static int? OptionalWhole(XElement parent, string name) => Has(parent, name) ? Whole(parent, name) : (int?)null;

        private static StatNumber Number(XElement parent, string name) => Number(NumberText(parent, name));

        private static StatNumber? OptionalNumber(XElement parent, string name) => Has(parent, name) ? Number(parent, name) : (StatNumber?)null;
    }
}
