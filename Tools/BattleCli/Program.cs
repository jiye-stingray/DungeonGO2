using System;
using System.Globalization;
using System.IO;
using DungeonGO2.Battle;

try
{
    int? seed = null;
    var config = Path.Combine(AppContext.BaseDirectory, "battle-config.json");
    var battleFile = Path.Combine(AppContext.BaseDirectory, "sample-battle.json");

    for (var i = 0; i < args.Length; i += 2)
    {
        var name = args[i];
        if (name != "--seed" && name != "--config" && name != "--battle") throw new ArgumentException("unknown argument: " + name);
        if (i + 1 == args.Length) throw new ArgumentException(name + " needs a value");

        var value = args[i + 1];
        if (name == "--config") config = value;
        else if (name == "--battle") battleFile = value;
        else if (int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var number)) seed = number;
        else throw new ArgumentException("--seed is not an int: " + value);
    }

    if (seed == null) throw new ArgumentException("--seed is required");

    var battle = BattleFiles.Load(config, battleFile, seed.Value);
    while (battle.Step() != StepResult.Ended) { }

    Console.Out.Write(BattleLogText.Write(battle.State));
    return 0;
}
catch (ArgumentException e)
{
    Console.Error.WriteLine(e.Message.ReplaceLineEndings(" "));
    return 1;
}
