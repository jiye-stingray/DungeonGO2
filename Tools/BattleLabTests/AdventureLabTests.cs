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

        [Test]
        public void UnknownRoute_IsRejectedWithOneLine()
        {
            var result = Cli("--adventure", Chapter, "--route", "greedy");
            Assert.That(result.Code, Is.EqualTo(1));
            Assert.That(result.Out, Is.Empty);
            Assert.That(result.Err, Does.Contain("greedy"));
            Assert.That(result.Err.TrimEnd().Split('\n'), Has.Length.EqualTo(1));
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
