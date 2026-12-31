using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using DungeonGO2.Battle;

/// <summary>설정과 전투 JSON 을 읽어 전투를 만든다. 잘못된 값은 ArgumentException 이다.</summary>
internal static class BattleFiles
{
    private static readonly JsonSerializerOptions Options = new JsonSerializerOptions
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow
    };

    public static BattleSimulation Load(string configPath, string battlePath, int seed)
    {
        var config = Read<ConfigFile>(configPath);
        var battle = Read<SetupFile>(battlePath);
        var setup = new BattleSetup
        {
            BattleId = battle.BattleId,
            Seed = seed,
            Speed = battle.Speed,
            AutoBattle = true,
            AutoBattlePolicy = ToPolicy(config.AutoBattlePolicy),
            Player = ToUnit(battle.Player),
            Enemies = battle.Enemies?.Select(ToEnemy).ToList(),
            Config = new BattleConfig
            {
                MaxEnemies = config.MaxEnemies,
                MaxRounds = config.MaxRounds,
                SpeedOptions = config.SpeedOptions
            }
        };

        return new BattleSimulation(setup, new TemporaryBattleRules(config.TemporaryDamageSpreadPercent));
    }

    private static T Read<T>(string path) where T : class
    {
        try
        {
            return JsonSerializer.Deserialize<T>(File.ReadAllText(path), Options)
                ?? throw new ArgumentException(path + ": the file is null");
        }
        catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is JsonException)
        {
            throw new ArgumentException(path + ": " + e.Message);
        }
    }

    private static AutoBattlePolicy ToPolicy(PolicyFile policy)
    {
        return policy == null ? null : new AutoBattlePolicy(Named<SkillPriority>("skillPriority", policy.SkillPriority),
            policy.HealThresholdPercent, policy.PreferAoeWhenEnemies);
    }

    private static UnitSetup ToUnit(UnitFile unit)
    {
        if (unit == null) return null;

        var stats = unit.Stats;
        return new UnitSetup
        {
            SourceId = unit.SourceId,
            Stats = stats == null ? null : new StatBlock { Hp = stats.Hp, Atk = stats.Atk, Spd = stats.Spd },
            EnergyConfig = ToEnergy(unit.Energy),
            Skills = unit.Skills?.Select(ToSkill).ToList()
        };
    }

    private static EnergyConfig ToEnergy(EnergyFile energy)
    {
        return energy == null
            ? null
            : new EnergyConfig(energy.MaxEnergy, energy.InitialEnergy, energy.GainPerTurn, energy.GainPerBasicAttack);
    }

    private static SkillDef ToSkill(SkillFile skill)
    {
        return skill == null ? null : new SkillDef(skill.Id, skill.Cost,
            Named<TargetType>("targetType", skill.TargetType), Named<EffectType>("effect", skill.Effect), skill.CoefPercent);
    }

    /// <summary>적힌 이름 하나와 정확히 같은 값만 받는다. 숫자나 쉼표로 이은 이름은 거절한다.</summary>
    private static T Named<T>(string field, string name) where T : struct, Enum
    {
        if (!Enum.GetNames<T>().Contains(name)) throw new ArgumentException(field + " is unknown: " + name);
        return Enum.Parse<T>(name);
    }

    private static UnitSetup ToEnemy(EnemyFile enemy)
    {
        var unit = ToUnit(enemy);
        if (unit == null) return null;

        unit.UnitType = Named<UnitType>("unitType", enemy.UnitType);
        unit.SlotIndex = enemy.SlotIndex;
        return unit;
    }

    private sealed class ConfigFile
    {
        public required int MaxEnemies { get; set; }
        public required int MaxRounds { get; set; }
        public required int[] SpeedOptions { get; set; }
        public required int TemporaryDamageSpreadPercent { get; set; }
        public required PolicyFile AutoBattlePolicy { get; set; }
    }

    private sealed class PolicyFile
    {
        public required string SkillPriority { get; set; }
        public required int HealThresholdPercent { get; set; }
        public required int PreferAoeWhenEnemies { get; set; }
    }

    private sealed class SetupFile
    {
        public required string BattleId { get; set; }
        public required int Speed { get; set; }
        public required UnitFile Player { get; set; }
        public required List<EnemyFile> Enemies { get; set; }
    }

    private class UnitFile
    {
        public required string SourceId { get; set; }
        public required StatsFile Stats { get; set; }
        public EnergyFile Energy { get; set; }
        public List<SkillFile> Skills { get; set; } = new List<SkillFile>();
    }

    private sealed class EnemyFile : UnitFile
    {
        public required string UnitType { get; set; }
        public required int SlotIndex { get; set; }
    }

    private sealed class EnergyFile
    {
        public required int MaxEnergy { get; set; }
        public required int InitialEnergy { get; set; }
        public required int GainPerTurn { get; set; }
        public required int GainPerBasicAttack { get; set; }
    }

    private sealed class SkillFile
    {
        public required string Id { get; set; }
        public required int Cost { get; set; }
        public required string TargetType { get; set; }
        public required string Effect { get; set; }
        public required int CoefPercent { get; set; }
    }

    private sealed class StatsFile
    {
        public required int Hp { get; set; }
        public required int Atk { get; set; }
        public required int Spd { get; set; }
    }
}
