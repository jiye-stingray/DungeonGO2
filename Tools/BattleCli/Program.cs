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
    var config = Path.Combine(AppContext.BaseDirectory, "battle-config.json");
    var battleFile = Path.Combine(AppContext.BaseDirectory, "sample-battle.json");

    var given = new HashSet<string>();
    for (var i = 0; i < args.Length; i += 2)
    {
        var name = args[i];
        if (name != "--seed" && name != "--config" && name != "--battle" && name != "--actions") throw new ArgumentException("unknown argument: " + name);
        if (i + 1 == args.Length) throw new ArgumentException(name + " needs a value");
        if (!given.Add(name)) throw new ArgumentException(name + " is given twice");

        var value = args[i + 1];
        if (name == "--config") config = value;
        else if (name == "--battle") battleFile = value;
        else if (name == "--actions") actions = value;
        else if (int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var number)) seed = number;
        else throw new ArgumentException("--seed is not an int: " + value);
    }

    if (seed == null) throw new ArgumentException("--seed is required");

    var battle = BattleFiles.Load(config, battleFile, seed.Value);
    var inputs = actions == null ? Array.Empty<(string Name, int? SkillInstanceId)>() : ParseActions(actions, battle.State.Units[0].Skills);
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

// basic 또는 플레이어의 스킬 id 를 쉼표로 이은 글이다. 일반 공격은 SkillInstanceId 가 null 이다.
static (string Name, int? SkillInstanceId)[] ParseActions(string text, IReadOnlyList<SkillInstance> skills)
{
    var ids = new Dictionary<string, int>();
    foreach (var skill in skills)
    {
        var id = skill.Def.Id;
        if (id == "basic" || id.Contains(',') || !ids.TryAdd(id, skill.InstanceId))
        {
            throw new ArgumentException("--actions cannot name the skill: " + id);
        }
    }

    return text.Split(',').Select((name, i) =>
    {
        if (name == "basic") return (name, (int?)null);
        if (ids.TryGetValue(name, out var id)) return (name, id);
        throw new ArgumentException($"--actions: action {i + 1} is unknown: {name}");
    }).ToArray<(string Name, int? SkillInstanceId)>();
}
