using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using DungeonGO2.Battle;

try
{
    int? seed = null;
    string actions = null;
    int? statsOf = null;
    var config = Path.Combine(AppContext.BaseDirectory, "battle-config.json");
    var statusesFile = Path.Combine(AppContext.BaseDirectory, "statuses.json");
    var skillsFile = Path.Combine(AppContext.BaseDirectory, "skills.json");
    var battleFile = Path.Combine(AppContext.BaseDirectory, "sample-battle.json");

    var given = new HashSet<string>();
    for (var i = 0; i < args.Length; i += 2)
    {
        var name = args[i];
        if (!new[] { "--seed", "--config", "--statuses", "--skills", "--battle", "--actions", "--stats" }.Contains(name)) throw new ArgumentException("unknown argument: " + name);
        if (i + 1 == args.Length) throw new ArgumentException(name + " needs a value");
        if (!given.Add(name)) throw new ArgumentException(name + " is given twice");

        var value = args[i + 1];
        if (name == "--config") config = value;
        else if (name == "--statuses") statusesFile = value;
        else if (name == "--skills") skillsFile = value;
        else if (name == "--battle") battleFile = value;
        else if (name == "--actions") actions = value;
        else if (!int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var number)) throw new ArgumentException(name + " is not an int: " + value);
        else if (name == "--seed") seed = number;
        else statsOf = number;
    }

    if (seed == null) throw new ArgumentException("--seed is required");
    if (statsOf != null && actions != null) throw new ArgumentException("--stats does not run the battle, so it cannot be used with --actions");

    // --statuses 와 --skills 는 쉼표로 이은 파일 여러 개를 받는다. 그 이름의 파일이 있으면 쉼표가 들어 있어도 파일 하나다.
    static string[] Paths(string value) => File.Exists(value) ? new[] { value } : value.Split(',');
    var battle = BattleFiles.Load(config, Paths(statusesFile), Paths(skillsFile), battleFile, seed.Value);
    if (statsOf != null)
    {
        var unit = battle.State.Units.FirstOrDefault(unit => unit.UnitId == statsOf) ?? throw new ArgumentException("--stats has no unit: " + statsOf);
        Console.Out.Write(BattleLogText.WriteStats(unit));
        return 0;
    }

    var inputs = actions == null ? Array.Empty<(string Name, int[] Taps, int? SkillInstanceId)>() : ParseActions(actions, battle.State.Units[0].Skills.Where(skill => skill.Def.Kind == SkillKind.Active));
    if (inputs.Length > 0) battle.SetAutoBattle(false);

    var used = 0;
    StepResult result;
    while ((result = battle.Step()) != StepResult.Ended)
    {
        if (result != StepResult.WaitingForInput) continue;
        if (used == inputs.Length)
        {
            battle.SetAutoBattle(true);
            continue;
        }

        var input = inputs[used++];
        foreach (var unitId in input.Taps)
        {
            if (!battle.SetFocus(unitId)) throw new ArgumentException($"--actions: action {used} cannot target: {unitId}");
        }

        if (!battle.SubmitAction(input.SkillInstanceId == null ? ActionType.BasicAttack : ActionType.Skill, input.SkillInstanceId))
        {
            throw new ArgumentException($"--actions: action {used} cannot be used: {input.Name}");
        }
    }

    if (used < inputs.Length) throw new ArgumentException($"--actions: {inputs.Length - used} actions left after the battle ended");

    Console.Out.Write(BattleLogText.Write(battle.State));
    return 0;
}
catch (ArgumentException e)
{
    Console.Error.WriteLine(e.Message.ReplaceLineEndings(" "));
    return 1;
}

// basic 또는 플레이어의 능동 스킬 id 를 쉼표로 이은 글이다. 행동 뒤의 @unitId 는 행동 전에 차례로 탭할 적이다.
// 일반 공격은 SkillInstanceId 가 null 이다.
static (string Name, int[] Taps, int? SkillInstanceId)[] ParseActions(string text, IEnumerable<SkillInstance> skills)
{
    var ids = new Dictionary<string, int>();
    foreach (var skill in skills)
    {
        var id = skill.Def.Id;
        if (id == "basic" || id.Contains(',') || id.Contains('@') || !ids.TryAdd(id, skill.InstanceId))
        {
            throw new ArgumentException("--actions cannot name the skill: " + id);
        }
    }

    return text.Split(',').Select((action, i) =>
    {
        ArgumentException Unknown() => new ArgumentException($"--actions: action {i + 1} is unknown: {action}");

        var parts = action.Split('@');
        var name = parts[0];
        var taps = parts.Skip(1)
            .Select(part => int.TryParse(part, NumberStyles.None, CultureInfo.InvariantCulture, out var unitId) ? unitId : throw Unknown())
            .ToArray();
        if (name == "basic") return (name, taps, (int?)null);
        if (ids.TryGetValue(name, out var id)) return (name, taps, id);
        throw Unknown();
    }).ToArray<(string Name, int[] Taps, int? SkillInstanceId)>();
}
