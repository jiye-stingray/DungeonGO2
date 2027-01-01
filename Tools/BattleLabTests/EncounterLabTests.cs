using System.IO;
using System.Linq;
using DungeonGO2.Battle.Monsters;
using DungeonGO2.BattleLab;
using NUnit.Framework;

namespace DungeonGO2.BattleLabTests
{
    /// <summary>BattleLab 의 구성 방식(--encounters). 데이터는 BattleLab 출력 폴더에 복사된 것을 읽는다.</summary>
    public class EncounterLabTests
    {
        private static (int Code, string Out, string Err) Cli(params string[] args)
        {
            var output = new StringWriter();
            var error = new StringWriter();
            var code = LabCli.Run(args, output, error);
            return (code, output.ToString(), error.ToString());
        }

        private static EncounterReport Small(int threads = 4, bool relics = false, int startHp = 100) =>
            EncounterLab.Run(new EncounterOptions { Games = 3, Threads = threads, Relics = relics, StartHpPercent = startHp }, () => new AutoStyle());

        [Test]
        public void EveryDepthOfTheTable_HasRows()
        {
            var report = Small();

            CollectionAssert.AreEqual(Enumerable.Range(0, 15), report.Rows.Select(row => row.Depth).Distinct());
            Assert.IsTrue(report.Rows.All(row => row.Games == 3 && row.Finished == 3), report.Rows.FirstOrDefault(row => row.Errors > 0)?.FirstError);
            Assert.AreEqual("enc_slime_king", report.Rows.Single(row => row.Node == EncounterNode.Boss).Encounter);
            // 엘리트 구성은 특성 없음과 특성 넷으로 다섯 줄이다.
            Assert.AreEqual(5, report.Rows.Count(row => row.Depth == 4 && row.Node == EncounterNode.Elite));
            CollectionAssert.IsEmpty(report.RelicRows);
        }

        [Test]
        public void Report_DoesNotDependOnThreads()
        {
            Assert.AreEqual(EncounterCli.WriteCsv(Small(1, true)), EncounterCli.WriteCsv(Small(8, true)));
        }

        [Test]
        public void Relics_RunEveryRelicOnRowsWithoutATrait()
        {
            var report = Small(relics: true);
            var plain = report.Rows.Count(row => row.Trait == null);

            Assert.AreEqual(6 * plain, report.RelicRows.Count);
            Assert.AreEqual(6, report.RelicRows.Select(row => row.Relic).Distinct().Count());
            StringAssert.Contains("relic_glass_sword", EncounterCli.WriteTable(report));
        }

        [Test]
        public void LowStartHp_CountsLossFromTheStart()
        {
            var report = Small(startHp: 30);

            Assert.IsTrue(report.Rows.All(row => row.HpLostPercent <= 30.0 + 1e-9));
            Assert.IsTrue(report.Rows.All(row => row.HpLostPercent.HasValue));
            Assert.AreEqual(300, EncounterLab.StartHp(1000, 30));
            Assert.AreEqual(1, EncounterLab.StartHp(2, 1));
        }

        private static EncounterRow Row(int depth, EncounterNode node, int wins, double hpLost, string relic = null) =>
            new EncounterRow { Depth = depth, Node = node, Games = 100, Finished = 100, Wins = wins, HpLostPercent = hpLost, Relic = relic };

        [Test]
        public void Gaps_AreMarkedWithinTheSameDepthAndNode()
        {
            var rows = new[]
            {
                Row(1, EncounterNode.Battle, 100, 5), Row(1, EncounterNode.Battle, 75, 5),
                Row(1, EncounterNode.Elite, 50, 5),
                Row(2, EncounterNode.Battle, 100, 5), Row(2, EncounterNode.Battle, 100, 30),
                Row(3, EncounterNode.Battle, 100, 5), Row(3, EncounterNode.Battle, 85, 20)
            };

            EncounterLab.MarkGaps(rows, 20);

            CollectionAssert.AreEqual(new[] { true, true, false, true, true, false, false }, rows.Select(row => row.Gap));
        }

        /// <summary>유물 줄도 같은 유물끼리 차이를 본다. 유물 없는 줄과는 섞지 않는다.</summary>
        [Test]
        public void RelicRows_AreComparedWithinTheSameRelic()
        {
            var rows = new[]
            {
                Row(8, EncounterNode.Battle, 100, 5, "relic_ember_jar"), Row(8, EncounterNode.Battle, 100, 40, "relic_ember_jar"),
                Row(8, EncounterNode.Battle, 100, 5), Row(8, EncounterNode.Battle, 100, 20, "relic_red_fang"), Row(8, EncounterNode.Battle, 100, 21)
            };

            EncounterLab.MarkGaps(rows, 20);

            CollectionAssert.AreEqual(new[] { true, true, false, false, false }, rows.Select(row => row.Gap));
        }

        /// <summary>승패가 난 판이 없는 줄은 차이 비교와 유물 평균에서 빠진다. 남은 줄이 하나면 차이가 없다.</summary>
        [Test]
        public void RowsWithoutFinishedGames_AreLeftOutOfComparisons()
        {
            var empty = new EncounterRow { Depth = 2, Node = EncounterNode.Battle, Games = 10 };
            var rows = new[] { Row(2, EncounterNode.Battle, 100, 5), empty };

            EncounterLab.MarkGaps(rows, 20);

            Assert.IsNull(empty.WinPercent);
            Assert.IsFalse(rows[0].Gap);
            var report = new EncounterReport(new EncounterOptions(), rows, new[] { new EncounterRow { Depth = 2, Node = EncounterNode.Battle, Relic = "relic_red_fang", Games = 10 } });
            var lines = EncounterLab.RelicLines(report);
            Assert.AreEqual(100.0, lines[0].WinPercent);
            Assert.IsNull(lines[1].WinPercent);
            Assert.IsNull(lines[1].WinDiff);
        }

