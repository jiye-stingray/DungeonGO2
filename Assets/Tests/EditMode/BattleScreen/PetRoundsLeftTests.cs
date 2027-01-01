using NUnit.Framework;

namespace DungeonGO2.Tests.EditMode.BattleScreen
{
    /// <summary>패시브 칸의 펫 숫자는 다음 발동까지 남은 라운드다. N 라운드마다 라운드 끝에 발동하므로 발동하는 라운드에는 1 이다.</summary>
    public class PetRoundsLeftTests
    {
        [TestCase(0, 2, 2)]
        [TestCase(1, 2, 2)]
        [TestCase(2, 2, 1)]
        [TestCase(3, 2, 2)]
        [TestCase(1, 3, 3)]
        [TestCase(2, 3, 2)]
        [TestCase(3, 3, 1)]
        [TestCase(4, 3, 3)]
        [TestCase(6, 3, 1)]
        public void RoundsLeft_CountsDownToTheFiringRound(int round, int period, int expected)
        {
            Assert.AreEqual(expected, DungeonGO2.Battle.View.Screen.BattleScreen.RoundsLeft(round, period));
        }
    }
}
