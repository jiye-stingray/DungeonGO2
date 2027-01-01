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
    /// 모르는 값의 거절은 터미널 도구의 일이라 여기서는 필요한 값만 읽는다.
    /// </summary>
    public sealed class BattleDataReader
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
            foreach (var status in statusesJsons.SelectMany(json => Parse(json).Elements()).Select(ToStatus))
            {
                if (statuses.ContainsKey(status.Id)) throw new ArgumentException("status " + status.Id + " is defined twice");
                statuses.Add(status.Id, status);
            }

            _statuses = new ReadOnlyDictionary<string, StatusDef>(statuses);
            _skillsInOrder = skillsJsons.SelectMany(json => Parse(json).Elements()).Select(ToSkill).ToArray();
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
                Player = ToUnit(battle.Element("player")),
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

        private UnitSetup ToUnit(XElement unit)
        {
            return new UnitSetup
            {
                SourceId = Text(unit, "sourceId"),
                BaseStats = new StatBlock(stat => Number(unit.Element("stats"), Key(stat))),
                Modifiers = Items(unit, "modifiers").Select(ToModifier).ToList(),
                InitialEnergy = OptionalWhole(unit, "initialEnergy"),
                StartHp = OptionalWhole(unit, "startHp"),
                Skills = Items(unit, "skills").Select(skill => new SkillSetup(_skills[Text(skill, "id")], Named<SkillSource>(skill, "source"), OptionalWhole(skill, "level") ?? 1))
                    .ToList(),
                ImmuneCategories = Items(unit, "immuneCategories").Select(name => Parse<StatusCategory>("immuneCategories", name.Value)).ToList()
            };
        }

        private UnitSetup ToEnemy(XElement enemy)
        {
            var unit = ToUnit(enemy);
            unit.UnitType = Named<UnitType>(enemy, "unitType");
            unit.SlotIndex = Whole(enemy, "slotIndex");
            return unit;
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

        private static StatusDef ToStatus(XElement status)
        {
            return new StatusDef(Text(status, "id"), Named<StatusCategory>(status, "category"), Text(status, "isDebuff") == "true", Named<RefreshMode>(status, "refreshMode"),
                OptionalWhole(status, "maxStacks"), OptionalWhole(status, "defaultDurationTurns"), OptionalNumber(status, "tickCoefPercent"),
                Has(status, "controlType") ? Named<ControlType>(status, "controlType") : (ControlType?)null,
                Has(status, "statModifier") ? ToChange(status.Element("statModifier")) : null,
                Has(status, "dispellable") ? Text(status, "dispellable") == "true" : (bool?)null, Text(status, "name"), OptionalText(status, "iconKey"));
        }

        private static StatChange ToChange(XElement modifier)
        {
            return new StatChange(Named<StatType>(modifier, "stat"), Named<ModifierKind>(modifier, "kind"), Number(modifier, "value"));
        }

        private SkillDef ToSkill(XElement skill)
        {
            return new SkillDef(Text(skill, "id"), Named<SkillTrigger>(skill, "trigger"), Named<TargetType>(skill, "targetType"),
                Items(skill, "effects").Select(ToEffect), Whole(skill, "cost"), OptionalWhole(skill, "triggerParam"),
                OptionalWhole(skill, "chance"), OptionalWhole(skill, "maxTriggersPerTurn"), Text(skill, "name"), OptionalText(skill, "vfxKey"),
                Items(skill, "levelTable").ToDictionary(level => Whole(level.Attribute("item").Value), ToLevel),
                Has(skill, "conditionalDamage") ? ToConditional(skill.Element("conditionalDamage")) : null,
                Has(skill, "triggerAction") ? Named<ActionType>(skill, "triggerAction") : (ActionType?)null);
        }

        // 숫자로 시작하는 이름(레벨, 효과 자리)은 item 속성에 온다.
        private static SkillLevel ToLevel(XElement level)
        {
            if (IsNull(level)) return null;
            CheckObject(level, "levelTable");
            return new SkillLevel(OptionalNumber(level, "coefPercent"), OptionalNumber(level, "maxHpPercent"), OptionalWhole(level, "chance"), OptionalNumber(level, "bonusPercent"),
                Items(level, "effects").ToDictionary(effect => Whole(effect.Attribute("item").Value), ToEffectLevel));
        }

        private static EffectLevel ToEffectLevel(XElement effect)
        {
            if (IsNull(effect)) return null;
            CheckObject(effect, "levelTable effects");
            return new EffectLevel(OptionalNumber(effect, "coefPercent"), OptionalNumber(effect, "maxHpPercent"), OptionalWhole(effect, "hits"),
                OptionalWhole(effect, "chance"), OptionalWhole(effect, "stacks"), OptionalWhole(effect, "energyAmount"));
        }

        private ConditionalDamage ToConditional(XElement conditional)
        {
            return new ConditionalDamage(_statuses[Text(conditional, "statusId")], Whole(conditional, "minStacks"), Named<DamageKind>(conditional, "damageKind"),
                Number(conditional, "bonusPercent"));
        }

        private EffectDef ToEffect(XElement effect)
        {
            var target = Has(effect, "targetType") ? Named<TargetType>(effect, "targetType") : (TargetType?)null;
            switch (Named<EffectType>(effect, "type"))
            {
                case EffectType.Damage:
                    var options = effect.Element("damageOptions") ?? new XElement("none");
                    return new DamageEffect(Number(effect, "coefPercent"), OptionalWhole(effect, "hits"),
                        Has(effect, "damageKind") ? Named<DamageKind>(effect, "damageKind") : (DamageKind?)null, (string)options.Element("unavoidable") == "true",
                        OptionalNumber(options, "ignoreDefensePercent") ?? 0, (string)options.Element("piercesShield") == "true", target);
                case EffectType.Heal:
                    return new HealEffect(OptionalNumber(effect, "coefPercent"), OptionalNumber(effect, "maxHpPercent"), target);
                case EffectType.Shield:
                    return new ShieldEffect(OptionalNumber(effect, "coefPercent"), OptionalNumber(effect, "maxHpPercent"), OptionalWhole(effect, "durationTurns"), target);
                case EffectType.ApplyStatus:
                    return new ApplyStatusEffect(_statuses[Text(effect, "statusId")], OptionalWhole(effect, "chance"), OptionalWhole(effect, "stacks"),
                        OptionalWhole(effect, "durationTurns"), target);
                case EffectType.StatMod:
                    return new StatModEffect(ToChange(effect.Element("statModifier")), OptionalWhole(effect, "maxStacks"), OptionalWhole(effect, "durationTurns"), target);
                case EffectType.EnergyMod:
                    return new EnergyEffect(Whole(effect, "energyAmount"), target);
                default:
                    throw new ArgumentException("the effect cannot run: " + effect);
            }
        }

        private static XElement Parse(byte[] json)
        {
            using (var reader = JsonReaderWriterFactory.CreateJsonReader(json, XmlDictionaryReaderQuotas.Max)) return XElement.Load(reader);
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

        private static string Text(XElement parent, string name)
        {
            if (!Has(parent, name)) throw new ArgumentException(name + " is missing in " + parent);
            return parent.Element(name).Value;
        }

        private static string OptionalText(XElement parent, string name) => Has(parent, name) ? Text(parent, name) : null;

        private static IEnumerable<XElement> Items(XElement parent, string name) => parent.Element(name)?.Elements() ?? Enumerable.Empty<XElement>();

        private static bool IsNull(XElement element) => (string)element.Attribute("type") == "null";

        private static void CheckObject(XElement element, string name)
        {
            if ((string)element.Attribute("type") != "object") throw new ArgumentException(name + " must have objects: " + element);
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
            var text = Text(parent, name);
            if ((string)parent.Element(name).Attribute("type") != "number") throw new ArgumentException(name + " must be a number in " + parent);
            return text;
        }

        private static bool Flag(XElement parent, string name)
        {
            if (!Has(parent, name) || (string)parent.Element(name).Attribute("type") != "boolean") throw new ArgumentException(name + " must be true or false in " + parent);
            return parent.Element(name).Value == "true";
        }

        private static int? OptionalWhole(XElement parent, string name) => Has(parent, name) ? Whole(parent, name) : (int?)null;

        private static StatNumber Number(XElement parent, string name) => Number(NumberText(parent, name));

        private static StatNumber? OptionalNumber(XElement parent, string name) => Has(parent, name) ? Number(parent, name) : (StatNumber?)null;
    }
}
