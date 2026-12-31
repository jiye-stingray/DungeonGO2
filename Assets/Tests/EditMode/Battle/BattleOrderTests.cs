using System.Linq;
using DungeonGO2.Battle;
using NUnit.Framework;
using static DungeonGO2.Tests.EditMode.Battle.BattleTestKit;

namespace DungeonGO2.Tests.EditMode.Battle
{
    public class BattleOrderTests
    {
        private static int[] TurnActors(BattleTestKit kit)
        {
            return kit.Battle.State.Events.Where(e => e.Type == EventType.TurnStarted).Select(e => e.ActorId.Value).ToArray();
        }

        [TestCase(0, 1, 2)]
        [TestCase(2, 0, 1)]
        public void Queue_SortsBySpdThenAllyThenSlot(int first, int second, int third)
        {
            var spds = new[] { 10, 15, 10 };
            var enemies = new[] { first, second, third }.Select(slot => Enemy(slot, spd: spds[slot])).ToArray();
            var kit = new BattleTestKit(Setup(Player(spd: 10), enemies));

            kit.Step();

            CollectionAssert.AreEqual(new[] { 2, 0, 1, 3 }, kit.Battle.State.TurnQueue);
        }

        [Test]
        public void Queue_PutsPlayerFirstEvenWithLargerSlot()
        {
            var player = Player(spd: 10);
            player.SlotIndex = 3;
            var kit = new BattleTestKit(Setup(player, Enemy(0, spd: 10), Enemy(1, spd: 10)));

            kit.Step();

            CollectionAssert.AreEqual(new[] { 0, 1, 2 }, kit.Battle.State.TurnQueue);
        }

        [Test]
        public void SpdChange_AppliesFromNextRound()
        {
            var kit = new BattleTestKit(Setup(Player(spd: 10), Enemy(0, spd: 8), Enemy(1, spd: 8)));
            kit.On(TriggerType.TurnStart, 1, () =>
            {
                if (kit.Battle.State.Round == 1) kit.Battle.AddModifier(kit.Unit(2), Flat(StatType.Spd, 91));
            });

            kit.Step();
            CollectionAssert.AreEqual(new[] { 0, 1, 2 }, kit.Battle.State.TurnQueue);

            kit.Step(3);
            Assert.AreEqual(99, kit.Unit(2).Stats[StatType.Spd].Whole);
            CollectionAssert.AreEqual(new[] { 2, 0, 1 }, kit.Battle.State.TurnQueue);
            CollectionAssert.AreEqual(new[] { 0, 1, 2, 2 }, TurnActors(kit));
        }

        [Test]
        public void DeadUnit_IsSkippedAndQueueIsKept()
        {
            var kit = new BattleTestKit(Setup(Player(atk: 10), Enemy(0, hp: 10, spd: 8), Enemy(1, spd: 8)));

            kit.Step();
            Assert.IsFalse(kit.Unit(1).IsAlive);
            CollectionAssert.AreEqual(new[] { 0, 1, 2 }, kit.Battle.State.TurnQueue);

            kit.Step(2);
            CollectionAssert.AreEqual(new[] { 0, 2 }, kit.Battle.State.TurnQueue);
            CollectionAssert.AreEqual(new[] { 0, 2, 0 }, TurnActors(kit));
        }
    }
}
