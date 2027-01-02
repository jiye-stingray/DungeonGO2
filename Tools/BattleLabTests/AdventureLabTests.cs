using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using DungeonGO2.Adventure;
using DungeonGO2.BattleLab;
using NUnit.Framework;

namespace DungeonGO2.BattleLabTests
{
    /// <summary>BattleLab 의 모험 방식(--adventure).</summary>
    public class AdventureLabTests
    {
        private static readonly string Assets = FindAssets();
        private static string Chapter => Path.Combine(Assets, "Data", "Adventure", "chapter-1.json");

        private static string FindAssets()
        {
            for (var dir = new DirectoryInfo(TestContext.CurrentContext.TestDirectory); dir != null; dir = dir.Parent)
            {
                var assets = Path.Combine(dir.FullName, "Assets");
                if (File.Exists(Path.Combine(assets, "Data", "Adventure", "chapter-1.json"))) return assets;
            }

            throw new DirectoryNotFoundException("Assets/Data/Adventure is not above the test folder");
        }

        private static (int Code, string Out, string Err) Cli(params string[] args)
        {
            var output = new StringWriter();
            var error = new StringWriter();
            var code = LabCli.Run(args, output, error);
            return (code, output.ToString(), error.ToString());
        }

        private static AdventureReport Report(int games, params string[] routes)
        {
            var options = new AdventureOptions { Chapter = Chapter, Games = games };
            foreach (var name in routes)
            {
                Assert.That(AdventureRoutes.TryGet(name, out var route), Is.True, name);
                options.Routes.Add((name, route));
            }

            return AdventureExperiment.Run(options);
        }

        [Test]
        public void Output_IsTheSameForAnyThreadCount()
        {
            foreach (var format in new[] { "table", "json" })
            {
                var one = Cli("--adventure", Chapter, "--games", "40", "--format", format, "--threads", "1");
                var many = Cli("--adventure", Chapter, "--games", "40", "--format", format, "--threads", "8");
                Assert.That(one.Code, Is.EqualTo(0), one.Err);
                Assert.That(many.Out, Is.EqualTo(one.Out), format);
            }
        }

        [Test]
        public void EveryRoute_FinishesEveryAdventure()
        {
            var report = Report(300, AdventureRoutes.Names.ToArray());
            Assert.That(report.Summaries.Select(summary => summary.Route), Is.EqualTo(AdventureRoutes.Names));
            foreach (var summary in report.Summaries)
            {
                Assert.That(summary.Errors, Is.EqualTo(0), summary.Route + ": " + summary.FirstError);
                Assert.That(summary.Unfinished, Is.EqualTo(0), summary.Route);
                Assert.That(summary.Wins + summary.Losses, Is.EqualTo(300), summary.Route);
                Assert.That(summary.LostAt.Sum(), Is.EqualTo(summary.Losses), summary.Route);
            }
        }

        [Test]
        public void Routes_TakeTheDoorsTheyAreNamedFor()
        {
            var report = Report(200, "safe", "elite");
            var safe = report.Summaries[0].RoomKinds.Single(row => row.Kind == RoomKind.Elite);
            var elite = report.Summaries[1].RoomKinds.Single(row => row.Kind == RoomKind.Elite);
            Assert.That(safe.Shown, Is.GreaterThan(0));
            Assert.That(safe.Chosen, Is.EqualTo(0), "safe never takes an elite door while a battle door is there");
            Assert.That(elite.Shown, Is.GreaterThan(0));
            Assert.That(elite.Chosen, Is.GreaterThan(elite.Shown * 9 / 10), "elite takes most elite doors it sees");
        }

        [Test]
        public void Json_HasEveryRouteWithRoomsRelicsAndCards()
        {
            var result = Cli("--adventure", Chapter, "--games", "30", "--format", "json");
            Assert.That(result.Code, Is.EqualTo(0), result.Err);
            var json = JsonNode.Parse(result.Out);
            Assert.That(json, Is.Not.Null);
            var text = result.Out;
            foreach (var name in AdventureRoutes.Names) Assert.That(text, Does.Contain("\"" + name + "\""), name);
            Assert.That(text, Does.Contain("relic_"));
            Assert.That(text, Does.Contain("aug_"));
        }

