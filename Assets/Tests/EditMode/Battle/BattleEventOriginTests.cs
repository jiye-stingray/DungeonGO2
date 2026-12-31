using System.Collections.Generic;
using System.Linq;
using DungeonGO2.Battle;
using NUnit.Framework;
using static DungeonGO2.Tests.EditMode.Battle.BattleTestKit;

namespace DungeonGO2.Tests.EditMode.Battle
{
    /// <summary>이벤트가 어느 발동의 몇 번째 효과, 몇 번째 히트에서 났는가. 플레이어는 유닛 0 이고 먼저 움직인다.</summary>
    public class BattleEventOriginTests
    {
        private static readonly EventType[] Outcomes =
        {
            EventType.Damaged, EventType.Miss, EventType.Healed, EventType.ShieldChanged, EventType.ShieldBroken, EventType.UnitDied,
            EventType.StatusApplied, EventType.StatusTicked, EventType.StatusExpired, EventType.StatusRemoved, EventType.StatChanged,
            EventType.TargetsResolved
        };

        private static UnitSetup Hero(params SkillDef[] skills) => Player(1000, 100, 10, new EnergySetup(3, 3, 0, 0), skills);

        private static SkillDef Counter() => new SkillDef("counter", SkillTrigger.OnHitTaken, TargetType.Attacker, new[] { new DamageEffect(10) });

        /// <summary>발동 하나의 이벤트를 "종류 대상 효과/히트" 로 적는다. 발동 번호는 비교하지 않는다.</summary>
        private static string[] Lines(IEnumerable<BattleEvent> events)
        {
            return events.Select(e => e.Type + " " + e.TargetId + " " + e.Origin.Effect + "/" + e.Origin.Hit).ToArray();
        }

        private static IEnumerable<BattleEvent> Of(BattleTestKit kit, int activationId) => kit.Battle.State.Events.Where(e => e.Origin?.ActivationId == activationId);

        private static BattleEvent First(BattleTestKit kit, EventType type, int actorId) => kit.Battle.State.Events.First(e => e.Type == type && e.ActorId == actorId);

        [Test]
        public void SkillWithSeveralEffects_TagsEachEffectAndHit_AndKeepsPassivesApart()
        {
            var mix = Active(1, TargetType.AllEnemies, "mix",
                new DamageEffect(10, 2),
                new HealEffect(maxHpPercent: 1, targetType: TargetType.Self),
                new DamageEffect(10, 3, targetType: TargetType.LowestHpEnemy));
            var spark = Passive("spark", SkillTrigger.OnAttack, TargetType.AllEnemies, new DamageEffect(5));
            var kit = UseFirstSkill(Setup(Hero(mix, spark), Enemy(0, hp: 5000, skills: Counter()), Enemy(1, hp: 4000)));

            var chosen = First(kit, EventType.ActionChosen, 0);
            var action = chosen.Origin;
            Assert.AreEqual(ActivationKind.Action, action.Kind);
            Assert.AreEqual(0, action.SkillInstanceId);
            Assert.IsNull(action.ParentId);
            Assert.IsNull(action.Effect);

            var sparked = kit.Battle.State.Events.Single(e => e.Type == EventType.PassiveTriggered && e.ActorId == 0).Origin;
            Assert.AreEqual(ActivationKind.Passive, sparked.Kind);
            Assert.AreEqual(SkillTrigger.OnAttack, sparked.PassiveTrigger);
            Assert.AreEqual(1, sparked.SkillInstanceId);
            Assert.AreEqual(action.ActivationId, sparked.ParentId);
            CollectionAssert.AreEqual(
                new[] { "PassiveTriggered  /", "TargetsResolved  /", "Damaged 1 0/0", "Damaged 2 0/0" },
                Lines(Of(kit, sparked.ActivationId)));

            // 효과 2 는 히트마다 가장 낮은 적을 다시 고른다.
            var own = Of(kit, action.ActivationId).Where(e => e.Type != EventType.EnergyChanged).ToArray();
            CollectionAssert.AreEqual(
                new[]
                {
                    "ActionChosen  /", "TargetsResolved  /", "Damaged 1 0/0", "Damaged 2 0/0", "Damaged 1 0/1", "Damaged 2 0/1",
                    "TargetsResolved  1/", "Healed 0 1/", "TargetsResolved  2/", "Damaged 2 2/0", "Damaged 2 2/1", "Damaged 2 2/2"
                },
                Lines(own));

            // 반격은 행동의 첫 히트가 부른 발동이고, 자기 피해를 따로 갖는다.
            var countered = kit.Battle.State.Events.Single(e => e.Type == EventType.PassiveTriggered && e.ActorId == 1).Origin;
            Assert.AreEqual(SkillTrigger.OnHitTaken, countered.PassiveTrigger);
            Assert.AreEqual(action.ActivationId, countered.ParentId);
            CollectionAssert.AreEqual(new[] { "PassiveTriggered  /", "TargetsResolved  /", "Damaged 0 0/0" }, Lines(Of(kit, countered.ActivationId)));
            var firstHit = kit.Battle.State.Events.First(e => e.Type == EventType.Damaged && e.Origin.ActivationId == action.ActivationId);
            Assert.Less(firstHit.Seq, kit.Battle.State.Events.First(e => e.Origin?.ActivationId == countered.ActivationId).Seq);
        }

