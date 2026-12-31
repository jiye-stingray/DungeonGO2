using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.Serialization.Json;
using System.Xml;
using System.Xml.Linq;
using DungeonGO2.Battle;

namespace DungeonGO2.Tests.EditMode.Battle
{
    /// <summary>
    /// Assets/Data/Battle 의 JSON 을 테스트가 쓰는 전투로 읽는다. 터미널 도구의 읽기와 따로 있어, 두 읽기가 같은 기준 로그를 내는지 본다.
    /// 모르는 값의 거절은 터미널 도구의 일이라 여기서는 필요한 값만 읽는다.
    /// </summary>
    internal static class BattleDataFile
    {
        private static readonly Dictionary<string, XElement> Files = new Dictionary<string, XElement>();
        private static Dictionary<string, SkillDef> _skills;
        private static Dictionary<string, StatusDef> _statuses;

        public static IReadOnlyDictionary<string, StatusDef> Statuses =>
            _statuses ?? (_statuses = Read("statuses.json").Elements().Select(ToStatus).ToDictionary(status => status.Id));

        /// <summary>파일에 적힌 스킬. 정의는 바뀌지 않으므로 한 번만 만든다.</summary>
        public static IReadOnlyDictionary<string, SkillDef> Skills =>
            _skills ?? (_skills = Read("skills.json").Elements().Select(ToSkill).ToDictionary(skill => skill.Id));

        /// <summary>기준 로그와 같은 시드의 자동전투.</summary>
        public static BattleSetup Battle(string name)
        {
            var battle = Read(name);
            return new BattleSetup
            {
                BattleId = Text(battle, "battleId"),
                Seed = 918273,
                Speed = Whole(battle, "speed"),
                AutoBattle = true,
                AutoBattlePolicy = Policy(),
                Player = ToUnit(battle.Element("player")),
                Enemies = Items(battle, "enemies").Select(ToEnemy).ToList(),
                Companions = Items(battle, "companions").Select(ToCompanion).ToList(),
                Config = Config()
            };
        }

        public static BattleConfig Config()
        {
            var config = Read("battle-config.json");
            var damage = config.Element("damage");
            return new BattleConfig
            {
                MaxEnemies = Whole(config, "maxEnemies"),
                MaxRounds = Whole(config, "maxRounds"),
                SpeedOptions = Items(config, "speedOptions").Select(speed => BattleTestKit.Whole(speed.Value)).ToArray(),
                StatLimits = new StatLimits(Limit),
                Damage = new DamageConfig(Number(damage, "defenseConstant"), Whole(damage, "minDamage"), Number(damage, "variancePercent"))
            };
        }

        public static StatRange Limit(StatType stat)
        {
            var range = Read("battle-config.json").Element("statLimits").Element(Key(stat));
            return new StatRange(Number(range, "min"), OptionalNumber(range, "max"));
        }

        private static AutoBattlePolicy Policy()
        {
            var policy = Read("battle-config.json").Element("autoBattlePolicy");
            return new AutoBattlePolicy(Named<SkillPriority>(policy, "skillPriority"), Whole(policy, "healThresholdPercent"), Whole(policy, "preferAoeWhenEnemies"));
        }

        private static UnitSetup ToUnit(XElement unit)
        {
            return new UnitSetup
            {
                SourceId = Text(unit, "sourceId"),
                BaseStats = new StatBlock(stat => Number(unit.Element("stats"), Key(stat))),
                Modifiers = Items(unit, "modifiers").Select(ToModifier).ToList(),
                InitialEnergy = OptionalWhole(unit, "initialEnergy"),
                Skills = Items(unit, "skills").Select(skill => new SkillSetup(Skills[Text(skill, "id")], Named<SkillSource>(skill, "source"))).ToList(),
                ImmuneCategories = Items(unit, "immuneCategories").Select(name => (StatusCategory)Enum.Parse(typeof(StatusCategory), name.Value)).ToList()
            };
        }

