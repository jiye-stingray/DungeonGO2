using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using DungeonGO2.Battle;
using DungeonGO2.BattleLab;
using NUnit.Framework;

namespace DungeonGO2.BattleLabTests
{
    public class BattleLabTests
    {
        private static readonly string Data = FindData();
        private static string Config => Path.Combine(Data, "battle-config.json");
        private static string BattleFile(string name) => Path.Combine(Data, name + "-battle.json");
        private static readonly string[] AllBattles = { "sample", "boss", "damage", "stat", "target" };

        private string _tmp;

        [SetUp]
        public void MakeTemp() => _tmp = Directory.CreateTempSubdirectory("battlelab").FullName;

        [TearDown]
        public void RemoveTemp() => Directory.Delete(_tmp, true);

        private static string FindData()
        {
            for (var dir = new DirectoryInfo(TestContext.CurrentContext.TestDirectory); dir != null; dir = dir.Parent)
            {
                var data = Path.Combine(dir.FullName, "Assets", "Data", "Battle");
                if (File.Exists(Path.Combine(data, "battle-config.json"))) return data;
            }

            throw new DirectoryNotFoundException("Assets/Data/Battle is not above the test folder");
        }

        private static (int Code, string Out, string Err) Run(params string[] args)
        {
            var output = new StringWriter();
            var error = new StringWriter();
            var code = LabCli.Run(args, output, error);
            return (code, output.ToString(), error.ToString());
        }

        private static GameResult Play(PlayStyle style, string battle, int seed, out BattleSimulation simulation, string config = null)
        {
            BattleSimulation made = null;
            var result = GameRunner.Play(s => made = BattleFiles.Load(config ?? Config, battle, s), style, seed, 100000);
            simulation = made;
            return result;
        }

        private static IEnumerable<ActionChosenPayload> PlayerActions(BattleSimulation battle) =>
            battle.State.Events.Where(e => e.Type == EventType.ActionChosen && e.ActorId == 0).Select(e => (ActionChosenPayload)e.Payload);

        [TestCase("boss", 15, 249)]
        [TestCase("damage", 13, 625)]
        [TestCase("target", 9, 549)]
        public void Auto_EndsLikeTheBattleCli(string battle, int rounds, int hp)
        {
            var result = Play(new AutoStyle(), BattleFile(battle), 918273, out var simulation);

            Assert.That(result.Outcome, Is.EqualTo(Outcome.Win));
            Assert.That(result.Rounds, Is.EqualTo(rounds));
            Assert.That(result.PlayerHp, Is.EqualTo(hp));
            Assert.That(result.Decisions, Is.Zero);
            Assert.That(PlayerActions(simulation).All(action => action.ChosenBy == Chooser.AutoBattle));
        }

        [Test]
        public void Output_IsTheSameForAnyThreadCount()
        {
            foreach (var format in new[] { "table", "csv", "json" })
            {
                var args = AllBattles.SelectMany(name => new[] { "--battle", BattleFile(name) })
                    .Concat(new[] { "--config", Config, "--games", "300", "--seed", "-40", "--policy", "auto,save,random", "--format", format }).ToArray();
                var one = Run(args.Concat(new[] { "--threads", "1" }).ToArray());
                var many = Run(args.Concat(new[] { "--threads", "8" }).ToArray());

                Assert.That(one.Code, Is.Zero, one.Err);
                Assert.That(many.Out, Is.EqualTo(one.Out), format);
                Assert.That(one.Err, Does.StartWith("speed: 4500 games in "));
            }
        }

        [Test]
        public void Save_WaitsForTheMostExpensiveSkill()
        {
            foreach (var name in AllBattles)
            {
                var result = Play(new SaveStyle(), BattleFile(name), 7, out var simulation);
                var player = simulation.State.Units[0];
                var most = player.Skills.Max(skill => skill.Def.Cost);
                var actions = PlayerActions(simulation).ToList();

                Assert.That(result.Outcome, Is.EqualTo(Outcome.Win), name);
                Assert.That(actions.Where(action => action.Action == ActionType.Skill), Is.Not.Empty, name);
                foreach (var action in actions)
                {
                    if (action.Action == ActionType.Skill)
                    {
                        Assert.That(action.EnergyBefore, Is.GreaterThanOrEqualTo(most), name);
                        Assert.That(action.ChosenBy, Is.EqualTo(Chooser.AutoBattle), name);
                    }
                    else if (action.ChosenBy == Chooser.Manual) Assert.That(action.EnergyBefore, Is.LessThan(most), name);
                }
            }
        }

