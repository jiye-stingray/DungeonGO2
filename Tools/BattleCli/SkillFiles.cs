using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using DungeonGO2.Battle;

/// <summary>스킬 정의 파일의 모양과 SkillDef 로 옮기는 방법. 잘못된 값은 스킬과 효과의 자리를 댄 ArgumentException 이다.</summary>
internal static class SkillFiles
{
    public static Dictionary<string, SkillDef> Load(string path, IReadOnlyDictionary<string, StatusDef> statuses) => Load(new[] { path }, statuses);

    /// <summary>여러 파일의 스킬을 한 표로 읽는다. 상태는 모든 파일이 같은 표를 쓴다. 파일을 건너 같은 id 가 있어도 거절한다.</summary>
    public static Dictionary<string, SkillDef> Load(IEnumerable<string> paths, IReadOnlyDictionary<string, StatusDef> statuses)
    {
        var skills = new Dictionary<string, SkillDef>();
        foreach (var path in paths)
        {
            foreach (var file in BattleFiles.Read<List<SkillFile>>(path))
            {
                if (file == null) throw new ArgumentException(path + ": skills has a null value");
                var skill = BattleFiles.At("skill " + file.Id, () => ToSkill(file, statuses));
                if (!skills.TryAdd(skill.Id, skill)) throw new ArgumentException("skill " + skill.Id + " is defined twice");
            }
        }

        return skills;
    }

    private static SkillDef ToSkill(SkillFile skill, IReadOnlyDictionary<string, StatusDef> statuses)
    {
        if (skill.Name == null) throw new ArgumentException("name is missing");
        if (skill.Effects == null) throw new ArgumentException("effects is null");
        if (skill.CooldownTurns != 0) throw new ArgumentException("cooldownTurns is not supported, it must be 0");

        var def = new SkillDef(skill.Id, BattleFiles.Named<SkillTrigger>("trigger", skill.Trigger), BattleFiles.Named<TargetType>("targetType", skill.TargetType),
            skill.Effects.Select((effect, i) => BattleFiles.At("effects[" + i + "]", () => ToEffect(effect, statuses))).ToList(),
            skill.Cost, skill.TriggerParam, skill.Chance, skill.MaxTriggersPerTurn, skill.Name, skill.VfxKey, ToLevels(skill.LevelTable),
            skill.ConditionalDamage == null ? null : BattleFiles.At("conditionalDamage", () => ToConditional(skill.ConditionalDamage, statuses)),
            skill.TriggerAction == null ? (ActionType?)null : BattleFiles.Named<ActionType>("triggerAction", skill.TriggerAction));
        if (def.Kind != BattleFiles.Named<SkillKind>("kind", skill.Kind)) throw new ArgumentException("kind of " + def.Trigger + " must be " + def.Kind);
        return def;
    }

    private static EffectDef ToEffect(EffectFile effect, IReadOnlyDictionary<string, StatusDef> statuses)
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
                def = new DamageEffect(Need("coefPercent", effect.CoefPercent), Take("hits", effect.Hits),
                    Take("damageKind", effect.DamageKind) == null ? (DamageKind?)null : BattleFiles.Named<DamageKind>("damageKind", effect.DamageKind),
                    options.Unavoidable, options.IgnoreDefensePercent, options.PiercesShield, targetType);
                break;
            case EffectType.Heal:
                def = new HealEffect(Take("coefPercent", effect.CoefPercent), Take("maxHpPercent", effect.MaxHpPercent), targetType);
                break;
            case EffectType.Shield:
                def = new ShieldEffect(Take("coefPercent", effect.CoefPercent), Take("maxHpPercent", effect.MaxHpPercent),
                    Take("durationTurns", effect.DurationTurns), targetType);
                break;
            case EffectType.ApplyStatus:
                var statusId = Take("statusId", effect.StatusId) ?? throw new ArgumentException(type + " needs statusId");
                if (!statuses.TryGetValue(statusId, out var status)) throw new ArgumentException("statusId is unknown: " + statusId);
                def = new ApplyStatusEffect(status, Take("chance", effect.Chance), Take("stacks", effect.Stacks),
                    Take("durationTurns", effect.DurationTurns), targetType);
                break;
            case EffectType.StatMod:
                var modifier = Take("statModifier", effect.StatModifier) ?? throw new ArgumentException(type + " needs statModifier");
                def = new StatModEffect(modifier.ToChange(), Take("maxStacks", effect.MaxStacks), Take("durationTurns", effect.DurationTurns), targetType);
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

    private static ConditionalDamage ToConditional(ConditionalDamageFile conditional, IReadOnlyDictionary<string, StatusDef> statuses)
    {
        if (!statuses.TryGetValue(conditional.StatusId, out var status)) throw new ArgumentException("statusId is unknown: " + conditional.StatusId);
        return new ConditionalDamage(status, conditional.MinStacks, BattleFiles.Named<DamageKind>("damageKind", conditional.DamageKind), conditional.BonusPercent);
    }

    private static Dictionary<int, SkillLevel> ToLevels(Dictionary<int, LevelFile> levels)
    {
        return levels?.ToDictionary(level => level.Key,
            level => level.Value == null ? null : new SkillLevel(level.Value.CoefPercent, level.Value.MaxHpPercent, level.Value.Chance, level.Value.BonusPercent,
                level.Value.Effects?.ToDictionary(effect => effect.Key,
                    effect => effect.Value == null ? null : new EffectLevel(effect.Value.CoefPercent, effect.Value.MaxHpPercent, effect.Value.Hits,
                        effect.Value.Chance, effect.Value.Stacks, effect.Value.EnergyAmount))));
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
        public int? Chance { get; set; }
        public int? MaxTriggersPerTurn { get; set; }
        public int CooldownTurns { get; set; }
        public Dictionary<int, LevelFile> LevelTable { get; set; }
        public ConditionalDamageFile ConditionalDamage { get; set; }
        public string TriggerAction { get; set; }
        public string VfxKey { get; set; }
    }

    private sealed class ConditionalDamageFile
    {
        public required string StatusId { get; set; }
        public required int MinStacks { get; set; }
        public required string DamageKind { get; set; }
        public required StatNumber BonusPercent { get; set; }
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
        public StatChangeFile StatModifier { get; set; }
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

    private sealed class LevelFile
    {
        public StatNumber? CoefPercent { get; set; }
        public StatNumber? MaxHpPercent { get; set; }
        public int? Chance { get; set; }
        public StatNumber? BonusPercent { get; set; }
        /// <summary>효과 목록의 자리마다 바뀌는 값.</summary>
        public Dictionary<int, EffectLevelFile> Effects { get; set; }
    }

    private sealed class EffectLevelFile
    {
        public StatNumber? CoefPercent { get; set; }
        public StatNumber? MaxHpPercent { get; set; }
        public int? Hits { get; set; }
        public int? Chance { get; set; }
        public int? Stacks { get; set; }
        public int? EnergyAmount { get; set; }
    }
}