        [Test]
        public void Table_ShowsRoomKindsAndWhereAdventuresWereLost()
        {
            var result = Cli("--adventure", Chapter, "--games", "20", "--route", "random");
            Assert.That(result.Code, Is.EqualTo(0), result.Err);
            Assert.That(result.Out, Does.Contain("lost@14"));
            Assert.That(result.Out, Does.Contain("rooms, route=random"));
            Assert.That(result.Out, Does.Contain("relics, route=random"));
            Assert.That(result.Out, Does.Contain("cards, route=random"));
            Assert.That(result.Out, Does.Contain("encounters, route=random"));
            Assert.That(result.Out, Does.Contain("rounds/battle"));
        }

        /// <summary>고른 런과 안 고른 런은 끝난 모험을 나눈다. 구성마다 진 판을 더하면 진 모험 수다. 숫자는 데이터의 밸런스와 상관없이 맞아야 한다.</summary>
        [Test]
        public void SplitRows_AddUpToTheFinishedAdventures()
        {
            var summary = Report(200, "random").Summaries.Single();
            var done = summary.Wins + summary.Losses;
            foreach (var row in summary.Relics.Concat(summary.Cards))
            {
                Assert.That(row.Runs + row.RunsNotPicked, Is.EqualTo(done), row.Id);
                Assert.That(row.RunsPassed, Is.LessThanOrEqualTo(row.RunsNotPicked), row.Id);
            }

            foreach (var row in summary.RoomKinds.Where(row => row.Kind != RoomKind.Boss))
            {
                var wins = (row.WinIfTook ?? 0) * row.RunsTook + (row.WinIfNotTook ?? 0) * (done - row.RunsTook);
                Assert.That(wins, Is.EqualTo(summary.Wins).Within(1e-6), row.Kind.ToString());
            }

            Assert.That(summary.Encounters.Sum(row => row.Lost), Is.EqualTo(summary.Losses));
            Assert.That(summary.Encounters.Sum(row => row.Fights), Is.EqualTo(summary.Runs.Sum(run => run.Fights.Count)));
            Assert.That(summary.RoundLimitLosses, Is.LessThanOrEqualTo(summary.Losses));
            Assert.That(summary.BattleRoundsMean, Is.GreaterThan(0));
            Assert.That(summary.AdventureRoundsMean, Is.GreaterThanOrEqualTo(summary.BattleRoundsMean));
        }

        /// <summary>시험에 쓰는 능동 스킬 카드: 데이터의 첫 능동 스킬 카드.</summary>
        private static readonly string Heal = CardIds("ActiveSkill")[0];

        /// <summary>--format runs 의 줄을 읽는다. 모험 하나가 한 줄이다.</summary>
        private static List<JsonObject> Runs(params string[] args)
        {
            var result = Cli(new[] { "--adventure", Chapter, "--format", "runs" }.Concat(args).ToArray());
            Assert.That(result.Code, Is.EqualTo(0), result.Err);
            return result.Out.Split('\n', System.StringSplitOptions.RemoveEmptyEntries).Select(line => JsonNode.Parse(line).AsObject()).ToList();
        }

        private static IEnumerable<string> Ids(JsonObject run, string key) => run[key].AsArray().Select(node => node.GetValue<string>());

        private static IEnumerable<string> Offered(JsonObject run) => run["offers"].AsArray().SelectMany(offer => offer.AsArray().Select(node => node.GetValue<string>()));

