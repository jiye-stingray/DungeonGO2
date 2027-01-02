using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using DungeonGO2.Adventure;
using DungeonGO2.Battle;
using DungeonGO2.Battle.Monsters;
using NUnit.Framework;

namespace DungeonGO2.Tests.EditMode.Adventure
{
    /// <summary>
    /// 도전 단계(기획서 11 규칙 9): 단계표 읽기, 조건 다섯의 효과, 쌓임, 단계가 열리는 규칙, 0 단계의 모험이 단계표와 상관없이 같은 것.
    /// 조건의 수치는 이 시험이 정한 단계표(<see cref="TestBook"/>)로 본다. 저장소의 challenges.json 은 단계의 종류와 순서만 본다.
    /// </summary>
    public sealed class AdventureChallengeTests
    {
        /// <summary>시험용 단계표. 수치는 저장소 데이터와 일부러 다르다. 6 단계는 회복 비율을 한 번 더 곱한다.</summary>
        private const string TestBook = @"{
  ""levels"": [
    { ""level"": 1, ""conditions"": [ { ""kind"": ""EnemyAtkPercent"", ""value"": 20 } ] },
    { ""level"": 2, ""conditions"": [ { ""kind"": ""WinHealPercent"", ""value"": 40 } ] },
    { ""level"": 3, ""conditions"": [ { ""kind"": ""FirstStageEliteTraits"" } ] },
    { ""level"": 4, ""conditions"": [ { ""kind"": ""EnemyHpPercent"", ""value"": 30 }, { ""kind"": ""EnemyAtkPercent"", ""value"": 5 } ] },
    { ""level"": 5, ""conditions"": [ { ""kind"": ""BossFromSecondPhase"" } ] },
    { ""level"": 6, ""conditions"": [ { ""kind"": ""WinHealPercent"", ""value"": 50 } ] }
  ]
}";

        private static AdventureData _data;

        private static AdventureData Data => _data ?? (_data = new AdventureFixture { Challenges = TestBook }.Read());

        private static ChallengeBook Read(string json) => ChallengeBook.Read(System.Text.Encoding.UTF8.GetBytes(json));

        private static AdventureSession New(int seed, int challenge, AdventureData data = null) => new AdventureSession(data ?? Data, AdventureFixture.Start, seed, challenge);

        // ---------------------------------------------------------------- 단계표

        [Test]
        public void Conditions_StackFromLevelOne()
        {
            var book = Data.Challenges;
            Assert.AreEqual(6, book.MaxLevel);
            Assert.IsEmpty(book.At(0).Conditions);
            Assert.IsNull(book.At(0).Enemies);
            Assert.IsEmpty(book.At(0).WinHealCuts);

            var third = book.At(3);
            CollectionAssert.AreEqual(new[] { ChallengeConditionKind.EnemyAtkPercent, ChallengeConditionKind.WinHealPercent, ChallengeConditionKind.FirstStageEliteTraits },
                third.Conditions.Select(condition => condition.Kind));
            Assert.AreEqual(20, third.Enemies.AtkPercent);
            Assert.AreEqual(0, third.Enemies.HpPercent);
            CollectionAssert.AreEqual(new[] { 40 }, third.WinHealCuts);
            Assert.IsTrue(third.FirstStageEliteTraits);
            Assert.IsFalse(third.BossFromSecondPhase);

            var top = book.At(6);
            Assert.AreEqual(25, top.Enemies.AtkPercent, "enemy percents add up");
            Assert.AreEqual(30, top.Enemies.HpPercent);
            CollectionAssert.AreEqual(new[] { 40, 50 }, top.WinHealCuts, "heal cuts stack");
            Assert.IsTrue(top.BossFromSecondPhase && top.Enemies.BossFromSecondPhase);
            Assert.AreEqual(7, top.Conditions.Count);
            Assert.Throws<ArgumentException>(() => book.At(7));
            Assert.Throws<ArgumentException>(() => book.At(-1));
        }

