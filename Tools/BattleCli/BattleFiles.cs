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
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        Converters = { new JsonStringEnumConverter(null, false) }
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
            Player = ToUnit(battle.Player),
            Enemies = battle.Enemies?.Select(ToEnemy).ToList(),
            Config = new BattleConfig
            {
                MaxEnemies = config.MaxEnemies,
                MaxRounds = config.MaxRounds,
                SpeedOptions = config.SpeedOptions,
                TieBreak = config.TieBreak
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

    private static UnitSetup ToUnit(UnitFile unit)
    {
        if (unit == null) return null;

        var stats = unit.Stats;
        return new UnitSetup
        {
            SourceId = unit.SourceId,
            Stats = stats == null ? null : new StatBlock { Hp = stats.Hp, Atk = stats.Atk, Spd = stats.Spd }
        };
    }

    private static UnitSetup ToEnemy(EnemyFile enemy)
    {
        var unit = ToUnit(enemy);
        if (unit == null) return null;

        unit.UnitType = enemy.UnitType;
        unit.SlotIndex = enemy.SlotIndex;
        return unit;
    }

    private sealed class ConfigFile
    {
        public required int MaxEnemies { get; set; }
        public required int MaxRounds { get; set; }
        public required int[] SpeedOptions { get; set; }
        public required TieBreak TieBreak { get; set; }
        public required int TemporaryDamageSpreadPercent { get; set; }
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
    }

    private sealed class EnemyFile : UnitFile
    {
        public required UnitType UnitType { get; set; }
        public required int SlotIndex { get; set; }
    }

    private sealed class StatsFile
    {
        public required int Hp { get; set; }
        public required int Atk { get; set; }
        public required int Spd { get; set; }
    }
}
