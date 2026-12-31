using System;
using System.Collections.Generic;
using System.Linq;
using DungeonGO2.Battle;
using NUnit.Framework;
using static DungeonGO2.Tests.EditMode.Battle.BattleTestKit;

namespace DungeonGO2.Tests.EditMode.Battle
{
    public class BattleEnergyTests
    {
        private static EnergySetup E(int max, int initial, int gainPerTurn, int gainPerAttack)
        {
            return new EnergySetup(max, initial, gainPerTurn, gainPerAttack);
        }

        private static string[] Changes(BattleTestKit kit)
        {
            return kit.Battle.State.Events
                .Where(e => e.Type == EventType.EnergyChanged)
                .Select(e =>
                {
                    var payload = (EnergyChangedPayload)e.Payload;
                    return e.ActorId + ">" + e.TargetId + " " + payload.Amount + " " + payload.Energy;
                })
                .ToArray();
        }

        /// <summary>첫 플레이어 턴이 시작될 때 할 일을 넣고, 행동 불가로 그 턴을 마친다.</summary>
        private static BattleTestKit AtTurnStart(Action<BattleTestKit> action, int initial = 2)
        {
            var kit = new BattleTestKit(Setup(Player(energy: E(3, initial, 0, 0)), Enemy(0), Enemy(1)));
            var calls = 0;
            kit.Rules.CanActOverride = unit => false;
            kit.On(TriggerType.TurnStart, 0, () =>
            {
                calls++;
                action(kit);
            });
            kit.Step();
            Assert.AreEqual(1, calls);
            return kit;
        }

        private static BattleSetup EveryKind()
        {
            return Setup(
                Player(energy: E(3, 2, 0, 1)),
                Enemy(0, unitType: UnitType.Boss, energy: E(3, 1, 0, 1)),
                Enemy(1, unitType: UnitType.Elite, energy: E(3, 0, 0, 1), skills: Skill(1)),
                Enemy(2, unitType: UnitType.Elite),
                Enemy(3));
        }

        [Test]
        public void EachKind_StartsWithItsInitialEnergy()
        {
            var kit = new BattleTestKit(EveryKind());
            int?[] seen = null;
            kit.Battle.Subscribe(TriggerType.BattleStart,
                (t, u, s) => seen = kit.Battle.State.Units.Select(unit => unit.Energy).ToArray());

            kit.Step();

            CollectionAssert.AreEqual(new int?[] { 2, 1, 0, null, null }, seen);
        }

        [Test]
        public void NewBattle_DoesNotCarryEnergyOver()
        {
            var setup = Setup(Player(atk: 100, energy: E(3, 2, 0, 1)), Enemy(0, hp: 200));
            var first = new BattleTestKit(setup);
            while (first.Step() != StepResult.Ended) { }
            Assert.AreEqual(3, first.Unit(0).Energy);

            var second = new BattleTestKit(setup);

            Assert.AreEqual(2, second.Unit(0).Energy);
        }

        [Test]
        public void BasicAttack_ChargesUpToMaxAndKeepsItAcrossRounds()
        {
            var kit = new BattleTestKit(Setup(Player(energy: E(3, 2, 0, 1)), Enemy(0)));

            kit.Step(3);

            CollectionAssert.AreEqual(
                new[]
                {
                    EventType.FocusChanged, EventType.RoundStarted,
                    EventType.TurnStarted, EventType.ActionChosen, EventType.TargetsResolved, EventType.Damaged, EventType.EnergyChanged,
                    EventType.TurnStarted, EventType.ActionChosen, EventType.TargetsResolved, EventType.Damaged,
                    EventType.RoundStarted,
                    EventType.TurnStarted, EventType.ActionChosen, EventType.TargetsResolved, EventType.Damaged
                },
                kit.EventTypes());
            CollectionAssert.AreEqual(new[] { "0>0 1 3" }, Changes(kit));
            var last = (ActionChosenPayload)kit.Battle.State.Events.Last(e => e.Type == EventType.ActionChosen).Payload;
            Assert.AreEqual(3, last.EnergyBefore);
        }

