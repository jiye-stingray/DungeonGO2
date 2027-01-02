using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using DungeonGO2.Battle;

/// <summary>설정, 상태, 스킬, 전투 JSON 을 읽어 전투를 만든다. 잘못된 값은 ArgumentException 이다.</summary>
internal static class BattleFiles
{
    /// <summary>쉼표로 이은 파일 여러 개. 그 이름의 파일이 있으면 쉼표가 들어 있어도 파일 하나다(--statuses, --skills).</summary>
    public static string[] Paths(string value) => File.Exists(value) ? new[] { value } : value.Split(',');

    private static readonly JsonSerializerOptions Options = new JsonSerializerOptions
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        AllowDuplicateProperties = false,
        Converters = { new StatNumberConverter() }
    };

    public static BattleSimulation Load(string configPath, string statusesPath, string skillsPath, string battlePath, int seed) =>
        Start(LoadSetup(configPath, statusesPath, skillsPath, battlePath, seed));

    public static BattleSimulation Load(string configPath, IReadOnlyList<string> statusesPaths, IReadOnlyList<string> skillsPaths, string battlePath, int seed) =>
        Start(LoadSetup(configPath, statusesPaths, skillsPaths, battlePath, seed));

    public static BattleSetup LoadSetup(string configPath, string statusesPath, string skillsPath, string battlePath, int seed) =>
        LoadSetup(configPath, new[] { statusesPath }, new[] { skillsPath }, battlePath, seed);

    /// <summary>
    /// 파일이 말하는 전투의 준비물. 돌리기 전에 바꿔 볼 수 있게 전투를 만들지 않고 돌려준다. 값의 범위는 전투를 만들 때 확인한다.
    /// 상태와 스킬은 파일 여러 개를 한 표로 읽는다. id 가 파일을 건너 겹치면 거절한다.
    /// </summary>
    public static BattleSetup LoadSetup(string configPath, IReadOnlyList<string> statusesPaths, IReadOnlyList<string> skillsPaths, string battlePath, int seed)
    {
        var config = Read<ConfigFile>(configPath);
        var skills = SkillFiles.Load(skillsPaths, StatusFiles.Load(statusesPaths));
        var battle = Read<SetupFile>(battlePath);
        // 런의 판 파일은 적만 적고 플레이어는 런의 시작 구성으로 조립한다. 그 판은 런 도구로 돌린다.
        if (battle.Player == null) throw new ArgumentException(battlePath + " has no player; a run battle file holds only enemies, so run it with BattleLab --run <run file> --format trace");
        var setup = new BattleSetup
        {
            BattleId = battle.BattleId,
            Seed = seed,
            Speed = battle.Speed,
            AutoBattle = true,
            AutoBattlePolicy = ToPolicy(config.AutoBattlePolicy),
            Player = ToUnit(battle.Player, skills),
            Enemies = battle.Enemies?.Select(enemy => ToEnemy(enemy, skills)).ToList(),
            Companions = battle.Companions?.Select(companion => ToCompanion(companion, skills)).ToList(),
            Config = new BattleConfig
            {
                MaxEnemies = config.MaxEnemies,
                MaxRounds = config.MaxRounds,
                SpeedOptions = config.SpeedOptions,
                StatLimits = ToLimits(config.StatLimits),
                Damage = config.Damage == null ? null : new DamageConfig(config.Damage.DefenseConstant, config.Damage.MinDamage, config.Damage.VariancePercent)
            }
        };

        return setup;
    }

    /// <summary>터미널 도구가 쓰는 규칙으로 전투를 만든다.</summary>
    public static BattleSimulation Start(BattleSetup setup) => new BattleSimulation(setup, new TemporaryBattleRules());

    internal static T Read<T>(string path) where T : class
    {
        try
        {
            return JsonSerializer.Deserialize<T>(File.ReadAllText(path), Options)
                ?? throw new ArgumentException(path + ": the file is null");
        }
        catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is JsonException)
        {
            var place = (e as JsonException)?.Path;
            throw new ArgumentException(path + ": " + e.Message + (place == null || e.Message.Contains("Path: ") ? "" : " Path: " + place));
        }
    }

    private static AutoBattlePolicy ToPolicy(PolicyFile policy)
    {
        return policy == null ? null : new AutoBattlePolicy(Named<SkillPriority>("skillPriority", policy.SkillPriority),
            policy.HealThresholdPercent, policy.PreferAoeWhenEnemies, Named<EnergyUse>("energyUse", policy.EnergyUse), policy.HealFirst);
    }

    private static UnitSetup ToUnit(UnitFile unit, Dictionary<string, SkillDef> skills)
    {
        if (unit == null) return null;

        return new UnitSetup
        {
            SourceId = unit.SourceId,
            BaseStats = unit.Stats == null ? null : new StatBlock(PerStat("stats", unit.Stats, (_, value) => value)),
            Modifiers = unit.Modifiers?.Select(ToModifier).ToList(),
            InitialEnergy = unit.InitialEnergy,
            StartHp = unit.StartHp,
            Skills = unit.Skills?.Select(skill => ToSkill(skill, skills)).ToList(),
            ImmuneCategories = unit.ImmuneCategories?.Select(name => Named<StatusCategory>("immuneCategories", name)).ToList()
        };
    }

    private static StatLimits ToLimits(Dictionary<string, RangeFile> limits)
    {
        return limits == null ? null : new StatLimits(PerStat("statLimits", limits, (stat, range) =>
        {
            if (range == null) throw new ArgumentException("statLimits has a null value: " + stat);
            return new StatRange(range.Min, range.Max);
        }));
    }

    /// <summary>스탯 17개가 빠짐없이, 그것만 적혀 있어야 한다. 이름은 스탯 키의 첫 글자를 소문자로 쓴 것이다.</summary>
    private static Func<StatType, TValue> PerStat<TFile, TValue>(string field, Dictionary<string, TFile> values, Func<StatType, TFile, TValue> convert)
    {
        var names = StatTypes.All.ToDictionary(stat => JsonNamingPolicy.CamelCase.ConvertName(stat.ToString()));
        foreach (var name in names.Keys.Where(name => !values.ContainsKey(name))) throw new ArgumentException(field + " has no " + name);
        foreach (var name in values.Keys.Where(name => !names.ContainsKey(name))) throw new ArgumentException(field + " has an unknown stat: " + name);

        return stat => convert(stat, values[JsonNamingPolicy.CamelCase.ConvertName(stat.ToString())]);
    }

    private static StatModifier ToModifier(ModifierFile modifier)
    {
        return modifier == null ? null : new StatModifier(Named<StatType>("modifier stat", modifier.Stat),
            Named<ModifierKind>("modifier kind", modifier.Kind), modifier.Value,
            new StatSource(Named<StatSourceKind>("modifier source", modifier.Source), modifier.SourceId));
    }

    private static SkillSetup ToSkill(OwnedSkillFile skill, Dictionary<string, SkillDef> skills)
    {
        return skill == null ? null : new SkillSetup(Find(skill.Id, skills), Named<SkillSource>("skill source", skill.Source), skill.Level);
    }

    private static CompanionSetup ToCompanion(CompanionFile companion, Dictionary<string, SkillDef> skills)
    {
        return companion == null ? null : new CompanionSetup
        {
            Slot = companion.Slot,
            PetId = companion.PetId,
            Skills = companion.Skills?.Select(id => Find(id, skills)).ToList()
        };
    }

    private static SkillDef Find(string id, Dictionary<string, SkillDef> skills)
    {
        return id != null && skills.TryGetValue(id, out var skill) ? skill : throw new ArgumentException("skills has an unknown skill: " + id);
    }

    /// <summary>적힌 이름 하나와 정확히 같은 값만 받는다. 숫자나 쉼표로 이은 이름은 거절한다.</summary>
    internal static T Named<T>(string field, string name) where T : struct, Enum
    {
        if (!Enum.GetNames<T>().Contains(name)) throw new ArgumentException(field + " is unknown: " + name);
        return Enum.Parse<T>(name);
    }

    /// <summary>안에서 난 오류의 앞에 자리를 붙인다.</summary>
    internal static T At<T>(string place, Func<T> read)
    {
        try
        {
            return read();
        }
        catch (ArgumentException e)
        {
            throw new ArgumentException(place + ": " + e.Message);
        }
    }

    private static UnitSetup ToEnemy(EnemyFile enemy, Dictionary<string, SkillDef> skills)
    {
        var unit = ToUnit(enemy, skills);
        if (unit == null) return null;

        unit.UnitType = Named<UnitType>("unitType", enemy.UnitType);
        unit.SlotIndex = enemy.SlotIndex;
        return unit;
    }

    /// <summary>JSON 에 적힌 글자를 그대로 0.1 단위로 옮긴다. 둘째 자리부터는 0 만 받는다.</summary>
    private sealed class StatNumberConverter : JsonConverter<StatNumber>
    {
        public override StatNumber Read(ref Utf8JsonReader reader, Type type, JsonSerializerOptions options)
        {
            if (reader.TokenType != JsonTokenType.Number) throw new JsonException();

            var text = Encoding.UTF8.GetString(reader.ValueSpan);
            var digits = Regex.Match(text, @"^(-?[0-9]+)(?:\.([0-9])0*)?$");
            if (!digits.Success) throw new JsonException("a stat value can have one decimal place: " + text);

            var tenths = BigInteger.Parse(digits.Groups[1].Value + (digits.Groups[2].Success ? digits.Groups[2].Value : "0"), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture);
            if (BigInteger.Abs(tenths) > int.MaxValue * 10L) throw new JsonException("the stat value is too large: " + text);
            return StatNumber.FromTenths((long)tenths);
        }

        public override void Write(Utf8JsonWriter writer, StatNumber value, JsonSerializerOptions options) => throw new NotSupportedException();
    }

    private sealed class ConfigFile
    {
        public required int MaxEnemies { get; set; }
        public required int MaxRounds { get; set; }
        public required int[] SpeedOptions { get; set; }
        public required DamageFile Damage { get; set; }
        public required PolicyFile AutoBattlePolicy { get; set; }
        public required Dictionary<string, RangeFile> StatLimits { get; set; }
    }

    private sealed class DamageFile
    {
        public required StatNumber DefenseConstant { get; set; }
        public required int MinDamage { get; set; }
        public required StatNumber VariancePercent { get; set; }
    }

    private sealed class RangeFile
    {
        public required StatNumber Min { get; set; }
        /// <summary>상한이 없으면 null 이다.</summary>
        public required StatNumber? Max { get; set; }
    }

    private sealed class PolicyFile
    {
        public required string SkillPriority { get; set; }
        public required int HealThresholdPercent { get; set; }
        public required int PreferAoeWhenEnemies { get; set; }
        public required string EnergyUse { get; set; }
        public required bool HealFirst { get; set; }
    }

    private sealed class SetupFile
    {
        public required string BattleId { get; set; }
        public required int Speed { get; set; }
        public UnitFile Player { get; set; }
        public required List<EnemyFile> Enemies { get; set; }
        public List<CompanionFile> Companions { get; set; } = new List<CompanionFile>();
    }

    private class UnitFile
    {
        public required string SourceId { get; set; }
        public required Dictionary<string, StatNumber> Stats { get; set; }
        public List<ModifierFile> Modifiers { get; set; } = new List<ModifierFile>();
        public int? InitialEnergy { get; set; }
        public int? StartHp { get; set; }
        public List<OwnedSkillFile> Skills { get; set; } = new List<OwnedSkillFile>();
        public List<string> ImmuneCategories { get; set; } = new List<string>();
    }

    private sealed class EnemyFile : UnitFile
    {
        public required string UnitType { get; set; }
        public required int SlotIndex { get; set; }
    }

    private sealed class ModifierFile
    {
        public required string Stat { get; set; }
        public required string Kind { get; set; }
        public required StatNumber Value { get; set; }
        public required string Source { get; set; }
        public required int SourceId { get; set; }
    }

    private sealed class OwnedSkillFile
    {
        public required string Id { get; set; }
        public required string Source { get; set; }
        public int? Level { get; set; }
    }

    private sealed class CompanionFile
    {
        public required int Slot { get; set; }
        public required string PetId { get; set; }
        public required List<string> Skills { get; set; }
    }
}
