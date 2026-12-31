using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using DungeonGO2.Battle;
using NUnit.Framework;
using static DungeonGO2.Tests.EditMode.Battle.BattleTestKit;

namespace DungeonGO2.Tests.EditMode.Battle
{
    public class BattleReplayTests
    {
        private static BattleTestKit Play(BattleSetup setup)
        {
            var kit = new BattleTestKit(setup, 5);
            while (kit.Step() != StepResult.Ended) { }
            return kit;
        }

        private static string[] EventLines(string text)
        {
            return text.Split(new[] { '\n' }, StringSplitOptions.RemoveEmptyEntries)
                .Where(line => !line.StartsWith("battle ", StringComparison.Ordinal)
                    && !line.StartsWith("unit ", StringComparison.Ordinal))
                .ToArray();
        }

        [Test]
        public void SameSeed_GivesSameText()
        {
            Assert.AreEqual(
                BattleLogText.Write(Play(Sample(918273)).Battle.State),
                BattleLogText.Write(Play(Sample(918273)).Battle.State));
        }

        [Test]
        public void OtherSeed_GivesOtherEvents()
        {
            var first = Play(Sample(918273));
            var second = Play(Sample(1));

            CollectionAssert.AreNotEqual(
                EventLines(BattleLogText.Write(first.Battle.State)),
                EventLines(BattleLogText.Write(second.Battle.State)));
            Assert.AreEqual(101, first.Battle.State.Events.Select(e => e.Payload).OfType<DamagedPayload>().First().Amount);
            Assert.AreEqual(104, second.Battle.State.Events.Select(e => e.Payload).OfType<DamagedPayload>().First().Amount);
            Assert.AreEqual(282, first.Unit(0).CurrentHp);
            Assert.AreEqual(372, second.Unit(0).CurrentHp);
        }

        [Test]
        public void SameInputs_ReplayToSameText()
        {
            var setup = Sample(918273);
            setup.AutoBattle = false;
            var live = new BattleTestKit(setup, 5);
            var inputs = new List<(int Step, Func<BattleSimulation, bool> Apply)>();
            var step = 0;
            var submitted = 0;
            var turnedOn = false;
            var turnedOff = false;
            var waitedAfterOff = false;

            void Input(Func<BattleSimulation, bool> apply)
            {
                inputs.Add((step, apply));
                Assert.IsTrue(apply(live.Battle));
            }

            StepResult result;
            do
            {
                result = live.Step();
                step++;

                if (turnedOn && !turnedOff && live.PlayerChoices(Chooser.AutoBattle) == 2)
                {
                    Input(battle => battle.SetAutoBattle(false));
                    turnedOff = true;
                }
                else if (result == StepResult.WaitingForInput)
                {
                    waitedAfterOff |= turnedOff;
                    if (submitted == 3 && !turnedOn)
                    {
                        Input(battle => battle.SetAutoBattle(true));
                        turnedOn = true;
                    }
                    else
                    {
                        Input(battle => battle.SubmitAction(ActionType.BasicAttack));
                        submitted++;
                    }
                }
            } while (result != StepResult.Ended);

            Assert.IsTrue(waitedAfterOff);
            Assert.AreEqual(2, live.PlayerChoices(Chooser.AutoBattle));
            Assert.AreEqual(submitted + 2,
                live.Battle.State.Events.Count(e => e.Type == EventType.ActionChosen && e.ActorId == 0));

            var replaySetup = Sample(918273);
            replaySetup.AutoBattle = false;
            AssertReplays(live, replaySetup, inputs);
        }

        [Test]
        public void TapsActionsAndAutoSwitches_ReplayToSameText()
        {
            var setup = TargetBattle();
            setup.AutoBattle = false;
            var live = new BattleTestKit(setup, 5);
            var inputs = new List<(int Step, Func<BattleSimulation, bool> Apply)>();
            var step = 0;
            var waits = 0;
            var turnedOff = false;

            void Input(Func<BattleSimulation, bool> apply)
            {
                inputs.Add((step, apply));
                Assert.IsTrue(apply(live.Battle));
            }

            StepResult result;
            do
            {
                result = live.Step();
                step++;

                if (waits == 2 && !turnedOff && live.PlayerChoices(Chooser.AutoBattle) == 1)
                {
                    Input(battle => battle.SetAutoBattle(false));
                    turnedOff = true;
                }
                else if (result == StepResult.WaitingForInput)
                {
                    waits++;
                    if (waits == 1)
                    {
                        Input(battle => battle.SetFocus(3));
                        Input(battle => battle.SubmitAction(ActionType.BasicAttack));
                    }
                    else if (waits == 2)
                    {
                        Input(battle => battle.SetFocus(2));
                        Input(battle => battle.SetAutoBattle(true));
                    }
                    else if (waits == 3)
                    {
                        var other = live.Battle.State.Units
                            .First(unit => unit.Side == Side.Enemy && unit.IsAlive && unit.UnitId != live.Battle.State.Focus.UnitId)
                            .UnitId;
                        Input(battle => battle.SetFocus(other));
                        Input(battle => battle.SubmitAction(ActionType.BasicAttack));
                    }
                    else if (waits == 4) Input(battle => battle.SubmitAction(ActionType.Skill, 0));
                    else Input(battle => battle.SubmitAction(ActionType.BasicAttack));
                }
            } while (result != StepResult.Ended);

            Assert.GreaterOrEqual(waits, 4);
            Assert.AreEqual(1, live.PlayerChoices(Chooser.AutoBattle));
            Assert.AreEqual(3, live.Battle.State.Events.Select(e => e.Payload).OfType<FocusChangedPayload>()
                .Count(change => change.Reason == FocusSource.PlayerTap));

            var replaySetup = TargetBattle();
            replaySetup.AutoBattle = false;
            AssertReplays(live, replaySetup, inputs);
        }