        [Test]
        public void TurnStartGain_ComesBeforeCanActAndDropsOverflow()
        {
            var kit = new BattleTestKit(Setup(Player(energy: E(3, 0, 2, 0)), Enemy(0)));
            var seen = new List<int?>();
            kit.Rules.CanActOverride = unit =>
            {
                if (unit.UnitId == 0) seen.Add(unit.Energy);
                return true;
            };

            kit.Step(3);

            CollectionAssert.AreEqual(new int?[] { 2, 3 }, seen);
            CollectionAssert.AreEqual(new[] { "0>0 2 2", "0>0 1 3" }, Changes(kit));
        }

        [Test]
        public void TurnStartGain_HappensWhenUnitCannotAct()
        {
            var kit = new BattleTestKit(Setup(Player(energy: E(3, 0, 2, 0)), Enemy(0)));
            kit.Rules.CanActOverride = unit => false;

            kit.Step();

            Assert.AreEqual(2, kit.Unit(0).Energy);
            CollectionAssert.AreEqual(
                new[] { EventType.FocusChanged, EventType.RoundStarted, EventType.TurnStarted, EventType.EnergyChanged }, kit.EventTypes());
        }

        [Test]
        public void BasicAttackCharge_IsAfterResolveAndBeforeAfterAction()
        {
            var kit = new BattleTestKit(Setup(Player(energy: E(3, 0, 0, 1)), Enemy(0)));
            var seen = new List<int?>();
            kit.Rules.AfterResolve = (battle, actor) => seen.Add(actor.Energy);
            kit.On(TriggerType.AfterAction, 0, () => seen.Add(kit.Unit(0).Energy));

            kit.Step();

            CollectionAssert.AreEqual(new int?[] { 0, 1 }, seen);
        }

        [Test]
        public void MissedBasicAttack_Charges()
        {
            var kit = new BattleTestKit(WithZeroAccuracy(Setup(Player(energy: E(3, 0, 0, 1)), Enemy(0))));

            kit.Step();

            Assert.Contains(EventType.Miss, kit.EventTypes());
            CollectionAssert.IsSubsetOf(new[] { "BeforeAction 0", "AfterAction 0", "TurnEnd 0" }, kit.Log);
            CollectionAssert.AreEqual(new[] { "0>0 1 1" }, Changes(kit));
        }

        [Test]
        public void TargetDiesAtBeforeActionWithNoOtherEnemy_Charges()
        {
            var kit = new BattleTestKit(Setup(Player(energy: E(3, 0, 0, 1)), Enemy(0)));
            kit.On(TriggerType.BeforeAction, 0, () => kit.Kill(1));

            kit.Step();

            CollectionAssert.AreEqual(new[] { "0>0 1 1" }, Changes(kit));
            Assert.AreEqual(1, kit.Count("Resolve 0"));
            Assert.AreEqual(1, kit.Battle.State.Events.Count(e => e.Type == EventType.Damaged));
        }

        [Test]
        public void TargetDiesAtBeforeAction_Charges()
        {
            var kit = new BattleTestKit(Setup(Player(energy: E(3, 0, 0, 1)), Enemy(0), Enemy(1)));
            kit.On(TriggerType.BeforeAction, 0, () => kit.Kill(1));

            kit.Step();

            CollectionAssert.AreEqual(new[] { "0>0 1 1" }, Changes(kit));
        }

        [Test]
        public void LastKillByBasicAttack_ChargesBeforeBattleEnds()
        {
            var kit = new BattleTestKit(Setup(Player(atk: 100, energy: E(3, 0, 0, 1)), Enemy(0, hp: 10)));

            kit.Step();

            CollectionAssert.AreEqual(
                new[]
                {
                    EventType.FocusChanged, EventType.RoundStarted, EventType.TurnStarted, EventType.ActionChosen, EventType.TargetsResolved, EventType.Damaged,
                    EventType.UnitDied, EventType.FocusChanged, EventType.EnergyChanged, EventType.BattleEnded
                },
                kit.EventTypes());
        }