        private static UnitSetup ToEnemy(XElement enemy)
        {
            var unit = ToUnit(enemy);
            unit.UnitType = Named<UnitType>(enemy, "unitType");
            unit.SlotIndex = Whole(enemy, "slotIndex");
            return unit;
        }

        private static CompanionSetup ToCompanion(XElement companion)
        {
            return new CompanionSetup
            {
                Slot = Whole(companion, "slot"),
                PetId = Text(companion, "petId"),
                Skills = Items(companion, "skills").Select(id => Skills[id.Value]).ToList()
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
                Has(status, "dispellable") ? Text(status, "dispellable") == "true" : (bool?)null, Text(status, "name"), Has(status, "iconKey") ? Text(status, "iconKey") : null);
        }

        private static StatChange ToChange(XElement modifier)
        {
            return new StatChange(Named<StatType>(modifier, "stat"), Named<ModifierKind>(modifier, "kind"), Number(modifier, "value"));
        }

        private static SkillDef ToSkill(XElement skill)
        {
            return new SkillDef(Text(skill, "id"), Named<SkillTrigger>(skill, "trigger"), Named<TargetType>(skill, "targetType"),
                Items(skill, "effects").Select(ToEffect), Whole(skill, "cost"), OptionalWhole(skill, "triggerParam"),
                OptionalWhole(skill, "chance"), OptionalWhole(skill, "maxTriggersPerTurn"), Text(skill, "name"), Text(skill, "vfxKey"),
                // 숫자로 시작하는 이름은 item 속성에 온다.
                Items(skill, "levelTable").ToDictionary(level => BattleTestKit.Whole(level.Attribute("item").Value),
                    level => new SkillLevel(OptionalNumber(level, "coefPercent"), OptionalNumber(level, "maxHpPercent"), OptionalWhole(level, "chance"))));
        }

        private static EffectDef ToEffect(XElement effect)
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
                    return new ApplyStatusEffect(Statuses[Text(effect, "statusId")], OptionalWhole(effect, "chance"), OptionalWhole(effect, "stacks"),
                        OptionalWhole(effect, "durationTurns"), target);
                case EffectType.StatMod:
                    return new StatModEffect(ToChange(effect.Element("statModifier")), OptionalWhole(effect, "maxStacks"), OptionalWhole(effect, "durationTurns"), target);
                case EffectType.EnergyMod:
                    return new EnergyEffect(Whole(effect, "energyAmount"), target);
                default:
                    throw new ArgumentException("the effect cannot run: " + effect);
            }
        }

        private static XElement Read(string name)
        {
            if (Files.TryGetValue(name, out var file)) return file;

            var bytes = File.ReadAllBytes(BattleGoldenLogTests.FindAsset("Data", "Battle", name));
            using (var reader = JsonReaderWriterFactory.CreateJsonReader(bytes, XmlDictionaryReaderQuotas.Max)) file = XElement.Load(reader);
            Files.Add(name, file);
            return file;
        }

        private static string Key(StatType stat) => stat.ToString().Substring(0, 1).ToLowerInvariant() + stat.ToString().Substring(1);

        private static bool Has(XElement parent, string name) => parent.Element(name) != null && (string)parent.Element(name).Attribute("type") != "null";

        private static string Text(XElement parent, string name)
        {
            if (!Has(parent, name)) throw new ArgumentException(name + " is missing in " + parent);
            return parent.Element(name).Value;
        }

        private static IEnumerable<XElement> Items(XElement parent, string name) => parent.Element(name)?.Elements() ?? Enumerable.Empty<XElement>();

        private static T Named<T>(XElement parent, string name) where T : struct => (T)Enum.Parse(typeof(T), Text(parent, name));

        private static int Whole(XElement parent, string name) => BattleTestKit.Whole(Text(parent, name));

        private static int? OptionalWhole(XElement parent, string name) => Has(parent, name) ? Whole(parent, name) : (int?)null;

        private static StatNumber Number(XElement parent, string name) => BattleTestKit.Number(Text(parent, name));

        private static StatNumber? OptionalNumber(XElement parent, string name) => Has(parent, name) ? Number(parent, name) : (StatNumber?)null;
    }
}