        /// <summary>같은 Step 뒤에 같은 입력을 새 전투에 넣으면 같은 글이 나온다.</summary>
        private static void AssertReplays(BattleTestKit live, BattleSetup setup,
            List<(int Step, Func<BattleSimulation, bool> Apply)> inputs)
        {
            var replay = new BattleTestKit(setup, 5);
            var index = 0;
            StepResult result;
            do
            {
                result = replay.Step();
                index++;
                foreach (var input in inputs.Where(input => input.Step == index && result != StepResult.Ended))
                {
                    Assert.IsTrue(input.Apply(replay.Battle));
                }
            } while (result != StepResult.Ended);

            Assert.AreEqual(BattleLogText.Write(live.Battle.State), BattleLogText.Write(replay.Battle.State));
        }

        [Test]
        public void SkillBasicAndAutoInputs_ReplayToSameText()
        {
            // 화염구, 일반, 그 뒤는 자동전투
            var live = PlayManual(BossBattle(), 1, null);
            var replay = PlayManual(BossBattle(), 1, null);

            Assert.Greater(live.PlayerChoices(Chooser.AutoBattle), 0);
            Assert.AreEqual(BattleLogText.Write(live.Battle.State), BattleLogText.Write(replay.Battle.State));
        }

        [Test]
        public void AutoChoices_EnteredByHand_GiveSameBattle()
        {
            var auto = Play(BossBattle());
            var manual = PlayManual(BossBattle(),
                auto.PlayerChoices().Select(choice => choice.SkillInstanceId).ToArray());

            Assert.AreEqual(Result.Win, auto.Battle.State.Result);
            Assert.AreEqual(11, auto.Battle.State.Round);
            Assert.AreEqual(71, auto.Unit(0).CurrentHp);
            Assert.AreEqual(0, manual.PlayerChoices(Chooser.AutoBattle));
            Assert.AreEqual(WithoutChooserAndRule(auto), WithoutChooserAndRule(manual));
        }

        private static string WithoutChooserAndRule(BattleTestKit kit)
        {
            return Regex.Replace(BattleLogText.Write(kit.Battle.State), " (by|rule)=[A-Za-z]+", "");
        }

        [TestCase("ar-SA")]
        [TestCase("de-DE")]
        [TestCase("tr-TR")]
        public void Culture_DoesNotChangeText(string culture)
        {
            var expected = BattleLogText.Write(Play(Sample(918273)).Battle.State);
            var previous = Thread.CurrentThread.CurrentCulture;
            try
            {
                Thread.CurrentThread.CurrentCulture = new CultureInfo(culture);
                var actual = BattleLogText.Write(Play(Sample(918273)).Battle.State);

                Assert.AreEqual(expected, actual);
                Assert.AreEqual(-1, actual.IndexOf('\r'));
            }
            finally
            {
                Thread.CurrentThread.CurrentCulture = previous;
            }
        }

        [Test]
        public void Events_AreCompleteAndOrdered()
        {
            var kit = new BattleTestKit(Setup(
                Player(hp: 100, atk: 50),
                Enemy(0, hp: 100, atk: 10, spd: 8),
                Enemy(1, hp: 50, atk: 10, spd: 5)));
            kit.Rules.CanActOverride = unit => unit.UnitId != 2 || kit.Battle.State.Round != 1;

            while (kit.Step() != StepResult.Ended) { }

            var events = kit.Battle.State.Events;
            CollectionAssert.AreEqual(
                new[]
                {
                    "FocusChanged - -", "RoundStarted - -",
                    "TurnStarted 0 -", "ActionChosen 0 -", "TargetsResolved 0 -", "Damaged 0 1",
                    "TurnStarted 1 -", "ActionChosen 1 -", "TargetsResolved 1 -", "Damaged 1 0",
                    "TurnStarted 2 -",
                    "RoundStarted - -",
                    "TurnStarted 0 -", "ActionChosen 0 -", "TargetsResolved 0 -", "Damaged 0 1", "UnitDied 0 1", "FocusChanged - -",
                    "TurnStarted 2 -", "ActionChosen 2 -", "TargetsResolved 2 -", "Damaged 2 0",
                    "RoundStarted - -",
                    "TurnStarted 0 -", "ActionChosen 0 -", "TargetsResolved 0 -", "Damaged 0 2", "UnitDied 0 2", "FocusChanged - -",
                    "BattleEnded - -"
                },
                events.Select(e => e.Type + " " + (e.ActorId?.ToString() ?? "-") + " " + (e.TargetId?.ToString() ?? "-")));
            CollectionAssert.AreEqual(Enumerable.Range(1, events.Count), events.Select(e => e.Seq));

            var hp = new Dictionary<string, int>();
            foreach (var line in BattleLogText.Write(kit.Battle.State).Split('\n'))
            {
                var words = line.Split(' ');
                string Value(string key) => words.First(word => word.StartsWith(key + "=", StringComparison.Ordinal))
                    .Substring(key.Length + 1);

                if (words[0] == "unit") hp[words[1]] = int.Parse(Value("hp"));
                else if (words.Length > 1 && words[1] == "Damaged")
                {
                    hp[Value("target")] = Math.Max(0, hp[Value("target")] - int.Parse(Value("amount")));
                }
            }

            CollectionAssert.AreEqual(
                kit.Battle.State.Units.Select(unit => unit.CurrentHp),
                kit.Battle.State.Units.Select(unit => hp[unit.UnitId.ToString()]));
        }
    }
}
