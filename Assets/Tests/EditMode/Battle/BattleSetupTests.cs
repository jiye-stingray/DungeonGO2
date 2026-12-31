using System;
using System.Linq;
using DungeonGO2.Battle;
using NUnit.Framework;
using static DungeonGO2.Tests.EditMode.Battle.BattleTestKit;

namespace DungeonGO2.Tests.EditMode.Battle
{
    public class BattleSetupTests
    {
        private static BattleSetup Valid() => Setup(Player(), Enemy(0), Enemy(1));

        private static void AssertRejected(BattleSetup setup, string field)
        {
            var exception = Assert.Throws<ArgumentException>(() => new BattleSimulation(setup, new TemporaryBattleRules(5)));
            StringAssert.Contains(field, exception.Message);
        }

        [TestCase(0)]
        [TestCase(6)]
        public void EnemyCount_OutOfRange_Throws(int count)
        {
            AssertRejected(Setup(Player(), Enumerable.Range(0, count).Select(slot => Enemy(slot)).ToArray()), "enemies");
        }

        [TestCase(1)]
        [TestCase(5)]
        public void EnemyCount_InRange_IsAccepted(int count)
        {
            var kit = new BattleTestKit(Setup(Player(), Enumerable.Range(0, count).Select(slot => Enemy(slot)).ToArray()));

            Assert.AreEqual(count + 1, kit.Battle.State.Units.Count);
        }

        [Test]
        public void DuplicateSlot_Throws() => AssertRejected(Setup(Player(), Enemy(1), Enemy(1)), "slotIndex");

        [Test]
        public void NegativeSlot_Throws() => AssertRejected(Setup(Player(), Enemy(-1)), "slotIndex");

        [TestCase(0, 1, 1, "hp")]
        [TestCase(-1, 1, 1, "hp")]
        [TestCase(1, 0, 1, "atk")]
        [TestCase(1, -1, 1, "atk")]
        [TestCase(1, 1, 0, "spd")]
        [TestCase(1, 1, -1, "spd")]
        public void NonPositiveStat_Throws(int hp, int atk, int spd, string field)
        {
            AssertRejected(Setup(Player(hp, atk, spd), Enemy(0)), field);
            AssertRejected(Setup(Player(), Enemy(0, hp, atk, spd)), field);
        }

        [Test]
        public void EnemyOfTypePlayer_Throws()
        {
            var setup = Valid();
            setup.Enemies[0].UnitType = UnitType.Player;

            AssertRejected(setup, "unitType");
        }

        [Test]
        public void NullPlayer_Throws()
        {
            var setup = Valid();
            setup.Player = null;

            AssertRejected(setup, "player");
        }

        [Test]
        public void NullEnemyList_Throws()
        {
            var setup = Valid();
            setup.Enemies = null;

            AssertRejected(setup, "enemies");
        }

        [Test]
        public void NullEnemy_Throws()
        {
            var setup = Valid();
            setup.Enemies[1] = null;

            AssertRejected(setup, "enemies");
        }

        [Test]
        public void SpeedNotInOptions_Throws()
        {
            var setup = Valid();
            setup.Speed = 4;

            AssertRejected(setup, "speed");
        }

        [Test]
        public void EmptySpeedOptions_Throws()
        {
            var setup = Valid();
            setup.Config.SpeedOptions = new int[0];

            AssertRejected(setup, "speedOptions");
        }

        [TestCase(0)]
        [TestCase(-1)]
        public void NonPositiveMaxRounds_Throws(int value)
        {
            var setup = Valid();
            setup.Config.MaxRounds = value;

            AssertRejected(setup, "maxRounds");
        }

        [TestCase(0)]
        [TestCase(-1)]
        public void NonPositiveMaxEnemies_Throws(int value)
        {
            var setup = Valid();
            setup.Config.MaxEnemies = value;

            AssertRejected(setup, "maxEnemies");
        }

        [TestCase(-1)]
        [TestCase(101)]
        public void DamageSpreadOutOfRange_Throws(int value)
        {
            var exception = Assert.Throws<ArgumentException>(() => new TemporaryBattleRules(value));
            StringAssert.Contains("temporaryDamageSpreadPercent", exception.Message);
        }