        [Test]
        public void OpenLevels_FollowTheHighestCleared()
        {
            var book = Data.Challenges;
            Assert.AreEqual(0, book.OpenUpTo(null), "never cleared: only normal");
            Assert.AreEqual(1, book.OpenUpTo(0), "cleared at normal: level 1 opens");
            Assert.AreEqual(4, book.OpenUpTo(3));
            Assert.AreEqual(6, book.OpenUpTo(6));
            Assert.AreEqual(6, book.OpenUpTo(9));
            Assert.Throws<ArgumentException>(() => book.OpenUpTo(-1));
        }

        [Test]
        public void ConditionTexts_ShowTheNumbersOfTheData()
        {
            var texts = Data.Challenges.At(6).Conditions.Select(condition => condition.Text).ToList();
            Assert.AreEqual("적 Atk +20%", texts[0]);
            Assert.AreEqual("전투와 스테이지 뒤의 회복이 40%", texts[1]);
            Assert.AreEqual("적 Hp +30%", texts[3]);
            Assert.AreEqual("전투와 스테이지 뒤의 회복이 절반", texts[6]);
            Assert.IsTrue(texts.All(text => !string.IsNullOrEmpty(text)));
        }

        [TestCase(@"{ ""levels"": [] }", "1 or more levels")]
        [TestCase(@"{ ""levels"": [ { ""level"": 2, ""conditions"": [ { ""kind"": ""FirstStageEliteTraits"" } ] } ] }", "level must be 1")]
        [TestCase(@"{ ""levels"": [ { ""level"": 1, ""conditions"": [] } ] }", "1 or more conditions")]
        [TestCase(@"{ ""levels"": [ { ""level"": 1, ""conditions"": [ { ""kind"": ""Faster"" } ] } ] }", "unknown: Faster")]
        [TestCase(@"{ ""levels"": [ { ""level"": 1, ""conditions"": [ { ""kind"": ""EnemyAtkPercent"" } ] } ] }", "value is required")]
        [TestCase(@"{ ""levels"": [ { ""level"": 1, ""conditions"": [ { ""kind"": ""EnemyAtkPercent"", ""value"": 0 } ] } ] }", "out of range")]
        [TestCase(@"{ ""levels"": [ { ""level"": 1, ""conditions"": [ { ""kind"": ""WinHealPercent"", ""value"": 101 } ] } ] }", "out of range")]
        [TestCase(@"{ ""levels"": [ { ""level"": 1, ""conditions"": [ { ""kind"": ""BossFromSecondPhase"", ""value"": 1 } ] } ] }", "has no value")]
        [TestCase(@"{ ""levels"": [ { ""level"": 1, ""conditions"": [ { ""kind"": ""EnemyAtkPercent"", ""value"": ""10"" } ] } ] }", "must be a number")]
        [TestCase(@"{ ""levels"": [ { ""level"": 1, ""name"": ""x"", ""conditions"": [ { ""kind"": ""FirstStageEliteTraits"" } ] } ] }", "unknown key: name")]
        [TestCase(@"{ ""levels"": [], ""max"": 5 }", "unknown key: max")]
        public void BadChallengeFiles_AreRejected(string json, string message)
        {
            var error = Assert.Throws<ArgumentException>(() => Read(json));
            StringAssert.Contains(message, error.Message);
        }

        [Test]
        public void AdventureData_NeedsTheChallengeFile()
        {
            var files = new AdventureFixture().Files();
            files.Challenges = null;
            StringAssert.Contains("challenges is null", Assert.Throws<ArgumentException>(() => AdventureData.Read(files)).Message);
        }

