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
    }
}
