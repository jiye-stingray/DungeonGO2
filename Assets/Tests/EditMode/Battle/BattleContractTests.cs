using System;
using System.Linq;
using DungeonGO2.Battle;
using NUnit.Framework;
using static DungeonGO2.Tests.EditMode.Battle.BattleTestKit;

namespace DungeonGO2.Tests.EditMode.Battle
{
    /// <summary>밖에서 부르는 쪽과 트리거·규칙이 지켜야 하는 약속.</summary>
    public class BattleContractTests
    {
        private static BattleSetup Valid() => Setup(Player(), Enemy(0), Enemy(1));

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
        public void SwallowedTriggerException_StillStopsTheBattle()
        {
            var kit = new BattleTestKit(Valid());
            kit.On(TriggerType.UnitDied, 0, () => throw new NotSupportedException());
            kit.Battle.Subscribe(TriggerType.RoundStart, (t, u, s) =>
            {
                try { kit.Kill(0); }
                catch (NotSupportedException) { }
            });

            Assert.Throws<InvalidOperationException>(() => kit.Step());
            Assert.Throws<InvalidOperationException>(() => kit.Step());
        }

        [Test]
        public void RandomOutsideStep_Throws()
        {
            var kit = new BattleTestKit(Setup(Player(), Enemy(0)), 5);

            Assert.Throws<InvalidOperationException>(() =>
                kit.Rules.ResolveAction(kit.Battle, kit.Unit(0), ActionType.BasicAttack, new[] { kit.Unit(1) }));

            AtFirstTurn(Valid(), other => Assert.AreEqual(new BattleRandom(1).Next(), other.Battle.Random.Next()));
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
            Assert.AreEqual(kit.Unit(0).UnitId, kit.Battle.State.Companions[0].OwnerUnitId);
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