        /// <summary>저장소의 단계표: 다섯 단계가 기획서 11 규칙 9 의 순서대로 조건을 더한다. 3단계는 적 Hp, 5단계는 적 Atk 를 함께 더한다. 수치는 보지 않는다.</summary>
        [Test]
        public void RepositoryBook_HasTheFiveLevelsInOrder()
        {
            var book = AdventureFixture.Data.Challenges;
            var expected = new[]
            {
                new[] { ChallengeConditionKind.EnemyAtkPercent },
                new[] { ChallengeConditionKind.WinHealPercent },
                new[] { ChallengeConditionKind.FirstStageEliteTraits, ChallengeConditionKind.EnemyHpPercent },
                new[] { ChallengeConditionKind.EnemyHpPercent },
                new[] { ChallengeConditionKind.BossFromSecondPhase, ChallengeConditionKind.EnemyAtkPercent }
            };
            Assert.AreEqual(expected.Length, book.Added.Count);
            for (var i = 0; i < expected.Length; i++) CollectionAssert.AreEqual(expected[i], book.Added[i].Select(condition => condition.Kind), "level " + (i + 1));
        }

        // ---------------------------------------------------------------- 정하기

        [Test]
        public void Challenge_IsFixedAtTheStartAndKeptThroughTheAdventure()
        {
            var session = New(21, 4);
            Assert.AreEqual(4, session.State.Challenge);
            Assert.AreEqual(4, session.Challenge.Level);
            AdventurePilot.Play(session, AdventurePilot.RandomChoice(21), AdventurePilot.FakeWin(), s =>
            {
                Assert.AreEqual(4, s.State.Challenge);
                Assert.AreEqual(4, AdventureSession.Restore(Data, s.State).Challenge.Level);
            });
        }

        [Test]
        public void ChallengeOutsideTheBook_IsRejected()
        {
            Assert.Throws<ArgumentException>(() => New(1, 7));
            Assert.Throws<ArgumentException>(() => New(1, -1));
            // 단계가 더 적은 데이터로는 그 단계의 모험을 잇지 못한다.
            var state = New(1, 6).State;
            var fewer = new AdventureFixture().Read();
            Assert.Throws<ArgumentException>(() => AdventureSession.Restore(fewer, state));
        }

        // ---------------------------------------------------------------- 조건 다섯

        /// <summary>같은 시드·같은 선택이면 첫 방의 적이 같고, 단계의 비율만큼 Hp·Atk 가 다르다. 나머지 스탯은 같다.</summary>
        [TestCase(1, 0, 20)]
        [TestCase(4, 30, 25)]
        public void EnemyPercents_RaiseHpAndAtkOfEveryEnemy(int level, int hp, int atk)
        {
            for (var seed = 1; seed <= 20; seed++)
            {
                var plain = New(seed, 0).PrepareBattle().Enemies;
                var hard = New(seed, level).PrepareBattle().Enemies;
                Assert.AreEqual(plain.Count, hard.Count);
                for (var i = 0; i < plain.Count; i++)
                {
                    Assert.AreEqual(plain[i].SourceId, hard[i].SourceId);
                    Assert.AreEqual(plain[i].BaseStats[StatType.Hp].Tenths * (100 + hp) / 100, hard[i].BaseStats[StatType.Hp].Tenths);
                    Assert.AreEqual(plain[i].BaseStats[StatType.Atk].Tenths * (100 + atk) / 100, hard[i].BaseStats[StatType.Atk].Tenths);
                    Assert.AreEqual(plain[i].BaseStats[StatType.Def], hard[i].BaseStats[StatType.Def]);
                    Assert.AreEqual(plain[i].BaseStats[StatType.Spd], hard[i].BaseStats[StatType.Spd]);
                }
            }
        }