        /// <summary>첫 플레이어 턴이 시작될 때 할 일을 넣고 그 턴까지 나아간다.</summary>
        private static BattleTestKit AtFirstTurn(BattleSetup setup, Action<BattleTestKit> action)
        {
            var kit = new BattleTestKit(setup);
            kit.On(TriggerType.TurnStart, 0, () => action(kit));
            kit.Step();
            return kit;
        }

        [Test]
        public void NegativeDamage_Throws()
        {
            Assert.Throws<ArgumentOutOfRangeException>(() =>
                AtFirstTurn(Valid(), kit => kit.Battle.ApplyDamage(kit.Unit(1), -1, kit.Unit(0))));
        }

        [Test]
        public void DamageOutsideStep_Throws()
        {
            var kit = new BattleTestKit(Valid());

            Assert.Throws<InvalidOperationException>(() => kit.Kill(1));
            kit.Step();
            var events = kit.Battle.State.Events.Count;
            Assert.Throws<InvalidOperationException>(() => kit.Kill(1));

            Assert.IsTrue(kit.Unit(1).IsAlive);
            Assert.AreEqual(events, kit.Battle.State.Events.Count);
        }

        [Test]
        public void StepInsideTrigger_Throws()
        {
            Assert.Throws<InvalidOperationException>(() => AtFirstTurn(Valid(), kit => kit.Battle.Step()));
        }

        [Test]
        public void StepInsideRule_Throws()
        {
            var kit = new BattleTestKit(Valid());
            kit.Rules.AfterResolve = (battle, actor) => battle.Step();

            Assert.Throws<InvalidOperationException>(() => kit.Step());
        }

        [Test]
        public void SubscribeAfterFirstStep_Throws()
        {
            var kit = new BattleTestKit(Valid());
            kit.Step();

            Assert.Throws<InvalidOperationException>(() => kit.Battle.Subscribe(TriggerType.TurnStart, (t, u, s) => { }));
        }

        [Test]
        public void SubscribeInsideTrigger_Throws()
        {
            Assert.Throws<InvalidOperationException>(() =>
                AtFirstTurn(Valid(), kit => kit.Battle.Subscribe(TriggerType.TurnStart, (t, u, s) => { })));
        }

        [Test]
        public void DamageWithUnitOfOtherBattle_Throws()
        {
            var other = new BattleTestKit(Valid());

            AtFirstTurn(Valid(), kit =>
            {
                Assert.Throws<ArgumentException>(() => kit.Battle.ApplyDamage(other.Unit(1), 1, kit.Unit(0)));
                Assert.Throws<ArgumentException>(() => kit.Battle.ApplyDamage(kit.Unit(1), 1, other.Unit(0)));

                Assert.AreEqual(1000, kit.Unit(1).CurrentHp);
                Assert.AreEqual(1000, other.Unit(1).CurrentHp);
                CollectionAssert.AreEqual(new[] { EventType.RoundStarted, EventType.TurnStarted }, kit.EventTypes());
            });
        }

        [Test]
        public void DamageWithoutActor_IsAccepted()
        {
            AtFirstTurn(Valid(), kit =>
            {
                kit.Battle.ApplyDamage(kit.Unit(1), 1, null);

                Assert.AreEqual(999, kit.Unit(1).CurrentHp);
                Assert.IsNull(kit.Battle.State.Events.Last().SourceRef);
            });
        }

        [Test]
        public void HugeDamage_IsClampedToInt()
        {
            var kit = new BattleTestKit(Setup(Player(atk: int.MaxValue), Enemy(0)), 5);

            kit.Step();

            var damaged = (DamagedPayload)kit.Battle.State.Events.Single(e => e.Type == EventType.Damaged).Payload;
            Assert.AreEqual(int.MaxValue, damaged.Amount);
        }