        [Test]
        public void Random_UsesLegalActionsAndItsOwnNumbers()
        {
            var kinds = new HashSet<string>();
            for (var seed = 1; seed <= 50; seed++)
            {
                var result = Play(new RandomStyle(), BattleFile("target"), seed, out var simulation);
                Assert.That(result.Outcome, Is.EqualTo(Outcome.Win).Or.EqualTo(Outcome.Lose), result.Error);
                foreach (var action in PlayerActions(simulation))
                {
                    Assert.That(action.ChosenBy, Is.EqualTo(Chooser.Manual));
                    kinds.Add(action.Action + ":" + action.SkillInstanceId);
                }
            }

            // 일반 공격과 스킬 셋이 모두 나온다.
            Assert.That(kinds.Count, Is.EqualTo(4));

            var first = Run("--battle", BattleFile("target"), "--games", "40", "--policy", "random", "--format", "csv");
            var again = Run("--battle", BattleFile("target"), "--games", "40", "--policy", "random", "--format", "csv");
            var shifted = Run("--battle", BattleFile("target"), "--games", "40", "--seed", "2", "--policy", "random", "--format", "csv");
            Assert.That(again.Out, Is.EqualTo(first.Out));
            Assert.That(shifted.Out, Is.Not.EqualTo(first.Out));
        }

        [Test]
        public void Policies_DoNotDependOnSkillIds()
        {
            var battle = JsonNode.Parse(File.ReadAllText(BattleFile("boss")));
            var index = 0;
            foreach (var skill in battle["player"]["skills"].AsArray()) skill["id"] = "renamed_" + index++;
            var renamed = Path.Combine(_tmp, "boss-battle.json");
            File.WriteAllText(renamed, battle.ToJsonString());

            foreach (var policy in new[] { "auto", "save", "random" })
            {
                var original = Run("--battle", BattleFile("boss"), "--games", "50", "--policy", policy, "--format", "csv");
                var other = Run("--battle", renamed, "--config", Config, "--games", "50", "--policy", policy, "--format", "csv");
                Assert.That(other.Out, Is.EqualTo(original.Out), policy);
            }
        }

        [Test]
        public void Losses_AreCountedByReason()
        {
            var battle = JsonNode.Parse(File.ReadAllText(BattleFile("sample")));
            var slime = battle["enemies"][0];
            var enemies = new JsonArray();
            for (var slot = 0; slot < 5; slot++)
            {
                var copy = slime.DeepClone();
                copy["slotIndex"] = slot;
                enemies.Add(copy);
            }

            battle["enemies"] = enemies;
            var five = Path.Combine(_tmp, "five-slimes.json");
            File.WriteAllText(five, battle.ToJsonString());

            var config = JsonNode.Parse(File.ReadAllText(Config));
            config["maxRounds"] = 2;
            var short2 = Path.Combine(_tmp, "two-rounds.json");
            File.WriteAllText(short2, config.ToJsonString());

            var died = LabCli.Simulate(Options(five, 100));
            Assert.That(died[0].PlayerDied, Is.EqualTo(100 - died[0].Wins - died[0].RoundLimit));
            Assert.That(died[0].PlayerDied, Is.GreaterThan(90));

            var limited = LabCli.Simulate(Options(BattleFile("boss"), 100, short2));
            Assert.That(limited[0].RoundLimit, Is.EqualTo(100));
            Assert.That(limited[0].Games.All(game => game.Rounds == 2 && game.Reason == EndReason.RoundLimit));
            Assert.That(limited[0].WinHpMean, Is.Null);
        }

        private static LabCli.Options Options(string battle, int games, string config = null)
        {
            var options = new LabCli.Options { Games = games, Config = config ?? Config, Threads = 4 };
            options.Battles.Add(battle);
            options.Policies.Add("auto");
            return options;
        }

        [Test]
        public void StepLimit_StopsAGameAsUnfinished()
        {
            var run = Run("--battle", BattleFile("boss"), "--games", "20", "--step-limit", "3", "--format", "json");
            var json = JsonNode.Parse(run.Out)["summaries"][0];

            Assert.That((int)json["unfinished"], Is.EqualTo(20));
            Assert.That((int)json["wins"], Is.Zero);
            Assert.That(json["roundsMean"], Is.Null);
        }

        private sealed class IllegalStyle : PlayStyle
        {
            public override string Name => "illegal";
            public override Decision Decide(BattleUnit player, BattleState state) => Decision.Use(player.Skills.Last());
        }

        [Test]
        public void AnActionTheBattleRefuses_IsAnError()
        {
            var result = Play(new IllegalStyle(), BattleFile("boss"), 1, out _);

            Assert.That(result.Outcome, Is.EqualTo(Outcome.Error));
            Assert.That(result.Error, Does.Contain("did not accept"));
            var summary = new Summary("boss", "illegal", new[] { result });
            Assert.That(summary.Errors, Is.EqualTo(1));
            Assert.That(summary.FirstError, Is.EqualTo(result.Error));
        }

        [TestCase(50, 100, 0.4038, 0.5962)]
        [TestCase(0, 10, 0.0, 0.2775)]
        [TestCase(10, 10, 0.7225, 1.0)]
        [TestCase(970, 1000, 0.9575, 0.9789)]
        public void Wilson_MatchesKnownRanges(int wins, int count, double low, double high)
        {
            var (l, h) = Summary.Wilson(wins, count);
            Assert.That(l, Is.EqualTo(low).Within(0.00006));
            Assert.That(h, Is.EqualTo(high).Within(0.00006));
        }