        /// <summary>유물 없음 쪽이 값이 없으면 유물의 차이도 값이 없다. 자기 자신과 비교해 0 으로 만들지 않는다.</summary>
        [Test]
        public void RelicDiff_IsMissingWhenTheBaselineIsMissing()
        {
            var baseline = new EncounterRow { Depth = 2, Node = EncounterNode.Battle, Games = 10 };
            var report = new EncounterReport(new EncounterOptions(), new[] { baseline }, new[] { Row(2, EncounterNode.Battle, 50, 10, "relic_glass_sword") });

            var glass = EncounterLab.RelicLines(report)[1];

            Assert.AreEqual(50.0, glass.WinPercent);
            Assert.IsNull(glass.WinDiff);
            Assert.IsNull(glass.HpLostDiff);
        }

        /// <summary>유물 없음 줄의 GAP 개수는 유물 줄과 같은 집단(특성 없는 줄)끼리 비교해 센다. 특성 줄과의 차이는 세지 않는다.</summary>
        [Test]
        public void BaselineGaps_CompareOnlyRowsWithoutATrait()
        {
            var plain = Row(4, EncounterNode.Elite, 100, 5);
            var traited = Row(4, EncounterNode.Elite, 100, 40);
            traited.Trait = "trait_tough";
            var rows = new[] { plain, traited };
            var report = new EncounterReport(new EncounterOptions { GapPoints = 20 }, rows, new EncounterRow[0]);
            EncounterLab.MarkGaps(rows, 20);

            Assert.IsTrue(plain.Gap);
            Assert.AreEqual(0, EncounterLab.RelicLines(report)[0].Gaps);
        }

        /// <summary>데이터 폴더가 잘못되면(깨진 JSON, 기사 없음) 예외로 끝나지 않고 한 줄 오류다.</summary>
        [TestCase("skills.json", "{")]
        [TestCase("characters.json", "[]")]
        public void BrokenDataFolder_IsRejectedInOneLine(string file, string text)
        {
            var folder = Directory.CreateTempSubdirectory("encounterlab-");
            try
            {
                foreach (var source in Directory.GetFiles(System.AppContext.BaseDirectory, "*.json", SearchOption.AllDirectories))
                {
                    var target = Path.Combine(folder.FullName, Path.GetRelativePath(System.AppContext.BaseDirectory, source));
                    Directory.CreateDirectory(Path.GetDirectoryName(target));
                    File.Copy(source, target);
                }

                File.WriteAllText(Path.Combine(folder.FullName, file), text);
                var (code, output, error) = Cli("--encounters", "enc_chapter_1", "--games", "1", "--data", folder.FullName);

                Assert.AreEqual(1, code);
                Assert.IsEmpty(output);
                Assert.AreEqual(1, error.Trim().Split('\n').Length, error);
            }
            finally
            {
                folder.Delete(true);
            }
        }

        /// <summary>판을 만들 수 없는 입력은 병렬 실행 전에 한 줄 오류로 거절한다.</summary>
        [Test]
        public void ChapterTooLargeForTheStats_IsRejectedCleanly()
        {
            var (code, output, error) = Cli("--encounters", "enc_chapter_1", "--games", "1", "--chapter", "35", "--threads", "1");

            Assert.AreEqual(1, code);
            Assert.IsEmpty(output);
            Assert.AreEqual(1, error.Trim().Split('\n').Length, error);
        }

        /// <summary>끝나지 않은 판은 승률의 분모에 넣지 않고 따로 센다.</summary>
        [Test]
        public void UnfinishedGames_AreLeftOutOfTheWinRate()
        {
            var report = EncounterLab.Run(new EncounterOptions { Games = 10, StepLimit = 9, Threads = 2 }, () => new AutoStyle());
            var row = report.Rows.First();

            Assert.Greater(row.Unfinished, 0);
            Assert.AreEqual(row.Games, row.Finished + row.Unfinished + row.Errors);
            Assert.AreEqual(row.Finished == 0 ? (double?)null : 100.0 * row.Wins / row.Finished, row.WinPercent);
            StringAssert.Contains("unfinished=", EncounterCli.WriteTable(report));
        }

        [TestCase("--start-hp", "0")]
        [TestCase("--start-hp", "101")]
        [TestCase("--relics", "some")]
        [TestCase("--gap", "-1")]
        [TestCase("--gap", "NaN")]
        [TestCase("--seed", "2147483647")]
        [TestCase("--chapter", "0")]
        [TestCase("--format", "json")]
        [TestCase("--battle", "x.json")]
        public void WrongArguments_AreRejected(string name, string value)
        {
            var (code, output, error) = Cli("--encounters", "enc_chapter_1", name, value);

            Assert.AreEqual(1, code);
            Assert.IsEmpty(output);
            Assert.AreEqual(1, error.Trim().Split('\n').Length, error);
        }

        [Test]
        public void UnknownTable_IsRejected()
        {
            var (code, _, error) = Cli("--encounters", "enc_nothing", "--games", "1");

            Assert.AreEqual(1, code);
            StringAssert.Contains("unknown encounter table: enc_nothing", error);
        }

        [Test]
        public void Cli_WritesTheTable()
        {
            var (code, output, _) = Cli("--encounters", "enc_chapter_1", "--games", "2", "--threads", "2");

            Assert.AreEqual(0, code);
            StringAssert.StartsWith("encounters table=enc_chapter_1 chapter=1 games=2", output);
            StringAssert.Contains("enc_slime_king", output);
        }
    }
}