        /// <summary>패시브는 스킬의 대상을 처음 필요한 효과에서 고른다. 그 고름은 효과 번호가 없어 앞 효과가 따로 고른 것과 갈린다.</summary>
        [Test]
        public void SkillTargetsPickedLate_HaveNoEffect_AndEffectTargetsKeepTheirEffect()
        {
            var cheer = Passive("cheer", SkillTrigger.OnAttack, TargetType.AllEnemies,
                new HealEffect(maxHpPercent: 1, targetType: TargetType.Self),
                new DamageEffect(5));
            var kit = new BattleTestKit(Setup(Player(1000, 100, skills: cheer), Enemy(0, hp: 5000), Enemy(1, hp: 5000)));
            kit.Step();

            var cheered = kit.Battle.State.Events.Single(e => e.Type == EventType.PassiveTriggered).Origin;
            CollectionAssert.AreEqual(
                new[] { "PassiveTriggered  /", "TargetsResolved  0/", "Healed 0 0/", "TargetsResolved  /", "Damaged 1 1/0", "Damaged 2 1/0" },
                Lines(Of(kit, cheered.ActivationId)));
        }

        [Test]
        public void BasicAttack_IsEffectZeroHitZero_AndItsEnergyIsOutsideTheEffect()
        {
            var player = Player(1000, 100, 10, new EnergySetup(3, 0, 0, 1));
            var kit = new BattleTestKit(Setup(player, Enemy(0, hp: 5000)));
            kit.Step();

            var action = First(kit, EventType.ActionChosen, 0).Origin;
            Assert.IsNull(action.SkillInstanceId);
            CollectionAssert.AreEqual(
                new[] { "ActionChosen  /", "TargetsResolved  /", "Damaged 1 0/0", "EnergyChanged 0 /" },
                Lines(Of(kit, action.ActivationId)));
        }

        [Test]
        public void StatusTickAndExpiry_AreActivationsOfTheStatus()
        {
            var mark = Active(1, TargetType.SingleEnemy, "mark",
                new ApplyStatusEffect(Burn),
                new ShieldEffect(maxHpPercent: 10, durationTurns: 1, targetType: TargetType.Self));
            var kit = UseFirstSkill(Setup(Hero(mark), Enemy(0, hp: 5000)));
            while (kit.Step() != StepResult.WaitingForInput) { }
            Assert.IsTrue(kit.Battle.SubmitAction(ActionType.BasicAttack));
            kit.Step();
            var events = kit.Battle.State.Events;

            var burn = (StatusAppliedPayload)events.First(e => e.Type == EventType.StatusApplied && e.TargetId == 1).Payload;
            var ticked = events.First(e => e.Type == EventType.StatusTicked).Origin;
            Assert.AreEqual(ActivationKind.Status, ticked.Kind);
            Assert.AreEqual(burn.InstanceId, ticked.StatusInstanceId);
            Assert.AreEqual(0, ticked.SkillInstanceId);
            Assert.IsNull(ticked.ParentId);
            Assert.IsNull(ticked.Effect);
            Assert.IsNull(ticked.Hit);

            var expired = events.First(e => e.Type == EventType.StatusExpired && e.TargetId == 0);
            Assert.AreEqual(ActivationKind.Status, expired.Origin.Kind);
            Assert.AreEqual(((StatusExpiredPayload)expired.Payload).InstanceId, expired.Origin.StatusInstanceId);
            var taken = Of(kit, expired.Origin.ActivationId).Single(e => e.Type == EventType.ShieldChanged);
            Assert.Less(((ShieldChangedPayload)taken.Payload).Applied, 0);
        }