        [Test]
        public void RunsFormat_HasOneLinePerAdventureAndRoute()
        {
            var runs = Runs("--games", "30", "--route", "random,safe");
            Assert.That(runs, Has.Count.EqualTo(60));
            Assert.That(runs.Select(run => run["route"].GetValue<string>()).Distinct(), Is.EquivalentTo(new[] { "random", "safe" }));
            foreach (var run in runs)
            {
                Assert.That(run["outcome"].GetValue<string>(), Is.AnyOf("Win", "Lose"));
                var picked = Ids(run, "picked").ToList();
                Assert.That(run["pickDepths"].AsArray(), Has.Count.EqualTo(picked.Count));
                Assert.That(picked, Is.SubsetOf(Offered(run).ToList()));
                Assert.That(run["fights"].AsArray(), Is.Not.Empty);
                Assert.That(run["rooms"].AsArray(), Is.Not.Empty);
            }

            var one = Cli("--adventure", Chapter, "--games", "30", "--format", "runs", "--threads", "1");
            var many = Cli("--adventure", Chapter, "--games", "30", "--format", "runs", "--threads", "8");
            Assert.That(many.Out, Is.EqualTo(one.Out));
        }

        [Test]
        public void DefaultPick_IsRandom_AndTheMethodIsWritten()
        {
            var plain = Cli("--adventure", Chapter, "--games", "40", "--format", "json");
            var random = Cli("--adventure", Chapter, "--games", "40", "--format", "json", "--pick", "random");
            Assert.That(random.Code, Is.EqualTo(0), random.Err);
            Assert.That(random.Out, Is.EqualTo(plain.Out));
            Assert.That(JsonNode.Parse(plain.Out)["cards"].GetValue<string>(), Is.EqualTo("random"));
            Assert.That(Cli("--adventure", Chapter, "--games", "5").Out.Split('\n')[0], Does.EndWith(" cards=random"));

            var taken = Cli("--adventure", Chapter, "--games", "5", "--pick", "noreplace", "--take", Heal);
            Assert.That(taken.Out.Split('\n')[0], Does.EndWith(" cards=noreplace take=" + Heal));
            Assert.That(taken.Out, Does.Contain("Cards are picked by cards=noreplace take=" + Heal));
            var json = Cli("--adventure", Chapter, "--games", "5", "--format", "json", "--avoid", Heal);
            Assert.That(JsonNode.Parse(json.Out)["cards"].GetValue<string>(), Is.EqualTo("random avoid=" + Heal));
        }

        /// <summary>무작위 고르기는 칸이 차면 카드를 버린다. 아래 시험들이 빈 조건으로 통과하지 않게 그것부터 본다.</summary>
        [Test]
        public void RandomPick_SometimesReplacesAndSometimesDiscardsTheKeptCard()
        {
            var runs = Runs("--games", "200");
            Assert.That(runs.Any(run => Ids(run, "replaced").Any()), Is.True);
            Assert.That(runs.Any(run => Ids(run, "replaced").Contains(Heal)), Is.True);
            Assert.That(runs.Any(run => Offered(run).Contains(Heal) && !Ids(run, "picked").Contains(Heal)), Is.True);
        }

        /// <summary>noreplace 는 고르기도 하고(칸이 빈 동안), 칸이 차면 능동 스킬만 나온 제시를 건너뛰기도 한다.</summary>
        [Test]
        public void NoReplace_NeverDiscardsACard()
        {
            var runs = Runs("--games", "200", "--pick", "noreplace");
            Assert.That(runs.SelectMany(run => Ids(run, "replaced")), Is.Empty);
            Assert.That(runs.Any(run => Ids(run, "picked").Any()), Is.True);
            Assert.That(runs.Any(run => Ids(run, "picked").Count() < run["offers"].AsArray().Count), Is.True);
        }

        /// <summary>데이터의 카드 id. kind 가 null 이면 모두.</summary>
        private static string[] CardIds(string kind = null)
        {
            var augments = JsonNode.Parse(File.ReadAllText(Path.Combine(Assets, "Data", "Run", "augments.json")))["augments"].AsArray();
            return augments.Where(card => kind == null || card["kind"].GetValue<string>() == kind).Select(card => card["id"].GetValue<string>()).ToArray();
        }