        /// <summary>이긴 뒤 회복이 단계의 비율만큼 준다. 첫 방(일반 전투)과 스테이지 마지막 방(엘리트) 둘 다다. 쉼터와 보물의 회복은 그대로다.</summary>
        [Test]
        public void WinHeal_IsCutForBattlesAndStageEnds()
        {
            var heal = Data.Chapter.Heal;
            var cuts = new Dictionary<int, long> { [0] = 1, [2] = 40, [6] = 40 * 50 };
            var scale = new Dictionary<int, long> { [0] = 100, [2] = 100 * 100, [6] = 100 * 100 * 100 };
            foreach (var level in new[] { 0, 2, 6 })
            {
                var session = New(5, level);
                var max = session.MaxHp;
                var low = max / 4;
                session.FinishBattle(Result.Win, low);
                Assert.AreEqual(Math.Min(max, low + max * heal.WinPercent * cuts[level] / scale[level]), session.Hp, "level " + level);

                var stageEnd = AdventurePilot.Until(New(5, level), s => s.Phase == AdventurePhase.Battle && s.Room.Kind == RoomKind.Elite && s.Depth == Data.Chapter.RoomsPerStage - 1,
                    AdventurePilot.Prefer(RoomKind.Battle), AdventurePilot.FakeWin());
                max = stageEnd.MaxHp;
                stageEnd.FinishBattle(Result.Win, 1);
                Assert.AreEqual(Math.Min(max, 1 + max * heal.StageEndPercent * cuts[level] / scale[level]), stageEnd.Hp, "stage end at level " + level);
            }
        }

        /// <summary>회복 비율은 곱한 뒤 한 번만 버린다. 보통은 최대 HP × 챕터 비율 / 100 을 버린 값과 같다.</summary>
        [Test]
        public void WinHeal_RoundsDownOnceAndLevelZeroIsThePlainHeal()
        {
            var book = ChallengeBook.Read(Encoding.UTF8.GetBytes(@"{ ""levels"": [
    { ""level"": 1, ""conditions"": [ { ""kind"": ""WinHealPercent"", ""value"": 75 } ] },
    { ""level"": 2, ""conditions"": [ { ""kind"": ""WinHealPercent"", ""value"": 50 } ] } ] }"));
            Assert.AreEqual(375, book.At(2).WinHeal(1000, 100), "75% 와 50% 는 37.5%");
            Assert.AreEqual(37, book.At(2).WinHeal(100, 100), "37.5 를 한 번 버린다");
            for (var maxHp = 1; maxHp <= 3000; maxHp += 7)
            {
                foreach (var percent in new[] { 0, 1, 10, 33, 50, 99, 100 })
                    Assert.AreEqual((long)maxHp * percent / 100, book.At(0).WinHeal(maxHp, percent), $"{maxHp} {percent}");
            }
        }

        [Test]
        public void RestAndTreasureHeal_AreNotCut()
        {
            for (var seed = 1; seed <= 40; seed++)
            {
                var plain = AdventurePilot.Until(New(seed, 0), s => s.Phase == AdventurePhase.Rest, AdventurePilot.Prefer(RoomKind.Rest), AdventurePilot.FakeWin(40));
                if (plain == null) continue;
                var hard = AdventurePilot.Until(New(seed, 6), s => s.Phase == AdventurePhase.Rest, AdventurePilot.Prefer(RoomKind.Rest), AdventurePilot.FakeWin(40));
                var before = hard.Hp;
                hard.Submit(AdventureChoice.RestHeal);
                Assert.AreEqual(Math.Min(hard.MaxHp, before + (long)hard.MaxHp * Data.Chapter.Heal.RestPercent / 100), hard.Hp);
                return;
            }

            Assert.Fail("no seed reached a rest");
        }

        /// <summary>첫 스테이지의 엘리트(스테이지 마지막 방)는 그 조건이 쌓인 단계부터 특성을 가진다. 문에 보인 것과 판의 적이 같다.</summary>
        [Test]
        public void FirstStageElite_HasATraitFromTheThirdLevel()
        {
            var depth = Data.Chapter.RoomsPerStage - 1;
            Assert.AreEqual(0, Data.Chapter.StageOf(depth));
            foreach (var level in new[] { 0, 2, 3, 6 })
            {
                for (var seed = 1; seed <= 10; seed++)
                {
                    var session = AdventurePilot.Until(New(seed, level), s => s.Phase == AdventurePhase.Battle && s.Depth == depth, AdventurePilot.RandomChoice(seed), AdventurePilot.FakeWin());
                    var room = session.Room;
                    Assert.AreEqual(RoomKind.Elite, room.Kind);
                    Assert.AreEqual(level >= 3, room.TraitId != null, "level " + level + " seed " + seed);
                    var elite = session.PartyOf(room).Foes.Single(foe => foe.Monster.UnitType == UnitType.Elite);
                    Assert.AreEqual(room.TraitId, elite.Trait?.Id);
                    Assert.AreEqual(Describe(session), Describe(AdventureSession.Restore(Data, session.State)));
                }
            }
        }