        [Test]
        public void Subscriber_IsATriggerActivationInsideTheAction()
        {
            var kit = new BattleTestKit(Setup(Player(1000, 100), Enemy(0, hp: 5000)));
            kit.On(TriggerType.BeforeAction, 0, () => kit.DealPiercing(1, 7, 0));
            kit.Step();

            var action = First(kit, EventType.ActionChosen, 0).Origin;
            var poked = kit.Battle.State.Events.First(e => e.Type == EventType.Damaged && e.Origin.Kind == ActivationKind.Trigger).Origin;
            Assert.AreEqual(TriggerType.BeforeAction, poked.CallbackTrigger);
            Assert.AreEqual(action.ActivationId, poked.ParentId);
            Assert.IsNull(poked.SkillInstanceId);
            Assert.IsNull(poked.Effect);
        }

        [Test]
        public void RoundAndTurnProgress_HaveNoOrigin()
        {
            var kit = new BattleTestKit(Setup(Player(energy: new EnergySetup(3, 0, 1, 0)), Enemy(0)));
            kit.Step();

            foreach (var e in kit.Battle.State.Events.Where(e => e.Type == EventType.RoundStarted || e.Type == EventType.TurnStarted || e.Type == EventType.FocusChanged))
            {
                Assert.IsNull(e.Origin, e.Type.ToString());
            }

            Assert.IsNull(kit.Battle.State.Events.First(e => e.Type == EventType.EnergyChanged).Origin, "turn energy");
        }

        /// <summary>데이터 파일의 모든 판에서: 결과 이벤트는 발동을 갖고, 행동과 패시브는 첫 이벤트로 자신을 알리며, 피해는 효과와 히트를 갖는다.</summary>
        [TestCaseSource(typeof(BattleReplayTests), nameof(BattleReplayTests.DataBattles))]
        public void EveryBattleFile_GivesEveryOutcomeAnOrigin(string file, int seed)
        {
            var setup = BattleDataFile.Battle(file);
            setup.Seed = seed;
            var kit = new BattleTestKit(setup);
            while (kit.Step() != StepResult.Ended) { }
            var events = kit.Battle.State.Events;

            foreach (var e in events.Where(e => Outcomes.Contains(e.Type) || e.Type == EventType.PassiveTriggered || e.Type == EventType.ActionChosen))
            {
                Assert.IsNotNull(e.Origin, e.Seq + " " + e.Type);
            }

            foreach (var group in events.Where(e => e.Origin != null).GroupBy(e => e.Origin.ActivationId))
            {
                var first = group.First();
                var opener = first.Origin.Kind == ActivationKind.Action ? EventType.ActionChosen
                    : first.Origin.Kind == ActivationKind.Passive ? EventType.PassiveTriggered : (EventType?)null;
                if (opener.HasValue)
                {
                    Assert.AreEqual(opener, first.Type, "activation " + group.Key);
                    Assert.AreEqual(1, group.Count(e => e.Type == opener), "activation " + group.Key);
                }

                Assert.AreEqual(1, group.Select(e => (e.Origin.Kind, e.Origin.ParentId, e.Origin.SkillInstanceId, e.Origin.StatusInstanceId)).Distinct().Count());
            }

            foreach (var e in events.Where(e => (e.Type == EventType.Damaged || e.Type == EventType.Miss)
                && (e.Origin.Kind == ActivationKind.Action || e.Origin.Kind == ActivationKind.Passive)))
            {
                Assert.IsNotNull(e.Origin.Effect, e.Seq + " effect");
                Assert.IsNotNull(e.Origin.Hit, e.Seq + " hit");
            }
        }
    }
}
