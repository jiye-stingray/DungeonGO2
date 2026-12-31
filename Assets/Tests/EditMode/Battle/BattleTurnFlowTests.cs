using DungeonGO2.Battle;
using NUnit.Framework;
using static DungeonGO2.Tests.EditMode.Battle.BattleTestKit;

namespace DungeonGO2.Tests.EditMode.Battle
{
    public class BattleTurnFlowTests
    {
        [Test]
        public void BattleStart_SeesFreshUnitsAndNoEvents()
        {
            var kit = new BattleTestKit(Setup(Player(hp: 100, energy: 2), Enemy(0, hp: 30)));
            var seen = 0;
            kit.Battle.Subscribe(TriggerType.BattleStart, (t, u, s) =>
            {
                seen++;
                Assert.AreEqual(100, kit.Unit(0).CurrentHp);
                Assert.AreEqual(30, kit.Unit(1).CurrentHp);
                Assert.AreEqual(0, kit.Unit(0).Shield);
                Assert.AreEqual(0, kit.Unit(1).Shield);
                Assert.AreEqual(2, kit.Unit(0).Energy);
                Assert.IsNull(kit.Unit(1).Energy);
                Assert.IsEmpty(kit.Battle.State.Events);
            });

            kit.Step();

            Assert.AreEqual(1, seen);
        }

        [Test]
        public void GainEnergy_IsCalledOnlyForUnitsWithEnergy()
        {
            var kit = new BattleTestKit(Setup(Player(energy: 2), Enemy(0)));

            kit.Step(2);

            CollectionAssert.AreEqual(Sequence("BattleStart", "RoundStart", Turn(0, true), Turn(1)), kit.Log);
        }

        [Test]
        public void Rounds_CallTriggersAndRulesInOrder()
        {
            var kit = new BattleTestKit(Setup(Player(energy: 0), Enemy(0, energy: 0)));

            kit.Step(3);

            CollectionAssert.AreEqual(
                Sequence("BattleStart", "RoundStart", Turn(0, true), Turn(1, true), "RoundEnd", "RoundStart", Turn(0, true)),
                kit.Log);
        }

        [Test]
        public void CannotAct_GoesFromEnergyToTurnEnd()
        {
            var kit = new BattleTestKit(Setup(Player(), Enemy(0, spd: 20, energy: 0)));
            kit.Rules.CanActOverride = unit => unit.UnitId != 1;

            kit.Step();

            CollectionAssert.AreEqual(
                Sequence("BattleStart", "RoundStart", "TurnStart 1", "GainEnergy 1", "CanAct 1", "TurnEnd 1"),
                kit.Log);
            CollectionAssert.AreEqual(new[] { EventType.RoundStarted, EventType.TurnStarted }, kit.EventTypes());
        }

        [Test]
        public void DeathAtTurnStart_GoesToNextUnit()
        {
            var kit = new BattleTestKit(Setup(Player(), Enemy(0, spd: 20, energy: 0), Enemy(1)));
            kit.On(TriggerType.TurnStart, 1, () => kit.Kill(1));

            kit.Step(2);

            CollectionAssert.AreEqual(
                Sequence("BattleStart", "RoundStart", "TurnStart 1", "UnitDied 1", Turn(0)),
                kit.Log);
        }

        [Test]
        public void DeathAtTurnStartOfLastInQueue_GoesToRoundEnd()
        {
            var kit = new BattleTestKit(Setup(Player(), Enemy(0, spd: 1, energy: 0), Enemy(1)));
            kit.On(TriggerType.TurnStart, 1, () => kit.Kill(1));

            kit.Step(4);

            CollectionAssert.AreEqual(
                Sequence("BattleStart", "RoundStart", Turn(0), Turn(2), "TurnStart 1", "UnitDied 1",
                    "RoundEnd", "RoundStart", Turn(0)),
                kit.Log);
        }

        [Test]
        public void ReflectKillsActingMonster_CallsAfterActionButNotTurnEnd()
        {
            var kit = new BattleTestKit(Setup(Player(), Enemy(0, spd: 20), Enemy(1)));
            kit.Rules.AfterResolve = (battle, actor) =>
            {
                if (actor.UnitId == 1) kit.Kill(1);
            };

            kit.Step(2);

            CollectionAssert.AreEqual(
                Sequence("BattleStart", "RoundStart", "TurnStart 1", "CanAct 1", "ChooseAction 1", "SelectTargets 1",
                    "BeforeAction 1", "Resolve 1", "UnitDied 1", "AfterAction 1", Turn(0)),
                kit.Log);
        }

        [Test]
        public void MonsterDiesAtBeforeAction_SkipsResolveAndTurnEnd()
        {
            var kit = new BattleTestKit(Setup(Player(), Enemy(0, spd: 20), Enemy(1)));
            kit.On(TriggerType.BeforeAction, 1, () => kit.Kill(1));

            kit.Step(2);

            CollectionAssert.AreEqual(
                Sequence("BattleStart", "RoundStart", "TurnStart 1", "CanAct 1", "ChooseAction 1", "SelectTargets 1",
                    "BeforeAction 1", "UnitDied 1", "AfterAction 1", Turn(0)),
                kit.Log);
        }

        [Test]
        public void PlayerDiesAtBeforeAction_LosesWithoutResolveOrAfterAction()
        {
            var kit = new BattleTestKit(Setup(Player(), Enemy(0)));
            kit.On(TriggerType.BeforeAction, 0, () => kit.Kill(0));

            Assert.AreEqual(StepResult.Ended, kit.Step());

            Assert.AreEqual(Result.Lose, kit.Battle.State.Result);
            CollectionAssert.AreEqual(
                Sequence("BattleStart", "RoundStart", "TurnStart 0", "CanAct 0", "ChooseAction 0", "SelectTargets 0",
                    "BeforeAction 0", "UnitDied 0", "BattleEnd"),
                kit.Log);
        }

        [Test]
        public void TargetDiesAtBeforeAction_ResolvesWithoutDamage()
        {
            var kit = new BattleTestKit(Setup(Player(), Enemy(0), Enemy(1)));
            kit.On(TriggerType.BeforeAction, 0, () => kit.Kill(1));

            kit.Step();

            CollectionAssert.AreEqual(
                Sequence("BattleStart", "RoundStart", "TurnStart 0", "CanAct 0", "ChooseAction 0", "SelectTargets 0",
                    "BeforeAction 0", "UnitDied 1", "Resolve 0", "AfterAction 0", "TurnEnd 0"),
                kit.Log);
            CollectionAssert.AreEqual(
                new[]
                {
                    EventType.RoundStarted, EventType.TurnStarted, EventType.ActionChosen,
                    EventType.Damaged, EventType.UnitDied
                },
                kit.EventTypes());
        }

        [Test]
        public void ManualBattle_WaitsOnPlayerTurn()
        {
            var setup = Setup(Player(), Enemy(0));
            setup.AutoBattle = false;
            var kit = new BattleTestKit(setup);

            Assert.AreEqual(StepResult.WaitingForInput, kit.Step());
            Assert.AreEqual(StepResult.WaitingForInput, kit.Step());

            Assert.AreEqual(Phase.ActionSelect, kit.Battle.State.Phase);
            CollectionAssert.AreEqual(Sequence("BattleStart", "RoundStart", "TurnStart 0", "CanAct 0"), kit.Log);
        }
    }
}