        [Test]
        public void Percentile_IsAValueOfTheList()
        {
            var values = new[] { 5, 1, 4, 2, 3, 9, 8, 7, 6, 10 };
            Assert.That(Summary.Percentile(values, 10), Is.EqualTo(1));
            Assert.That(Summary.Percentile(values, 50), Is.EqualTo(5));
            Assert.That(Summary.Percentile(values, 90), Is.EqualTo(9));
            Assert.That(Summary.Percentile(new int[0], 50), Is.Null);
        }

        private static GameResult Game(int seed, bool win, int hp = 100, int rounds = 5) =>
            new GameResult { Seed = seed, Outcome = win ? Outcome.Win : Outcome.Lose, Reason = win ? EndReason.EnemiesDefeated : EndReason.PlayerDied, PlayerHp = hp, PlayerMaxHp = 200, Rounds = rounds };

        [Test]
        public void Comparison_PairsTheSameSeeds()
        {
            var a = new Summary("b", "a", new[] { Game(1, true, 100, 5), Game(2, true, 50, 6), Game(3, false), Game(4, false) });
            var b = new Summary("b", "b", new[] { Game(1, true, 130, 4), Game(2, false), Game(3, true), Game(4, false) });
            var c = new Comparison(a, b);

            Assert.That((c.BothWin, c.OnlyA, c.OnlyB, c.Neither), Is.EqualTo((1, 1, 1, 1)));
            Assert.That(c.WinDiff, Is.Zero);
            // 차이 -1, 0, 1, 0 의 표본 분산은 2/3, 표준 오차는 sqrt(2/3/4).
            Assert.That(c.WinDiffHigh, Is.EqualTo(Summary.Z95 * Math.Sqrt(2.0 / 3 / 4)).Within(1e-12));
            Assert.That(c.HpDiffWhenBothWin, Is.EqualTo(30));
            Assert.That(c.RoundDiffWhenBothWin, Is.EqualTo(-1));

            var other = new Summary("b", "c", new[] { Game(1, true), Game(2, true), Game(4, true), Game(3, true) });
            Assert.Throws<ArgumentException>(() => new Comparison(a, other));
        }

        [Test]
        public void Table_ShowsTheComparisonAgainstTheFirstPolicy()
        {
            var run = Run("--battle", BattleFile("boss"), "--battle", BattleFile("sample"), "--games", "30", "--policy", "save,auto,random");
            var lines = run.Out.Split('\n');

            Assert.That(lines[0], Is.EqualTo("games=30 seeds=1..30 config=battle-config.json"));
            Assert.That(lines.Count(line => line.StartsWith("boss-battle ") || line.StartsWith("sample-battle ")), Is.EqualTo(10));
            Assert.That(lines.Where(line => line.Contains(" save ") && (line.Contains(" auto ") || line.Contains(" random "))).Count(), Is.EqualTo(4));
        }

        [TestCase("search", "new random seed")]
        [TestCase("best", "--policy is unknown: best")]
        [TestCase("auto,auto", "--policy has auto twice")]
        public void Policy_IsChecked(string policy, string message)
        {
            var run = Run("--battle", BattleFile("boss"), "--policy", policy);
            AssertFails(run, message);
        }

        [TestCase("missing", new[] { "--games", "1" }, "--battle is required")]
        [TestCase("unknown", new[] { "--wat", "1" }, "unknown argument: --wat")]
        [TestCase("value", new[] { "--games" }, "--games needs a value")]
        [TestCase("twice", new[] { "--games", "1", "--games", "2" }, "--games is given twice")]
        [TestCase("zero", new[] { "--games", "0" }, "--games must be 1 or more")]
        [TestCase("text", new[] { "--seed", "x" }, "--seed is not an int: x")]
        [TestCase("format", new[] { "--format", "xml" }, "--format is unknown: xml")]
        public void Arguments_AreChecked(string _, string[] args, string message)
        {
            var withBattle = message == "--battle is required" ? args : new[] { "--battle", BattleFile("boss") }.Concat(args).ToArray();
            AssertFails(Run(withBattle), message);
        }

        [Test]
        public void SeedsPastTheLargestInt_AreRefused()
        {
            AssertFails(Run("--battle", BattleFile("boss"), "--seed", int.MaxValue.ToString(), "--games", "2"), "largest seed");
            Assert.That(Run("--battle", BattleFile("boss"), "--seed", int.MaxValue.ToString(), "--games", "1").Code, Is.Zero);
        }

        [Test]
        public void ABrokenBattleFile_IsAnInputError()
        {
            var bad = Path.Combine(_tmp, "bad.json");
            File.WriteAllText(bad, "{\"battleId\":");
            AssertFails(Run("--battle", bad, "--config", Config), "bad.json");
        }

        private static void AssertFails((int Code, string Out, string Err) run, string message)
        {
            Assert.That(run.Code, Is.EqualTo(1));
            Assert.That(run.Out, Is.Empty);
            Assert.That(run.Err.TrimEnd('\n').Split('\n'), Has.Length.EqualTo(1));
            Assert.That(run.Err, Does.Contain(message));
        }
    }
}
