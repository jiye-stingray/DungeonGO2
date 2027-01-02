using System;
using System.Collections.Generic;
using System.Linq;
using DungeonGO2.Battle;

/// <summary>상태 정의 파일의 모양과 StatusDef 로 옮기는 방법. 잘못된 값은 상태의 이름을 댄 ArgumentException 이다.</summary>
internal static class StatusFiles
{
    public static Dictionary<string, StatusDef> Load(string path) => Load(new[] { path });

    /// <summary>여러 파일의 상태를 한 표로 읽는다. 파일을 건너 같은 id 가 있어도 거절한다.</summary>
    public static Dictionary<string, StatusDef> Load(IEnumerable<string> paths)
    {
        var statuses = new Dictionary<string, StatusDef>();
        foreach (var path in paths)
        {
            foreach (var file in BattleFiles.Read<List<StatusFile>>(path))
            {
                if (file == null) throw new ArgumentException(path + ": statuses has a null value");
                var status = BattleFiles.At("status " + file.Id, () => ToStatus(file));
                if (!statuses.TryAdd(status.Id, status)) throw new ArgumentException("status " + status.Id + " is defined twice");
            }
        }

        return statuses;
    }

    private static StatusDef ToStatus(StatusFile status)
    {
        if (status.Name == null) throw new ArgumentException("name is missing");
        NotYet("failChance", status.FailChance != null);
        NotYet("thawPerTurn", status.ThawPerTurn != null);
        NotYet("healTakenPercent", status.HealTakenPercent != null);
        NotYet("targetFilter", status.TargetFilter != null);
        NotYet("a removedBy with values", status.RemovedBy != null && status.RemovedBy.Count > 0);

        return new StatusDef(status.Id, BattleFiles.Named<StatusCategory>("category", status.Category), status.IsDebuff,
            BattleFiles.Named<RefreshMode>("refreshMode", status.RefreshMode), status.MaxStacks, status.DefaultDurationTurns, status.TickCoefPercent,
            status.ControlType == null ? (ControlType?)null : BattleFiles.Named<ControlType>("controlType", status.ControlType),
            status.StatModifier?.ToChange(), status.Dispellable, status.Name, status.IconKey, status.TickStepPercent);
    }

    private static void NotYet(string field, bool given)
    {
        if (given) throw new ArgumentException(field + " is not supported yet");
    }

    private sealed class StatusFile
    {
        public required string Id { get; set; }
        public required string Name { get; set; }
        public required string Category { get; set; }
        public required bool IsDebuff { get; set; }
        public required string RefreshMode { get; set; }
        public int? MaxStacks { get; set; }
        public int? DefaultDurationTurns { get; set; }
        public StatNumber? TickCoefPercent { get; set; }
        public StatNumber? TickStepPercent { get; set; }
        public string ControlType { get; set; }
        public int? FailChance { get; set; }
        public int? ThawPerTurn { get; set; }
        public StatNumber? HealTakenPercent { get; set; }
        public StatChangeFile StatModifier { get; set; }
        public List<string> RemovedBy { get; set; }
        public string TargetFilter { get; set; }
        public bool? Dispellable { get; set; }
        public string IconKey { get; set; }
    }
}

/// <summary>상태와 StatMod 효과가 적는 보정. 출처는 전투가 정한다.</summary>
internal sealed class StatChangeFile
{
    public required string Stat { get; set; }
    public required string Kind { get; set; }
    public required StatNumber Value { get; set; }

    public StatChange ToChange()
    {
        return new StatChange(BattleFiles.Named<StatType>("modifier stat", Stat), BattleFiles.Named<ModifierKind>("modifier kind", Kind), Value);
    }
}