        [Test]
        public void ActorKilledDuringOwnResolve_DoesNotCharge()
        {
            var kit = new BattleTestKit(Setup(Player(),
                Enemy(0, spd: 20, unitType: UnitType.Boss, energy: E(3, 0, 0, 1)), Enemy(1)));
            kit.Rules.AfterResolve = (battle, actor) => kit.Kill(1);

            kit.Step();

            Assert.IsFalse(kit.Unit(1).IsAlive);
            Assert.AreEqual(0, kit.Unit(1).Energy);
            Assert.IsEmpty(Changes(kit));
        }

        [Test]
        public void PlayerKilledDuringOwnAction_DoesNotCharge()
        {
            var kit = new BattleTestKit(Setup(Player(energy: E(3, 0, 0, 1)), Enemy(0)));
            kit.Rules.AfterResolve = (battle, actor) => kit.Kill(0);

            Assert.AreEqual(StepResult.Ended, kit.Step());

            Assert.AreEqual(Result.Lose, kit.Battle.State.Result);
            Assert.AreEqual(0, kit.Unit(0).Energy);
            Assert.IsEmpty(Changes(kit));
        }

        [Test]
        public void ChangeEnergy_ClampsAndRecordsOnlyRealChanges()
        {
            var kit = AtTurnStart(k =>
            {
                k.Battle.ChangeEnergy(k.Unit(0), 5, k.Unit(1));
                Assert.AreEqual(3, k.Unit(0).Energy);
                k.Battle.ChangeEnergy(k.Unit(0), -9, k.Unit(1));
                k.Battle.ChangeEnergy(k.Unit(0), -1, k.Unit(1));
                k.Battle.ChangeEnergy(k.Unit(0), 0, k.Unit(1));
            });

            Assert.AreEqual(0, kit.Unit(0).Energy);
            CollectionAssert.AreEqual(new[] { "1>0 1 3", "1>0 -3 0" }, Changes(kit));
        }

        [Test]
        public void ChangeEnergy_ExtremeAmounts_DoNotOverflow()
        {
            var kit = AtTurnStart(k =>
            {
                k.Battle.ChangeEnergy(k.Unit(0), int.MaxValue, k.Unit(0));
                k.Battle.ChangeEnergy(k.Unit(0), int.MinValue, k.Unit(0));
            });

            CollectionAssert.AreEqual(new[] { "0>0 1 3", "0>0 -3 0" }, Changes(kit));
        }

        [Test]
        public void ChangeEnergy_UnitWithoutEnergy_DoesNothing()
        {
            var kit = AtTurnStart(k => k.Battle.ChangeEnergy(k.Unit(1), 1, k.Unit(0)));

            Assert.IsNull(kit.Unit(1).Energy);
            Assert.IsEmpty(Changes(kit));
        }

        [Test]
        public void ChangeEnergy_DeadUnit_DoesNothing()
        {
            var kit = new BattleTestKit(Setup(Player(),
                Enemy(0, unitType: UnitType.Boss, energy: E(3, 1, 0, 0)), Enemy(1)));
            kit.On(TriggerType.TurnStart, 0, () =>
            {
                kit.Kill(1);
                kit.Battle.ChangeEnergy(kit.Unit(1), 1, kit.Unit(0));
            });

            kit.Step();

            Assert.AreEqual(1, kit.Unit(1).Energy);
            Assert.IsEmpty(Changes(kit));
        }

        [Test]
        public void ChangeEnergy_AtBattleEnd_DoesNothing()
        {
            var kit = new BattleTestKit(Setup(Player(atk: 100, energy: E(3, 1, 0, 0)), Enemy(0, hp: 10)));
            var calls = 0;
            kit.Battle.Subscribe(TriggerType.BattleEnd, (t, u, s) =>
            {
                calls++;
                kit.Battle.ChangeEnergy(kit.Unit(0), 1, kit.Unit(0));
            });

            kit.Step();

            Assert.AreEqual(1, calls);
            Assert.AreEqual(1, kit.Unit(0).Energy);
            Assert.IsEmpty(Changes(kit));
        }

