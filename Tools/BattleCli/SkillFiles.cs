using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using DungeonGO2.Battle;

/// <summary>스킬 정의 파일의 모양과 SkillDef 로 옮기는 방법. 잘못된 값은 스킬과 효과의 자리를 댄 ArgumentException 이다.</summary>
internal static class SkillFiles
{
    public static Dictionary<string, SkillDef> Load(string path)
    {
        var skills = new Dictionary<string, SkillDef>();
        foreach (var file in BattleFiles.Read<List<SkillFile>>(path))
        {
            if (file == null) throw new ArgumentException("skills has a null value");
            var skill = Named("skill " + file.Id, () => ToSkill(file));
            if (!skills.TryAdd(skill.Id, skill)) throw new ArgumentException("skill " + skill.Id + " is defined twice");
        }

        return skills;
    }

    private static SkillDef ToSkill(SkillFile skill)
    {
        if (skill.Effects == null) throw new ArgumentException("effects is null");
        if (skill.CooldownTurns != 0) throw new ArgumentException("cooldownTurns is not supported, it must be 0");

        var def = new SkillDef(skill.Id, BattleFiles.Named<SkillTrigger>("trigger", skill.Trigger), BattleFiles.Named<TargetType>("targetType", skill.TargetType),
            skill.Effects.Select((effect, i) => Named("effects[" + i + "]", () => ToEffect(effect))).ToList(),
            skill.Cost, skill.TriggerParam, skill.Chance, skill.MaxTriggersPerTurn, skill.Name, skill.VfxKey, ToLevels(skill.LevelTable));
        if (def.Kind != BattleFiles.Named<SkillKind>("kind", skill.Kind)) throw new ArgumentException("kind of " + def.Trigger + " must be " + def.Kind);
        return def;
    }

    private static EffectDef ToEffect(EffectFile effect)
    {
        if (effect == null) throw new ArgumentException("the effect is null");

        var type = BattleFiles.Named<EffectType>("type", effect.Type);
        var targetType = effect.TargetType == null ? (TargetType?)null : BattleFiles.Named<TargetType>("targetType", effect.TargetType);
        var left = effect.Given();
        // 읽은 값은 left 에서 빼고, 남은 것이 있으면 그 종류가 쓰지 않는 값이다.
        T Take<T>(string name, T value)
        {
            left.Remove(name);
            return value;
        }

        TValue Need<TValue>(string name, TValue? value) where TValue : struct => Take(name, value) ?? throw new ArgumentException(type + " needs " + name);

        EffectDef def;
        switch (type)
        {
            case EffectType.Damage:
                var options = Take("damageOptions", effect.DamageOptions) ?? new DamageOptionsFile();
                def = new DamageEffect(Need("coefPercent", effect.CoefPercent), Take("hits", effect.Hits) ?? 1,
                    Take("damageKind", effect.DamageKind) == null ? DamageKind.Skill : BattleFiles.Named<DamageKind>("damageKind", effect.DamageKind),
                    options.Unavoidable, options.IgnoreDefensePercent, options.PiercesShield, targetType);
                break;
            case EffectType.Heal:
                def = new HealEffect(Take("coefPercent", effect.CoefPercent), Take("maxHpPercent", effect.MaxHpPercent), targetType);
                break;
            case EffectType.Shield:
                NoDuration(type, Take("durationTurns", effect.DurationTurns));
                def = new ShieldEffect(Take("coefPercent", effect.CoefPercent), Take("maxHpPercent", effect.MaxHpPercent), targetType);
                break;
            case EffectType.ApplyStatus:
                def = new ApplyStatusEffect(Take("statusId", effect.StatusId), Take("chance", effect.Chance) ?? 100, Take("stacks", effect.Stacks) ?? 1,
                    Take("durationTurns", effect.DurationTurns), targetType);
                break;
            case EffectType.StatMod:
                NoDuration(type, Take("durationTurns", effect.DurationTurns));
                var modifier = Take("statModifier", effect.StatModifier) ?? throw new ArgumentException(type + " needs statModifier");
                def = new StatModEffect(BattleFiles.Named<StatType>("modifier stat", modifier.Stat), BattleFiles.Named<ModifierKind>("modifier kind", modifier.Kind),
                    modifier.Value, Take("maxStacks", effect.MaxStacks) ?? 1, targetType);
                break;
            case EffectType.EnergyMod:
                def = new EnergyEffect(Need("energyAmount", effect.EnergyAmount), targetType);
                break;
            default:
                throw new ArgumentException(type + " is not supported yet");
        }

        if (left.Count > 0) throw new ArgumentException(type + " does not use " + string.Join(", ", left));
        return def;
    }

    private static void NoDuration(EffectType type, int? durationTurns)
    {
        if (durationTurns != null) throw new ArgumentException("durationTurns of " + type + " is not supported yet, it must be null");
    }

    private static Dictionary<int, SkillLevel> ToLevels(Dictionary<int, LevelFile> levels)
    {
        return levels?.ToDictionary(level => level.Key,
            level => level.Value == null ? null : new SkillLevel(level.Value.CoefPercent, level.Value.MaxHpPercent, level.Value.Chance));
    }

    /// <summary>안에서 난 오류의 앞에 자리를 붙인다.</summary>
    private static T Named<T>(string place, Func<T> read)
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

    private sealed class SkillFile
    {
        public required string Id { get; set; }
        public required string Name { get; set; }
        public required string Kind { get; set; }
        public required string Trigger { get; set; }
        public int? TriggerParam { get; set; }
        public required int Cost { get; set; }
        public required string TargetType { get; set; }
        public required List<EffectFile> Effects { get; set; }
        public int Chance { get; set; } = 100;
        public int MaxTriggersPerTurn { get; set; } = 1;
        public int CooldownTurns { get; set; }
        public Dictionary<int, LevelFile> LevelTable { get; set; }
        public string VfxKey { get; set; }
    }

    /// <summary>종류마다 쓰는 값이 다르다. 적지 않은 값은 null 이다.</summary>
    private sealed class EffectFile
    {
        public required string Type { get; set; }
        public string TargetType { get; set; }
        public StatNumber? CoefPercent { get; set; }
        public StatNumber? MaxHpPercent { get; set; }
        public int? Hits { get; set; }
        public string DamageKind { get; set; }
        public DamageOptionsFile DamageOptions { get; set; }
        public string StatusId { get; set; }
        public int? Chance { get; set; }
        public int? Stacks { get; set; }
        public ModifierFile StatModifier { get; set; }
        public int? MaxStacks { get; set; }
        public int? DurationTurns { get; set; }
        public int? EnergyAmount { get; set; }

        /// <summary>적은 값의 이름. 모든 종류가 쓰는 둘은 뺀다.</summary>
        public HashSet<string> Given()
        {
            return typeof(EffectFile).GetProperties()
                .Where(field => field.Name != nameof(Type) && field.Name != nameof(TargetType) && field.GetValue(this) != null)
                .Select(field => JsonNamingPolicy.CamelCase.ConvertName(field.Name))
                .ToHashSet();
        }
    }

    private sealed class DamageOptionsFile
    {
        public bool Unavoidable { get; set; }
        public StatNumber IgnoreDefensePercent { get; set; }
        public bool PiercesShield { get; set; }
    }

    private sealed class ModifierFile
    {
        public required string Stat { get; set; }
        public required string Kind { get; set; }
        public required StatNumber Value { get; set; }
    }

    private sealed class LevelFile
    {
        public StatNumber? CoefPercent { get; set; }
        public StatNumber? MaxHpPercent { get; set; }
        public int? Chance { get; set; }
    }
}
