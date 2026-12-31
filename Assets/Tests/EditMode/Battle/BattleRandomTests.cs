using System;
using DungeonGO2.Battle;
using NUnit.Framework;

namespace DungeonGO2.Tests.EditMode.Battle
{
    public class BattleRandomTests
    {
        [Test]
        public void Next_SeedZero_MatchesSplitMix64()
        {
            var random = new BattleRandom(0);

            Assert.AreEqual(0xE220A8397B1DCDAFUL, random.Next());
            Assert.AreEqual(0x6E789E6AA1B965F4UL, random.Next());
            Assert.AreEqual(0x06C45D188009454FUL, random.Next());
        }

        [Test]
        public void Range_SeedZero_TakesRemainderFromMin()
        {
            var random = new BattleRandom(0);

            Assert.AreEqual(-4, random.Range(-5, 5));
            Assert.AreEqual(5, random.Range(-5, 5));
            Assert.AreEqual(-4, random.Range(-5, 5));
        }

        [Test]
        public void Range_MinLargerThanMax_ThrowsAndKeepsState()
        {
            var random = new BattleRandom(0);

            Assert.Throws<ArgumentException>(() => random.Range(1, 0));

            Assert.AreEqual(0xE220A8397B1DCDAFUL, random.Next());
        }
    }
}