        [Test]
        public void ChangeEnergy_KeepsSource()
        {
            var kit = AtTurnStart(k => k.Battle.ChangeEnergy(k.Unit(0), 1, k.Unit(0), new SourceRef(SourceKind.Companion, 0)));

            var changed = kit.Battle.State.Events.Single(e => e.Type == EventType.EnergyChanged);
            Assert.AreEqual(SourceKind.Companion, changed.SourceRef.Value.Kind);
            Assert.AreEqual(0, changed.SourceRef.Value.Id);
        }

        [Test]
        public void ChangeEnergy_OutsideStep_Throws()
        {
            var kit = AtTurnStart(k => { });
            var text = BattleLogText.Write(kit.Battle.State);

            Assert.Throws<InvalidOperationException>(() => kit.Battle.ChangeEnergy(kit.Unit(0), 1, kit.Unit(0)));

            Assert.AreEqual(2, kit.Unit(0).Energy);
            Assert.AreEqual(text, BattleLogText.Write(kit.Battle.State));
        }

        [Test]
        public void ChangeEnergy_UnitOfOtherBattle_Throws()
        {
            var other = new BattleTestKit(Setup(Player(energy: E(3, 1, 0, 0)), Enemy(0)));

            var kit = AtTurnStart(k =>
            {
                Assert.Throws<ArgumentException>(() => k.Battle.ChangeEnergy(other.Unit(0), 1, k.Unit(0)));
                Assert.Throws<ArgumentException>(() => k.Battle.ChangeEnergy(k.Unit(0), 1, other.Unit(0)));
            });

            Assert.AreEqual(2, kit.Unit(0).Energy);
            Assert.AreEqual(1, other.Unit(0).Energy);
            Assert.IsEmpty(Changes(kit));
        }

        [TestCase(-1, 0, 0, 0, "EnergyMax")]
        [TestCase(3, -1, 0, 0, "initialEnergy")]
        [TestCase(3, 0, -1, 0, "EnergyGainPerTurn")]
        [TestCase(3, 0, 0, -1, "EnergyGainPerBasic")]
        [TestCase(3, 4, 0, 0, "initialEnergy")]
        public void InvalidEnergy_Throws(int max, int initial, int gainPerTurn, int gainPerAttack, string name)
        {
            AssertRejected(Setup(Player(energy: E(max, initial, gainPerTurn, gainPerAttack)), Enemy(0)), name);
        }

        [Test]
        public void PlayerWithoutEnergy_Throws()
        {
            var setup = Setup(Player(), Enemy(0));
            setup.Player.InitialEnergy = null;

            AssertRejected(setup, "initialEnergy");
        }

        [TestCase(StatType.EnergyMax)]
        [TestCase(StatType.EnergyGainPerTurn)]
        [TestCase(StatType.EnergyGainPerBasic)]
        public void EnergyStatOfUnitWithoutEnergy_Throws(StatType stat)
        {
            var setup = Setup(Player(), Enemy(0));
            setup.Enemies[0].BaseStats = Stats(changes: (stat, 1));

            AssertRejected(setup, stat.ToString());
        }

        [Test]
        public void BossWithoutEnergy_Throws() => AssertRejected(Setup(Player(), Enemy(0, unitType: UnitType.Boss)), "initialEnergy");

        [Test]
        public void EliteWithSkillWithoutEnergy_Throws()
        {
            AssertRejected(Setup(Player(), Enemy(0, unitType: UnitType.Elite, skills: Skill(1))), "initialEnergy");
        }

        [Test]
        public void NormalWithEnergy_Throws() => AssertRejected(Setup(Player(), Enemy(0, energy: E(3, 0, 0, 1))), "initialEnergy");

        [Test]
        public void EliteWithoutSkillWithEnergy_Throws()
        {
            AssertRejected(Setup(Player(), Enemy(0, unitType: UnitType.Elite, energy: E(3, 0, 0, 1))), "initialEnergy");
        }
    }
}