        [Test]
        public void LaterStageElites_HaveTraitsAtEveryLevel()
        {
            var depth = Data.Chapter.RoomsPerStage * 2 - 1;
            var session = AdventurePilot.Until(New(3, 0), s => s.Phase == AdventurePhase.Battle && s.Depth == depth, AdventurePilot.RandomChoice(3), AdventurePilot.FakeWin());
            Assert.IsNotNull(session.Room.TraitId);
        }

        /// <summary>보스가 처음부터 패턴의 두 번째 단계 행동 순서로 싸운다. 보스 말고는 패턴이 그대로다.</summary>
        [Test]
        public void Boss_StartsAtItsSecondPhaseFromTheFifthLevel()
        {
            foreach (var level in new[] { 0, 4, 5, 6 })
            {
                var session = AdventurePilot.Until(New(8, level), s => s.Phase == AdventurePhase.Battle && s.Room.Kind == RoomKind.Boss,
                    AdventurePilot.RandomChoice(8), AdventurePilot.FakeWin());
                var setup = session.PrepareBattle();
                var party = session.PartyOf(session.Room);
                for (var i = 0; i < party.Foes.Count; i++)
                {
                    var monster = party.Foes[i].Monster;
                    var pattern = setup.Enemies[i].Pattern;
                    if (monster.UnitType == UnitType.Boss && level >= 5)
                    {
                        Assert.AreEqual(monster.Pattern.Phases.Count - 1, pattern.Phases.Count);
                        CollectionAssert.AreEqual(monster.Pattern.Phases[1].Actions, pattern.Phases[0].Actions, "level " + level);
                    }
                    else Assert.AreSame(monster.Pattern, pattern, "level " + level + " " + monster.Id);
                }
            }
        }

        // ---------------------------------------------------------------- 0 단계

        /// <summary>0 단계의 모험은 단계표가 무엇이든 같다. 실제 전투로 끝까지 돌려 차례마다 견준다.</summary>
        [TestCase(918273)]
        [TestCase(4)]
        [TestCase(77)]
        public void LevelZero_IsTheSameWhateverTheBookSays(int seed)
        {
            var repository = new AdventureSession(AdventureFixture.Data, AdventureFixture.Start, seed);
            var test = New(seed, 0);
            var steps = new List<string>();
            AdventurePilot.Play(repository, AdventurePilot.RandomChoice(seed), AdventurePilot.RealFight, s => steps.Add(Describe(s)));
            var i = 0;
            AdventurePilot.Play(test, AdventurePilot.RandomChoice(seed), AdventurePilot.RealFight, s => Assert.AreEqual(steps[i++], Describe(s), "step " + i));
            Assert.AreEqual(steps.Count, i);
        }

        /// <summary>단계가 있는 모험도 모든 차례에서 저장한 상태로 이으면 같은 모습이다(첫 스테이지 엘리트의 특성을 다시 뽑아 본다).</summary>
        [TestCase(3, 6)]
        [TestCase(12, 3)]
        public void ChallengedAdventure_ResumesAtEveryStep(int seed, int level)
        {
            AdventurePilot.Play(New(seed, level), AdventurePilot.RandomChoice(seed), AdventurePilot.FakeWin(), s =>
                Assert.AreEqual(Describe(s), Describe(AdventureSession.Restore(Data, s.State))));
        }

        private static string Describe(AdventureSession s) => "c" + s.State.Challenge + " " + AdventurePilot.Describe(s);
    }
}