        [Test]
        public void TriggerException_StopsTheBattle()
        {
            var kit = new BattleTestKit(Valid());
            kit.On(TriggerType.BeforeAction, 0, () => throw new NotSupportedException());

            Assert.Throws<NotSupportedException>(() => kit.Step());
            var events = kit.Battle.State.Events.Count;

            Assert.Throws<InvalidOperationException>(() => kit.Step());
            Assert.Throws<InvalidOperationException>(() => kit.Kill(0));
            Assert.Throws<InvalidOperationException>(() => kit.Step());
            Assert.IsTrue(kit.Unit(0).IsAlive);
            Assert.AreEqual(events, kit.Battle.State.Events.Count);
        }

        [Test]
        public void RuleException_StopsTheBattle()
        {
            var kit = new BattleTestKit(Valid());
            kit.Rules.AfterResolve = (battle, actor) => throw new NotSupportedException();

            Assert.Throws<NotSupportedException>(() => kit.Step());

            Assert.Throws<InvalidOperationException>(() => kit.Step());
        }

        [Test]
        public void DamageToDeadUnit_ChangesNothing()
        {
            AtFirstTurn(Valid(), kit =>
            {
                kit.Kill(1);
                var events = kit.EventTypes();
                var log = kit.Log.ToArray();

                kit.Kill(1);
                kit.Rules.ResolveAction(kit.Battle, kit.Unit(0), ActionType.BasicAttack, new[] { kit.Unit(1) });

                Assert.AreEqual(0, kit.Unit(1).CurrentHp);
                CollectionAssert.AreEqual(events, kit.EventTypes());
                CollectionAssert.AreEqual(Sequence(log, "Resolve 0"), kit.Log);
                Assert.AreEqual(new BattleRandom(1).Next(), kit.Battle.Random.Next());
            });
        }

        [Test]
        public void DamageAfterEnd_ChangesNothing()
        {
            AtFirstTurn(Valid(), kit =>
            {
                kit.Kill(0);
                var events = kit.EventTypes();
                var log = kit.Log.ToArray();

                kit.Kill(1);
                kit.Rules.ResolveAction(kit.Battle, kit.Unit(0), ActionType.BasicAttack, new[] { kit.Unit(1) });

                Assert.AreEqual(1000, kit.Unit(1).CurrentHp);
                CollectionAssert.AreEqual(events, kit.EventTypes());
                CollectionAssert.AreEqual(Sequence(log, "Resolve 0"), kit.Log);
                Assert.AreEqual(new BattleRandom(1).Next(), kit.Battle.Random.Next());
            });
        }

        [Test]
        public void Companion_IsNotAUnit()
        {
            var setup = Valid();
            setup.Companions.Add(new CompanionSetup { Slot = 0, PetId = "pet_freya" });
            var kit = new BattleTestKit(setup);

            kit.Step();

            Assert.AreEqual(1, kit.Battle.State.Companions.Count);
            Assert.AreEqual(3, kit.Battle.State.Units.Count);
            CollectionAssert.AreEqual(new[] { 0, 1, 2 }, kit.Battle.State.TurnQueue);
        }

        [TestCase(SourceKind.Companion, 0)]
        [TestCase(SourceKind.Equipment, 3)]
        public void Damage_KeepsOwnerAndSource(SourceKind kind, int id)
        {
            AtFirstTurn(Valid(), kit =>
            {
                kit.Battle.ApplyDamage(kit.Unit(1), 1, kit.Unit(0), new SourceRef(kind, id));

                var damaged = kit.Battle.State.Events.Last();
                Assert.AreEqual(0, damaged.ActorId);
                Assert.AreEqual(kind, damaged.SourceRef.Value.Kind);
                Assert.AreEqual(id, damaged.SourceRef.Value.Id);
            });
        }

        [Test]
        public void Damage_WithoutSource_ReadsAsActorUnit()
        {
            AtFirstTurn(Valid(), kit =>
            {
                kit.Battle.ApplyDamage(kit.Unit(0), 1, kit.Unit(2));

                var damaged = kit.Battle.State.Events.Last();
                Assert.AreEqual(SourceKind.Unit, damaged.SourceRef.Value.Kind);
                Assert.AreEqual(2, damaged.SourceRef.Value.Id);
            });
        }
    }
}
