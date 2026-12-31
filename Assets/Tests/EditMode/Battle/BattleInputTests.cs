using System.Linq;
using DungeonGO2.Battle;
using NUnit.Framework;
using static DungeonGO2.Tests.EditMode.Battle.BattleTestKit;

namespace DungeonGO2.Tests.EditMode.Battle
{
    public class BattleInputTests
    {
        private static BattleTestKit Manual()
        {
            var setup = Setup(Player(), Enemy(0));
            setup.AutoBattle = false;
            return new BattleTestKit(setup);
        }

        private static string PlayToEnd(BattleSetup setup)
        {
            var kit = new BattleTestKit(setup, 5);
            while (kit.Step() != StepResult.Ended) { }
            return BattleLogText.Write(kit.Battle.State);
        }

        [Test]
        public void Manual_WaitsAndResumesTheSameTurn()
        {
            var kit = Manual();

            Assert.AreEqual(StepResult.WaitingForInput, kit.Step());
            Assert.AreEqual(Phase.ActionSelect, kit.Battle.State.Phase);
            var events = kit.Battle.State.Events.Count;
            Assert.AreEqual(StepResult.WaitingForInput, kit.Step(3));
            Assert.AreEqual(events, kit.Battle.State.Events.Count);

            Assert.IsTrue(kit.Battle.SubmitAction(ActionType.BasicAttack));
            Assert.AreEqual(StepResult.Advanced, kit.Step());

            CollectionAssert.AreEqual(
                new[]
                {
                    "BattleStart", "RoundStart", "TurnStart 0", "CanAct 0", "FilterTargets 0",
                    "BeforeAction 0", "Resolve 0", "AfterAction 0", "TurnEnd 0"
                },
                kit.Log);
        }

        [Test]
        public void AutoBattle_AppliesToWaitingTurnAndStopsAtNextPlayerTurn()
        {
            var kit = Manual();
            kit.Step();

            Assert.IsTrue(kit.Battle.SetAutoBattle(true));
            Assert.AreEqual(StepResult.Advanced, kit.Step());
            Assert.AreEqual(1, kit.PlayerChoices(Chooser.AutoBattle));
            Assert.AreEqual(1, kit.Count("TurnStart 0"));

            Assert.AreEqual(StepResult.Advanced, kit.Step());
            Assert.AreEqual(1, kit.Count("TurnEnd 1"));
            Assert.IsTrue(kit.Battle.SetAutoBattle(false));

            Assert.AreEqual(StepResult.WaitingForInput, kit.Step());
            Assert.AreEqual(2, kit.Count("TurnStart 0"));
            Assert.AreEqual(1, kit.PlayerChoices(Chooser.AutoBattle));
        }

        [Test]
        public void Speed_DoesNotChangeTheLog()
        {
            var slow = PlayToEnd(Sample(918273));

            var fast = Sample(918273);
            fast.Speed = 3;
            Assert.AreEqual(slow, PlayToEnd(fast));

            var kit = new BattleTestKit(Sample(918273), 5);
            kit.Step(5);
            Assert.IsTrue(kit.Battle.SetSpeed(3));
            Assert.AreEqual(3, kit.Battle.State.Speed);
            while (kit.Step() != StepResult.Ended) { }
            Assert.AreEqual(slow, BattleLogText.Write(kit.Battle.State));
        }

        [Test]
        public void StartingSpeedAndAutoBattle_AreKept()
        {
            var setup = Setup(Player(), Enemy(0));
            setup.Speed = 2;
            var kit = new BattleTestKit(setup);

            Assert.AreEqual(2, kit.Battle.State.Speed);
            Assert.IsTrue(kit.Battle.State.AutoBattle);
        }

        [Test]
        public void AutoBattle_IsOffByDefault()
        {
            var setup = new BattleSetup { Player = Player(), Config = Config(), AutoBattlePolicy = Policy() };
            setup.Enemies.Add(Enemy(0));
            var kit = new BattleTestKit(setup);

            Assert.IsFalse(kit.Battle.State.AutoBattle);
            Assert.AreEqual(StepResult.WaitingForInput, kit.Step());
        }

        [Test]
        public void SubmittedAction_IsUsedEvenIfAutoBattleTurnsOn()
        {
            var kit = Manual();
            kit.Step();

            kit.Battle.SubmitAction(ActionType.BasicAttack);
            kit.Battle.SetAutoBattle(true);
            kit.Step();

            Assert.AreEqual(1, kit.PlayerChoices(Chooser.Manual));
            Assert.AreEqual(1, kit.Count("Resolve 0"));
            CollectionAssert.AreEqual(
                new[] { EventType.FocusChanged, EventType.RoundStarted, EventType.TurnStarted, EventType.ActionChosen, EventType.TargetsResolved, EventType.Damaged },
                kit.EventTypes());
        }

        [Test]
        public void SubmitAction_WhenNotWaiting_IsRejected()
        {
            var kit = Manual();

            Assert.IsFalse(kit.Battle.SubmitAction(ActionType.BasicAttack));
            Assert.AreEqual(0, kit.Battle.State.Events.Count);
            Assert.AreEqual(StepResult.WaitingForInput, kit.Step());

            kit.Battle.SubmitAction(ActionType.BasicAttack);
            kit.Step();
            var events = kit.Battle.State.Events.Count;

            Assert.IsFalse(kit.Battle.SubmitAction(ActionType.BasicAttack));
            Assert.AreEqual(events, kit.Battle.State.Events.Count);
        }

        [Test]
        public void DoubleSubmit_UsesOnlyTheFirst()
        {
            var kit = Manual();
            kit.Step();
            var events = kit.Battle.State.Events.Count;

            Assert.IsFalse(kit.Battle.SubmitAction((ActionType)999));
            Assert.IsTrue(kit.Battle.SubmitAction(ActionType.BasicAttack));
            Assert.IsFalse(kit.Battle.SubmitAction(ActionType.BasicAttack));
            Assert.AreEqual(events, kit.Battle.State.Events.Count);

            kit.Step();
            Assert.AreEqual(1, kit.Count("Resolve 0"));

            kit.Step();
            Assert.AreEqual(StepResult.WaitingForInput, kit.Step());
        }

        [Test]
        public void EndedBattle_RejectsInput()
        {
            var kit = new BattleTestKit(Setup(Player(atk: 100), Enemy(0, hp: 10)));
            Assert.AreEqual(StepResult.Ended, kit.Step());
            var text = BattleLogText.Write(kit.Battle.State);

            Assert.IsFalse(kit.Battle.SubmitAction(ActionType.BasicAttack));
            Assert.IsFalse(kit.Battle.SetAutoBattle(false));
            Assert.IsFalse(kit.Battle.SetSpeed(2));
            Assert.AreEqual(StepResult.Ended, kit.Step());

            Assert.IsTrue(kit.Battle.State.AutoBattle);
            Assert.AreEqual(1, kit.Battle.State.Speed);
            Assert.AreEqual(Result.Win, kit.Battle.State.Result);
            Assert.AreEqual(text, BattleLogText.Write(kit.Battle.State));
        }

        [Test]
        public void SpeedNotInOptions_IsRejected()
        {
            var kit = Manual();
            kit.Step();

            Assert.IsFalse(kit.Battle.SetSpeed(4));
            Assert.AreEqual(1, kit.Battle.State.Speed);
        }
    }
}
