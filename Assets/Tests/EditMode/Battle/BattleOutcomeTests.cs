using System.Linq;
using DungeonGO2.Battle;
using NUnit.Framework;
using static DungeonGO2.Tests.EditMode.Battle.BattleTestKit;

namespace DungeonGO2.Tests.EditMode.Battle
{
    public class BattleOutcomeTests
    {
        /// <summary>플레이어가 유닛 1을 치는 판정까지의 기록.</summary>
        private static readonly string[] PlayerAttack =
        {
            "BattleStart", "RoundStart", "TurnStart 0", "FilterTargets 0",
            "BeforeAction 0"
        };

        private static void AssertEnded(BattleTestKit kit, Result result, EndReason reason)
        {
            Assert.AreEqual(result, kit.Battle.State.Result);
            Assert.AreEqual(reason, kit.Battle.State.EndReason);
            Assert.AreEqual(EventType.BattleEnded, kit.Battle.State.Events.Last().Type);
        }

        [Test]
        public void MonsterKillsPlayer_LosesAtOnce()
        {
            var kit = new BattleTestKit(Setup(Player(hp: 10), Enemy(0, atk: 100, spd: 20), Enemy(1)));

            Assert.AreEqual(StepResult.Ended, kit.Step());

            CollectionAssert.AreEqual(
                Sequence("BattleStart", "RoundStart", "TurnStart 1", "FilterTargets 1",
                    "BeforeAction 1", "UnitDied 0", "BattleEnd"),
                kit.Log);
            AssertEnded(kit, Result.Lose, EndReason.PlayerDied);
        }

        [Test]
        public void PlayerKillsLastEnemy_WinsAfterAfterAction()
        {
            var kit = new BattleTestKit(Setup(Player(atk: 100), Enemy(0, hp: 10)));

            Assert.AreEqual(StepResult.Ended, kit.Step());

            CollectionAssert.AreEqual(Sequence(PlayerAttack, "UnitDied 1", "AfterAction 0", "BattleEnd"), kit.Log);
            AssertEnded(kit, Result.Win, EndReason.EnemiesDefeated);
        }

        [Test]
        public void LastEnemyDiesAtRoundStart_WinsAndSkipsLaterSubscribers()
        {
            var kit = new BattleTestKit(Setup(Player(), Enemy(0)));
            kit.Battle.Subscribe(TriggerType.RoundStart, (t, u, s) => kit.Kill(1));
            kit.Battle.Subscribe(TriggerType.RoundStart, (t, u, s) => kit.Log.Add("late"));

            Assert.AreEqual(StepResult.Ended, kit.Step());

            CollectionAssert.AreEqual(Sequence("BattleStart", "RoundStart", "UnitDied 1", "BattleEnd"), kit.Log);
            AssertEnded(kit, Result.Win, EndReason.EnemiesDefeated);
        }

        [Test]
        public void ReflectOnLastKill_Loses()
        {
            var kit = new BattleTestKit(Setup(Player(atk: 100), Enemy(0, hp: 10)));
            kit.On(TriggerType.UnitDied, 1, () => kit.Kill(0));

            kit.Step();

            CollectionAssert.AreEqual(Sequence(PlayerAttack, "UnitDied 1", "UnitDied 0", "BattleEnd"), kit.Log);
            AssertEnded(kit, Result.Lose, EndReason.PlayerDied);
        }

        [Test]
        public void AfterActionDamageOnLastKill_Loses()
        {
            var kit = new BattleTestKit(Setup(Player(atk: 100), Enemy(0, hp: 10)));
            kit.On(TriggerType.AfterAction, 0, () => kit.Kill(0));

            kit.Step();

            CollectionAssert.AreEqual(
                Sequence(PlayerAttack, "UnitDied 1", "AfterAction 0", "UnitDied 0", "BattleEnd"),
                kit.Log);
            AssertEnded(kit, Result.Lose, EndReason.PlayerDied);
        }

        [Test]
        public void SecondUnitDiedSubscriberKillsPlayer_Loses()
        {
            var kit = new BattleTestKit(Setup(Player(hp: 100), Enemy(0, spd: 20)));
            kit.On(TriggerType.TurnStart, 1, () => kit.Kill(1));
            kit.On(TriggerType.UnitDied, 1, () => kit.DealPiercing(0, 60, 1));
            kit.On(TriggerType.UnitDied, 1, () => kit.DealPiercing(0, 60, 1));

            kit.Step();

            CollectionAssert.AreEqual(
                Sequence("BattleStart", "RoundStart", "TurnStart 1", "UnitDied 1", "UnitDied 0", "BattleEnd"),
                kit.Log);
            AssertEnded(kit, Result.Lose, EndReason.PlayerDied);
        }

        [Test]
        public void UnitDied_NamesTheKiller()
        {
            var seen = "";
            var kit = Waiting(Setup(Player(atk: 5000), Enemy(0), Enemy(1)),
                k => k.Battle.Subscribe(TriggerType.UnitDied, (type, unit, source) => seen += unit.UnitId + " by " + source.UnitId));
            kit.Battle.SubmitAction(ActionType.BasicAttack);
            kit.Step();

            Assert.AreEqual("1 by 0", seen);
        }

        [Test]
        public void RoundLimit_Loses()
        {
            var setup = Setup(Player(), Enemy(0));
            setup.Config.MaxRounds = 2;
            var kit = new BattleTestKit(setup);

            Assert.AreEqual(StepResult.Ended, kit.Step(5));

            CollectionAssert.AreEqual(
                Sequence("BattleStart", "RoundStart", Turn(0), Turn(1), "RoundEnd",
                    "RoundStart", Turn(0), Turn(1), "RoundEnd", "BattleEnd"),
                kit.Log);
            AssertEnded(kit, Result.Lose, EndReason.RoundLimit);
            Assert.AreEqual(2, kit.Battle.State.Round);
        }

        [Test]
        public void DamageInBattleEnd_IsIgnored()
        {
            var kit = new BattleTestKit(Setup(Player(atk: 100), Enemy(0, hp: 10)));
            var seen = Result.None;
            var eventsAtEnd = 0;
            kit.Battle.Subscribe(TriggerType.BattleEnd, (t, u, s) =>
            {
                seen = kit.Battle.State.Result;
                eventsAtEnd = kit.Battle.State.Events.Count;
                kit.DealPiercing(0, 99999, 1);
            });

            kit.Step();

            Assert.AreEqual(Result.Win, seen);
            Assert.AreEqual(1000, kit.Unit(0).CurrentHp);
            Assert.AreEqual(eventsAtEnd + 1, kit.Battle.State.Events.Count);
            CollectionAssert.AreEqual(Sequence(PlayerAttack, "UnitDied 1", "AfterAction 0", "BattleEnd"), kit.Log);
            AssertEnded(kit, Result.Win, EndReason.EnemiesDefeated);
        }
    }
}
