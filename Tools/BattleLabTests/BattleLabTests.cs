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
        private static string Statuses => Path.Combine(Data, "statuses.json");
        private static string Skills => Path.Combine(Data, "skills.json");
        private static string BattleFile(string name) => Path.Combine(Data, name + "-battle.json");
        /// <summary>데이터 폴더의 모든 전투. 이름은 "-battle.json" 앞부분이다.</summary>
        private static readonly string[] AllBattles = Directory.EnumerateFiles(Data, "*-battle.json")
            .Select(path => Path.GetFileName(path)[..^"-battle.json".Length]).OrderBy(name => name, StringComparer.Ordinal).ToArray();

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

        /// <summary>터미널로 한 번 부른 결과.</summary>
        private sealed class CliRun
        {
            public int Code { get; set; }
            public string Out { get; set; }
            public string Err { get; set; }
        }

        private static CliRun Run(params string[] args)
        {
            var output = new StringWriter();
            var error = new StringWriter();
            var code = LabCli.Run(args, output, error);
            return new CliRun { Code = code, Out = output.ToString(), Err = error.ToString() };
        }

        private static string AllPolicies => string.Join(",", PlayStyles.Names);

        private static GameResult Play(PlayStyle style, string battle, int seed, out BattleSimulation simulation, string config = null)
        {
            BattleSimulation made = null;
            var result = GameRunner.Play(s => made = BattleFiles.Load(config ?? Config, Statuses, Skills, battle, s), style, seed, 100000);
            simulation = made;
            return result;
        }

        /// <summary>터미널의 방식 이름 그대로 한 판. 방식이 바꾸는 자동전투 정책까지 쓴다.</summary>
        private static GameResult Play(string policy, string battle, int seed, out BattleSimulation simulation)
        {
            Assert.That(PlayStyles.TryGet(policy, out var choice), policy);
            var create = Experiment.Create(s => BattleFiles.LoadSetup(Config, Statuses, Skills, battle, s), choice);
            BattleSimulation made = null;
            var result = GameRunner.Play(s => made = create(s), choice.Create(), seed, 100000);
            simulation = made;
            return result;
        }

        private static IEnumerable<ActionChosenPayload> PlayerActions(BattleSimulation battle) =>
            battle.State.Events.Where(e => e.Type == EventType.ActionChosen && e.ActorId == 0).Select(e => (ActionChosenPayload)e.Payload);

        [TestCase("boss", 8, 489)]
        [TestCase("damage", 11, 656)]
        [TestCase("target", 6, 707)]
        public void Auto_EndsLikeTheBattleCli(string battle, int rounds, int hp)
        {
            var result = Play(new AutoStyle(), BattleFile(battle), 918273, out var simulation);

            Assert.That(result.Outcome, Is.EqualTo(Outcome.Win));
            Assert.That(result.Rounds, Is.EqualTo(rounds));
            Assert.That(result.PlayerHp, Is.EqualTo(hp));
            Assert.That(result.Decisions, Is.Zero);
            Assert.That(PlayerActions(simulation).All(action => action.ChosenBy == Chooser.AutoBattle));
        }

        /// <summary>바로 쓰기는 자동전투가 모았다 쓰기로 바뀌기 전의 BattleCli 결과와 같다.</summary>
        [TestCase("boss", 13, 303)]
        [TestCase("damage", 12, 573)]
        [TestCase("target", 9, 549)]
        public void Immediate_EndsLikeTheAutoBattleBeforeSaving(string battle, int rounds, int hp)
        {
            var result = Experiment.Run(Options(BattleFile(battle), 1, policy: "immediate", seed: 918273)).Summaries[0].Games[0];

            Assert.That(result.Outcome, Is.EqualTo(Outcome.Win));
            Assert.That(result.Rounds, Is.EqualTo(rounds));
            Assert.That(result.PlayerHp, Is.EqualTo(hp));
        }

        /// <summary>고르는 회복 스킬이 없는 판에서 가장 비싼 스킬까지 모았다 쓰는 자동전투(highest)는 save 방식과 판마다 같은 결과다. 고른 주체만 다르다. 펫의 회복처럼 저절로 나가는 스킬은 고르지 않으므로 세지 않는다.</summary>
        [Test]
        public void Highest_WithoutHealSkills_IsTheSaveStyle()
        {
            var options = new Options { Games = 200, Config = Config, Threads = 4 };
            var healing = new List<string>();
            foreach (var name in AllBattles)
            {
                var simulation = BattleFiles.Load(Config, Statuses, Skills, BattleFile(name), 1);
                if (simulation.State.Units[0].Skills.Any(skill => skill.Def.Heals && skill.Def.Trigger == SkillTrigger.OnSelect)) healing.Add(name);
                else options.Battles.Add(BattleFile(name));
            }

            Assert.That(healing, Is.EqualTo(new[] { "skill" }));
            foreach (var policy in new[] { "highest", "save" })
            {
                PlayStyles.TryGet(policy, out var choice);
                options.Policies.Add(choice);
            }

            var report = Experiment.Run(options);
            foreach (var comparison in report.Comparisons)
            {
                Assert.That(comparison.A.Finished + comparison.B.Finished, Is.EqualTo(400), comparison.A.Battle);
                var same = comparison.A.Games.Zip(comparison.B.Games, (a, b) =>
                    a.Outcome == b.Outcome && a.Rounds == b.Rounds && a.PlayerHp == b.PlayerHp && a.EnemyHpLeft == b.EnemyHpLeft);
                Assert.That(same.All(equal => equal), comparison.A.Battle);
            }
        }

        [Test]
        public void Heals_CountThePlayersHealSkills()
        {
            var total = 0;
            for (var seed = 1; seed <= 100; seed++)
            {
                var result = Play(new AutoStyle(), BattleFile("skill"), seed, out var simulation);
                var player = simulation.State.Units[0];
                var heals = PlayerActions(simulation).Count(action => action.SkillInstanceId != null &&
                    player.Skills.Single(skill => skill.InstanceId == action.SkillInstanceId).Def.Id == "skill_heal");
                Assert.That(result.Heals, Is.EqualTo(heals), "seed " + seed);
                total += heals;
            }

            Assert.That(total, Is.GreaterThan(0));
            Assert.That(Play(new AutoStyle(), BattleFile("boss"), 918273, out _).Heals, Is.Zero);
        }

        [Test]
        public void Output_IsTheSameForAnyThreadCount()
        {
            foreach (var format in LabCli.Formats.Keys)
            {
                var args = AllBattles.SelectMany(name => new[] { "--battle", BattleFile(name) })
                    .Concat(new[] { "--config", Config, "--games", "300", "--seed", "-40", "--policy", AllPolicies, "--format", format }).ToArray();
                var one = Run(args.Concat(new[] { "--threads", "1" }).ToArray());
                var many = Run(args.Concat(new[] { "--threads", "8" }).ToArray());

                Assert.That(one.Code, Is.Zero, one.Err);
                Assert.That(many.Out, Is.EqualTo(one.Out), format);
                var runs = AllBattles.Length * PlayStyles.Names.Count;
                Assert.That(one.Err, Does.StartWith("speed: " + runs * 300 + " games in "));
                if (format == "csv")
                {
                    var seeds = one.Out.Split('\n').Skip(1).Where(line => line.Length > 0).Select(line => int.Parse(line.Split(',')[2])).ToList();
                    var expected = Enumerable.Range(0, runs).SelectMany(_ => Enumerable.Range(-40, 300)).ToList();
                    Assert.That(seeds, Is.EqualTo(expected));
                }
            }
        }

        [Test]
        public void Save_WaitsForTheMostExpensiveSkill()
        {
            foreach (var name in AllBattles)
            {
                var result = Play("save", BattleFile(name), 7, out var simulation);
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
        public void Random_DrawsDependOnTheSeed()
        {
            var battle = JsonNode.Parse(File.ReadAllText(BattleFile("target")));
            battle["player"]["initialEnergy"] = (int)battle["player"]["stats"]["energyMax"];
            var full = Path.Combine(_tmp, "full-energy.json");
            File.WriteAllText(full, battle.ToJsonString());

            var simulation = BattleFiles.Load(Config, Statuses, Skills, full, 1);
            var player = simulation.State.Units[0];
            Assert.That(player.Skills.Count(player.CanUse), Is.EqualTo(3));

            string Draws(int seed)
            {
                var style = new RandomStyle();
                style.Begin(seed);
                return string.Concat(Enumerable.Range(0, 40).Select(_ => style.Decide(player).Skill?.InstanceId.ToString() ?? "b"));
            }

            Assert.That(Draws(5), Is.EqualTo(Draws(5)));
            Assert.That(Draws(6), Is.Not.EqualTo(Draws(5)));
            Assert.That(Draws(7), Is.Not.EqualTo(Draws(5)));
        }

        [Test]
        public void Policies_DoNotDependOnSkillIds()
        {
            var battle = JsonNode.Parse(File.ReadAllText(BattleFile("boss")));
            var index = 0;
            var skills = JsonNode.Parse(File.ReadAllText(Skills));
            foreach (var skill in battle["player"]["skills"].AsArray())
            {
                var definition = skills.AsArray().Single(def => (string)def["id"] == (string)skill["id"]);
                skill["id"] = "renamed_" + index++;
                definition["id"] = (string)skill["id"];
            }

            var renamedSkills = Path.Combine(_tmp, "skills.json");
            File.WriteAllText(renamedSkills, skills.ToJsonString());
            var renamed = Path.Combine(_tmp, "boss-battle.json");
            File.WriteAllText(renamed, battle.ToJsonString());

            foreach (var policy in PlayStyles.Names)
            {
                var original = Run("--battle", BattleFile("boss"), "--games", "50", "--policy", policy, "--format", "csv");
                var other = Run("--battle", renamed, "--config", Config, "--skills", renamedSkills, "--games", "50", "--policy", policy, "--format", "csv");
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

            var died = Experiment.Run(Options(five, 100, policy: "immediate"));
            Assert.That(died.Summaries[0].PlayerDied, Is.EqualTo(100 - died.Summaries[0].Wins - died.Summaries[0].RoundLimit));
            Assert.That(died.Summaries[0].PlayerDied, Is.GreaterThan(90));

            var limited = Experiment.Run(Options(BattleFile("boss"), 100, short2));
            Assert.That(limited.Summaries[0].RoundLimit, Is.EqualTo(100));
            Assert.That(limited.Summaries[0].Games.All(game => game.Rounds == 2 && game.Reason == EndReason.RoundLimit));
            Assert.That(limited.Summaries[0].WinHpMean, Is.Null);
        }

        private static Options Options(string battle, int games, string config = null, string policy = "auto", int seed = 1)
        {
            var options = new Options { Games = games, Config = config ?? Config, Threads = 4, Seed = seed };
            options.Battles.Add(battle);
            PlayStyles.TryGet(policy, out var choice);
            options.Policies.Add(choice);
            return options;
        }

        [Test]
        public void StepLimit_AllowsExactlyThatManySteps()
        {
            var battle = BattleFiles.Load(Config, Statuses, Skills, BattleFile("boss"), 1);
            battle.SetAutoBattle(true);
            var steps = 0;
            do steps++;
            while (battle.Step() != StepResult.Ended);

            GameResult Limited(string policy, int limit)
            {
                PlayStyles.TryGet(policy, out var choice);
                var create = Experiment.Create(seed => BattleFiles.LoadSetup(Config, Statuses, Skills, BattleFile("boss"), seed), choice);
                return GameRunner.Play(create, choice.Create(), 1, limit);
            }

            Assert.That(Limited("auto", steps).Outcome, Is.EqualTo(Outcome.Win));
            Assert.That(Limited("auto", steps - 1).Outcome, Is.EqualTo(Outcome.Unfinished));

            // 수동 방식은 유닛 턴마다 Step 하나에, 플레이어 턴마다 행동을 넣은 뒤의 Step 하나가 더 든다.
            // 자동전투에 맡긴 턴의 Step 도 그 하나로 센다.
            var full = Play("save", BattleFile("boss"), 1, out var played);
            var turns = played.State.Events.Count(e => e.Type == EventType.TurnStarted);
            var leftToAuto = PlayerActions(played).Count(action => action.ChosenBy == Chooser.AutoBattle);
            Assert.That(leftToAuto, Is.GreaterThan(0));
            Assert.That(full.Decisions, Is.EqualTo(played.State.Events.Count(e => e.Type == EventType.TurnStarted && e.ActorId == 0)));
            Assert.That(Limited("save", turns + full.Decisions).Outcome, Is.EqualTo(Outcome.Win));
            Assert.That(Limited("save", turns + full.Decisions - 1).Outcome, Is.EqualTo(Outcome.Unfinished));
        }

        [Test]
        public void EnemyHpLeft_DoesNotOverflow()
        {
            var battle = JsonNode.Parse(File.ReadAllText(BattleFile("sample")));
            foreach (var enemy in battle["enemies"].AsArray()) enemy["stats"]["hp"] = int.MaxValue;
            var huge = Path.Combine(_tmp, "huge.json");
            File.WriteAllText(huge, battle.ToJsonString());

            var result = GameRunner.Play(seed => BattleFiles.Load(Config, Statuses, Skills, huge, seed), new AutoStyle(), 1, 1);
            Assert.That(result.Outcome, Is.EqualTo(Outcome.Unfinished));
            Assert.That(result.EnemyHpLeft, Is.GreaterThan(2L * int.MaxValue));
        }

        [Test]
        public void BattlesWithTheSameName_AreRefused()
        {
            var copy = Path.Combine(_tmp, "boss-battle.json");
            File.Copy(BattleFile("boss"), copy);
            AssertFails(Run("--battle", BattleFile("boss"), "--battle", copy, "--policy", "auto,save"), "--battle has two files named boss-battle");
        }

        [Test]
        public void StepLimit_StopsAGameAsUnfinished()
        {
            var run = Run("--battle", BattleFile("boss"), "--games", "20", "--step-limit", "3", "--format", "json");
            var json = JsonNode.Parse(run.Out)["summaries"][0];

            Assert.That((int)json["unfinished"], Is.EqualTo(20));
            Assert.That((int)json["wins"], Is.Zero);
            Assert.That(json["roundsMean"], Is.Null);
            Assert.That(json["winRate"], Is.Null);
            Assert.That((int)json["finished"], Is.Zero);

            var pair = Run("--battle", BattleFile("boss"), "--games", "5", "--step-limit", "3", "--policy", "auto,save", "--format", "json");
            var comparison = JsonNode.Parse(pair.Out)["comparisons"][0];
            Assert.That((int)comparison["pairs"], Is.Zero);
            Assert.That(comparison["winRateDiff"], Is.Null);
        }

        private sealed class IllegalStyle : PlayStyle
        {
            public override Decision Decide(BattleUnit player) => Decision.Use(player.Skills.Last());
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
            // 네 칸에 0.5 씩 더하면 6판 중 한쪽만 이긴 판이 1.5 씩이다. 분산은 3/36.
            Assert.That(c.WinDiffHigh, Is.EqualTo(Summary.Z95 * Math.Sqrt(3.0 / 36)).Within(1e-12));
            Assert.That(c.WinDiffLow, Is.EqualTo(-c.WinDiffHigh).Within(1e-12));

            // 두 판 모두 같아도 구간은 0 폭이 아니다.
            var same = new Comparison(new Summary("b", "a", new[] { Game(1, true), Game(2, true) }), new Summary("b", "b", new[] { Game(1, true), Game(2, true) }));
            Assert.That(same.WinDiff, Is.Zero);
            Assert.That(same.WinDiffHigh, Is.EqualTo(Summary.Z95 * Math.Sqrt(1.0 / 16)).Within(1e-12));
            Assert.That(c.HpDiffWhenBothWin, Is.EqualTo(30));
            Assert.That(c.RoundDiffWhenBothWin, Is.EqualTo(-1));

            var better = new Comparison(a, new Summary("b", "d", new[] { Game(1, true), Game(2, true), Game(3, true), Game(4, false) }));
            Assert.That((better.OnlyA, better.OnlyB), Is.EqualTo((0, 1)));
            Assert.That(better.WinDiff, Is.EqualTo(0.25));
            Assert.That(better.WinDiffLow, Is.LessThan(0.25));
            Assert.That(better.WinDiffHigh, Is.GreaterThan(0.25));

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
        [TestCase("threads", new[] { "--threads", "0" }, "--threads must be 1 or more")]
        [TestCase("limit", new[] { "--step-limit", "x" }, "--step-limit is not an int: x")]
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
            AssertFails(Run("--battle", BattleFile("boss"), "--skills", bad), "bad.json");
        }

        /// <summary>전투 로그에 나오지 않는 값도 파일에 적힌 대로 읽는다. 적지 않으면 해제할 수 있는 상태다.</summary>
        [Test]
        public void StatusFile_IsReadAsWritten()
        {
            var path = Path.Combine(_tmp, "statuses.json");
            File.WriteAllText(path, """
                [{ "id": "a", "name": "하나", "category": "Dot", "isDebuff": false, "refreshMode": "Refresh", "tickCoefPercent": 1, "dispellable": false, "iconKey": "icon" },
                 { "id": "b", "name": "둘", "category": "Dot", "isDebuff": true, "refreshMode": "Refresh", "tickCoefPercent": 1 }]
                """);

            var statuses = StatusFiles.Load(path);

            Assert.That(statuses.Values.Select(s => $"{s.Name} {s.IsDebuff} {s.Dispellable} {s.IconKey ?? "-"} {s.MaxStacks}"),
                Is.EqualTo(new[] { "하나 False False icon 1", "둘 True True - 1" }));
        }

        /// <summary>판을 돌리는 중에 원본 상태 파일이 망가져도 시작할 때의 내용으로 끝까지 돈다.</summary>
        [Test]
        public void StatusFile_IsReadOnceAtTheStart()
        {
            var options = Options(BattleFile("boss"), 3);
            options.Statuses = Path.Combine(_tmp, "statuses.json");
            File.Copy(Statuses, options.Statuses);
            options.Policies.Clear();
            options.Policies.Add(new PolicyChoice("auto", () =>
            {
                File.WriteAllText(options.Statuses, "broken");
                return new AutoStyle();
            }));
            options.Threads = 1;

            Assert.That(Experiment.Run(options).Summaries.Single().Count, Is.EqualTo(3));
        }

        [Test]
        public void AWrongStatusFile_IsNamedByItsOwnPath()
        {
            var bad = Path.Combine(_tmp, "bad-statuses.json");
            File.WriteAllText(bad, "[");
            AssertFails(Run("--battle", BattleFile("boss"), "--statuses", bad), bad);
        }

        /// <summary>패시브는 모을 스킬이 아니다. 능동 스킬이 없으면 언제나 일반 공격을 고른다.</summary>
        [Test]
        public void Save_IgnoresPassives()
        {
            var battle = JsonNode.Parse(File.ReadAllText(BattleFile("skill")));
            battle["player"]["skills"] = new JsonArray(new JsonObject { ["id"] = "passive_counter", ["source"] = "Character" });
            var passiveOnly = Path.Combine(_tmp, "passive-only.json");
            File.WriteAllText(passiveOnly, battle.ToJsonString());

            var result = Play("save", passiveOnly, 1, out var simulation);

            Assert.That(result.Outcome, Is.EqualTo(Outcome.Win).Or.EqualTo(Outcome.Lose), result.Error);
            Assert.That(PlayerActions(simulation).All(action => action.ChosenBy == Chooser.Manual && action.Action == ActionType.BasicAttack));
        }

        [Test]
        public void ALaterBrokenBattleFile_StopsBeforeAnyGame()
        {
            var bad = Path.Combine(_tmp, "bad.json");
            File.WriteAllText(bad, "{\"battleId\":");
            var options = Options(BattleFile("boss"), 1000000);
            options.Battles.Add(bad);

            var watch = System.Diagnostics.Stopwatch.StartNew();
            var error = Assert.Throws<ArgumentException>(() => Experiment.Run(options));
            Assert.That(error.Message, Does.StartWith(bad));
            Assert.That(watch.Elapsed.TotalSeconds, Is.LessThan(10));
        }

        private static void AssertFails(CliRun run, string message)
        {
            Assert.That(run.Code, Is.EqualTo(1));
            Assert.That(run.Out, Is.Empty);
            Assert.That(run.Err.TrimEnd('\n').Split('\n'), Has.Length.EqualTo(1));
            Assert.That(run.Err, Does.Contain(message));
        }
    }
}