        /// <summary>능동 스킬 카드를 모두 지키면 버릴 칸이 없다. 그래도 모든 모험이 끝나고 아무것도 버리지 않는다.</summary>
        [Test]
        public void KeepingEveryActiveCard_StillFinishesEveryAdventure()
        {
            var active = CardIds("ActiveSkill");
            var runs = Runs("--games", "100", "--keep", string.Join(",", active));
            Assert.That(runs.Select(run => run["outcome"].GetValue<string>()), Is.All.AnyOf("Win", "Lose"));
            // 서로 다른 능동 스킬 카드를 런 칸 수(둘) 이상 고른 모험이 있어야 칸이 지키는 카드로 찬 적이 있다.
            Assert.That(runs.Any(run => Ids(run, "picked").Where(active.Contains).Distinct().Count() >= 2), Is.True);
            Assert.That(runs.SelectMany(run => Ids(run, "replaced")), Is.Empty);
        }

        /// <summary>모든 카드를 피하면 제시를 모두 건너뛴다.</summary>
        [Test]
        public void AvoidingEveryCard_SkipsEveryOffer()
        {
            var runs = Runs("--games", "50", "--avoid", string.Join(",", CardIds()));
            Assert.That(runs.Select(run => run["outcome"].GetValue<string>()), Is.All.AnyOf("Win", "Lose"));
            Assert.That(runs.Any(run => run["offers"].AsArray().Count > 0), Is.True);
            Assert.That(runs.SelectMany(run => Ids(run, "picked")), Is.Empty);
        }

        /// <summary>전투가 걸음 제한으로 멈춘 모험도 그때까지 받은 코인을 적는다.</summary>
        [Test]
        public void UnfinishedAdventure_KeepsTheCoinsItHad()
        {
            var coins = JsonNode.Parse(File.ReadAllText(Chapter))["coins"]["battle"].GetValue<int>();
            Assume.That(coins, Is.GreaterThan(0));
            var runs = Runs("--games", "20", "--route", "safe", "--step-limit", "15");
            var stopped = runs.Where(run => run["outcome"].GetValue<string>() == "Unfinished" && run["fights"].AsArray().Count(fight => fight["outcome"].GetValue<string>() == "Win") > 0).ToList();
            Assert.That(stopped, Is.Not.Empty);
            Assert.That(stopped.Select(run => run["coins"].GetValue<int>()), Is.All.GreaterThan(0));
        }

        [Test]
        public void Keep_NeverDiscardsTheCard()
        {
            var runs = Runs("--games", "200", "--keep", Heal);
            Assert.That(runs.Any(run => Ids(run, "replaced").Any()), Is.True);
            Assert.That(runs.SelectMany(run => Ids(run, "replaced")), Does.Not.Contain(Heal));
        }

        /// <summary>Take 는 방식보다 앞선다. noreplace 여도 그 카드는 칸을 바꿔 받는다.</summary>
        [TestCase("random")]
        [TestCase("noreplace")]
        public void Take_PicksTheCardWheneverItIsOfferedAndKeepsIt(string style)
        {
            var runs = Runs("--games", "200", "--take", Heal, "--pick", style);
            Assert.That(runs.Any(run => Ids(run, "picked").Contains(Heal)), Is.True);
            if (style == "random") Assert.That(runs.Any(run => Ids(run, "picked").Contains(Heal) && Ids(run, "replaced").Any()), Is.True);
            foreach (var run in runs)
            {
                var offered = run["offers"].AsArray().Count(offer => offer.AsArray().Any(node => node.GetValue<string>() == Heal));
                Assert.That(Ids(run, "picked").Count(id => id == Heal), Is.EqualTo(offered));
                Assert.That(Ids(run, "replaced"), Does.Not.Contain(Heal));
            }
        }

        [Test]
        public void Avoid_NeverPicksTheCard()
        {
            var runs = Runs("--games", "200", "--avoid", Heal);
            Assert.That(runs.Any(run => Offered(run).Contains(Heal)), Is.True);
            Assert.That(runs.SelectMany(run => Ids(run, "picked")), Does.Not.Contain(Heal));
        }

        [TestCase("--pick", "greedy")]
        [TestCase("--take", "aug_no_such_card")]
        [TestCase("--keep", "aug_no_such_card")]
        [TestCase("--avoid", "aug_no_such_card")]
        public void UnknownPickOrCard_IsRejectedWithOneLine(string name, string value)
        {
            var result = Cli("--adventure", Chapter, "--games", "1", name, value);
            Assert.That(result.Code, Is.EqualTo(1));
            Assert.That(result.Out, Is.Empty);
            Assert.That(result.Err, Does.Contain(value));
            Assert.That(result.Err.TrimEnd().Split('\n'), Has.Length.EqualTo(1));
        }

