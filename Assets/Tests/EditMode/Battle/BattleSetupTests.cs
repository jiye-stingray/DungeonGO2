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

        [TestCase(0, 1, 1, "Hp")]
        [TestCase(-1, 1, 1, "Hp")]
        [TestCase(1, 0, 1, "Atk")]
        [TestCase(1, -1, 1, "Atk")]
        [TestCase(1, 1, 0, "Spd")]
        [TestCase(1, 1, -1, "Spd")]
        public void NonPositiveStat_Throws(int hp, int atk, int spd, string field)
        {
            AssertRejected(Setup(Player(hp, atk, spd), Enemy(0)), field);
            AssertRejected(Setup(Player(), Enemy(0, hp, atk, spd)), field);
        }

        [TestCase(UnitType.Player)]
        [TestCase((UnitType)99)]
        public void EnemyOfOtherType_Throws(UnitType unitType)
        {
            var setup = Valid();
            setup.Enemies[0].UnitType = unitType;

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

        [TestCase("0", 1, "5", "defenseConstant")]
        [TestCase("-1", 1, "5", "defenseConstant")]
        [TestCase("100", 0, "5", "minDamage")]
        [TestCase("100", 1, "-0.1", "variancePercent")]
        [TestCase("100", 1, "100.1", "variancePercent")]
        public void DamageConfigOutOfRange_Throws(string defenseConstant, int minDamage, string variance, string field)
        {
            var exception = Assert.Throws<ArgumentException>(() => new DamageConfig(Number(defenseConstant), minDamage, Number(variance)));
            StringAssert.Contains(field, exception.Message);
        }

        [TestCase("0.1", "100")]
        [TestCase("100", "0")]
        public void DamageConfigAtTheEdge_IsAccepted(string defenseConstant, string variance)
        {
            var damage = new DamageConfig(Number(defenseConstant), 1, Number(variance));

            Assert.AreEqual(defenseConstant, damage.DefenseConstant.ToString());
            Assert.AreEqual(variance, damage.VariancePercent.ToString());
        }

        [Test]
        public void NullDamageConfig_Throws()
        {
            var setup = Valid();
            setup.Config.Damage = null;

            AssertRejected(setup, "damage");
        }

        [Test]
        public void NegativeInitialShield_Throws()
        {
            var setup = Valid();
            setup.Enemies[0].InitialShield = -1;

            AssertRejected(setup, "initialShield");
        }
    }
}