        [TestCase("--take")]
        [TestCase("--keep")]
        public void TakeOrKeep_AndAvoid_TheSameCard_IsRejected(string name)
        {
            var result = Cli("--adventure", Chapter, "--games", "1", name, Heal, "--avoid", Heal);
            Assert.That(result.Code, Is.EqualTo(1));
            Assert.That(result.Err, Does.Contain(Heal));
        }

        [Test]
        public void UnknownRoute_IsRejectedWithOneLine()
        {
            var result = Cli("--adventure", Chapter, "--route", "greedy");
            Assert.That(result.Code, Is.EqualTo(1));
            Assert.That(result.Out, Is.Empty);
            Assert.That(result.Err, Does.Contain("greedy"));
            Assert.That(result.Err.TrimEnd().Split('\n'), Has.Length.EqualTo(1));
        }

        /// <summary>--challenge 는 단계마다 줄을 나누고 이름에 단계를 붙인다. 0단계 줄은 --challenge 없이 돌린 것과 같다.</summary>
        [Test]
        public void Challenge_AddsOneRowPerLevelAndLevelZeroIsTheUsualAdventure()
        {
            var plain = Cli("--adventure", Chapter, "--games", "20", "--route", "random", "--format", "json");
            var levels = Cli("--adventure", Chapter, "--games", "20", "--route", "random", "--challenge", "0,1", "--format", "json");
            Assert.That(plain.Code, Is.EqualTo(0), plain.Err);
            Assert.That(levels.Code, Is.EqualTo(0), levels.Err);
            var rows = JsonNode.Parse(levels.Out)!["routes"]!.AsArray();
            Assert.That(rows.Select(row => (string)row!["route"]!), Is.EqualTo(new[] { "random@c0", "random@c1" }));
            var usual = JsonNode.Parse(plain.Out)!["routes"]![0]!;
            var zero = rows[0]!.DeepClone();
            zero["route"] = "random";
            Assert.That(zero.ToJsonString(), Is.EqualTo(usual.ToJsonString()), "0단계 줄은 도전 없이 돌린 모험과 같다");
        }

        [Test]
        public void Challenge_OutsideTheFileOrTwice_IsRejectedWithOneLine()
        {
            var file = Path.Combine(Path.GetTempPath(), "battlelab-one-challenge.json");
            File.WriteAllText(file, "{\"levels\":[{\"level\":1,\"conditions\":[{\"kind\":\"EnemyAtkPercent\",\"value\":5}]}]}");
            foreach (var args in new[]
                     {
                         new[] { "--challenge", "2", "--challenges", file },
                         new[] { "--challenge", "1,1" },
                         new[] { "--challenge", "-1" }
                     })
            {
                var result = Cli(new[] { "--adventure", Chapter, "--games", "1" }.Concat(args).ToArray());
                Assert.That(result.Code, Is.EqualTo(1), string.Join(" ", args));
                Assert.That(result.Out, Is.Empty);
                Assert.That(result.Err.TrimEnd().Split('\n'), Has.Length.EqualTo(1), result.Err);
            }

            var ok = Cli("--adventure", Chapter, "--games", "2", "--challenge", "1", "--challenges", file);
            Assert.That(ok.Code, Is.EqualTo(0), ok.Err);
            Assert.That(ok.Out, Does.Contain("random@c1"));
        }

        [Test]
        public void MissingMonsterFolder_IsRejectedWithOneLine()
        {
            var missing = Path.Combine(Path.GetTempPath(), "no-such-monster-folder");
            var result = Cli("--adventure", Chapter, "--monsters", missing, "--games", "1");
            Assert.That(result.Code, Is.EqualTo(1));
            Assert.That(result.Out, Is.Empty);
            Assert.That(result.Err, Does.Contain("no-such-monster-folder"));
            Assert.That(result.Err.TrimEnd().Split('\n'), Has.Length.EqualTo(1));
        }
    }
}
