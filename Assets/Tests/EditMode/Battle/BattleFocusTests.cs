using System;
using System.Linq;
using DungeonGO2.Battle;
using NUnit.Framework;
using static DungeonGO2.Tests.EditMode.Battle.BattleTestKit;

namespace DungeonGO2.Tests.EditMode.Battle
{
    /// <summary>포커스의 시작과 재설정, 탭, 포커스를 따르는 행동과 효과.</summary>
    public class BattleFocusTests
    {
        /// <summary>첫 입력을 기다리는 적 셋의 전투. 플레이어 스킬 번호는 목록 순으로 0 부터다.</summary>
        private static BattleTestKit Three(Action<BattleTestKit> subscribe = null, params SkillDef[] skills)
        {
            var player = Player(atk: 100, energy: new EnergySetup(3, 2, 0, 0), skills: skills);
            return Waiting(Setup(player, Enemy(0), Enemy(1), Enemy(2)), subscribe);
        }

        private static void Attack(BattleTestKit kit, ActionType action = ActionType.BasicAttack, int? skill = null)
        {
            Assert.IsTrue(kit.Battle.SubmitAction(action, skill));
            kit.Step();
        }

        /// <summary>적 턴을 지나 다음 플레이어 턴의 입력 대기까지.</summary>
        private static void NextPlayerTurn(BattleTestKit kit)
        {
            var result = StepResult.Advanced;
            while (result == StepResult.Advanced) result = kit.Step();
            Assert.AreEqual(StepResult.WaitingForInput, result);
        }

        private static void AssertFocus(BattleTestKit kit, int? unitId, FocusSource setBy)
        {
            Assert.AreEqual(unitId, kit.Battle.State.Focus.UnitId);
            Assert.AreEqual(setBy, kit.Battle.State.Focus.SetBy);
        }

        /// <summary>FocusChanged 를 순서대로 "이전>새 이유" 로.</summary>
        private static string[] Changes(BattleTestKit kit)
        {
            return kit.Battle.State.Events
                .Select(e => e.Payload)
                .OfType<FocusChangedPayload>()
                .Select(p => (p.FromUnitId?.ToString() ?? "-") + ">" + (p.ToUnitId?.ToString() ?? "-") + " " + p.Reason)
                .ToArray();
        }

        private static void AssertTapRejected(BattleTestKit kit, int unitId)
        {
            var before = kit.Snapshot();
            Assert.IsFalse(kit.Battle.SetFocus(unitId));
            Assert.AreEqual(before, kit.Snapshot());
        }

        private static void AssertAction(BattleTestKit kit, int[] requested, int[] resolved, TargetRule? rule,
            bool fallback = false, bool filter = false)
        {
            var last = kit.Resolved().Last();
            AssertResolved(last, requested, resolved, fallback, filter);
            Assert.AreEqual(rule, last.Rule, "rule");
        }

        [Test]
        public void Start_FocusesTheFrontSlotBeforeBattleStart()
        {
            var kit = new BattleTestKit(Setup(Player(), Enemy(2), Enemy(0), Enemy(1)));
            var calls = 0;
            kit.Battle.Subscribe(TriggerType.BattleStart, (t, u, s) =>
            {
                calls++;
                AssertFocus(kit, 1, FocusSource.Default);
            });

            kit.Step();

            Assert.AreEqual(1, calls);
            Assert.AreEqual(EventType.FocusChanged, kit.Battle.State.Events[0].Type);
            Assert.AreEqual("->1 Default", Changes(kit)[0]);
        }

        [Test]
        public void DeadTappedFocus_ResetsBeforeTheUnitDiedTrigger()
        {
            int? seen = null;
            var kit = Three(k =>
            {
                k.Battle.Subscribe(TriggerType.UnitDied, (t, u, s) => seen = k.Battle.State.Focus.UnitId);
                k.On(TriggerType.BeforeAction, 0, () => k.Kill(3));
            });
            kit.Battle.SetFocus(3);
            var before = kit.Battle.State.Events.Count;

            Attack(kit);

            CollectionAssert.AreEqual(
                new[] { EventType.ActionChosen, EventType.Damaged, EventType.UnitDied, EventType.FocusChanged },
                kit.EventTypes().Skip(before).Take(4));
            Assert.AreEqual("3>1 Default", Changes(kit).Last());
            Assert.AreEqual(1, seen);
            AssertFocus(kit, 1, FocusSource.Default);
        }

        [Test]
        public void DeadDefaultFocus_MovesToTheNextEnemy()
        {
            var kit = Three(k => k.On(TriggerType.BeforeAction, 0, () => k.Kill(1)));

            Attack(kit);

            CollectionAssert.AreEqual(new[] { "->1 Default", "1>2 Default" }, Changes(kit));
        }

        [Test]
        public void DeadOtherEnemy_KeepsTheFocus()
        {
            var kit = Three(k => k.On(TriggerType.BeforeAction, 0, () => k.Kill(2)));

            Attack(kit);

            CollectionAssert.AreEqual(new[] { "->1 Default" }, Changes(kit));
            AssertFocus(kit, 1, FocusSource.Default);
        }

        [Test]
        public void NextFocusKilledInUnitDied_MovesTwice()
        {
            var kit = Three(k =>
            {
                k.On(TriggerType.UnitDied, 1, () => k.Kill(2));
                k.On(TriggerType.BeforeAction, 0, () => k.Kill(1));
            });

            Attack(kit);

            CollectionAssert.AreEqual(new[] { "->1 Default", "1>2 Default", "2>3 Default" }, Changes(kit));
        }

        [Test]
        public void LastEnemyDead_ClearsTheFocusBeforeTheEnd()
        {
            var kit = new BattleTestKit(Setup(Player(atk: 100), Enemy(0, hp: 10)));

            kit.Step();

            var types = kit.EventTypes();
            CollectionAssert.AreEqual(new[] { EventType.UnitDied, EventType.FocusChanged, EventType.BattleEnded },
                types.Skip(types.Length - 3));
            Assert.AreEqual("1>- Default", Changes(kit).Last());
            AssertFocus(kit, null, FocusSource.Default);
        }

        [Test]
        public void PlayerDeath_KeepsTheFocus()
        {
            var kit = Three(k => k.On(TriggerType.BeforeAction, 0, () => k.Kill(0)));
            kit.Battle.SetFocus(2);

            Attack(kit);

            Assert.AreEqual(Result.Lose, kit.Battle.State.Result);
            CollectionAssert.AreEqual(new[] { "->1 Default", "1>2 PlayerTap" }, Changes(kit));
            AssertFocus(kit, 2, FocusSource.PlayerTap);
        }

        [Test]
        public void Tap_ChangesTheFocusAndKeepsWaiting()
        {
            var kit = Three();
            var before = kit.Battle.State.Events.Count;

            Assert.IsTrue(kit.Battle.SetFocus(3));

            AssertFocus(kit, 3, FocusSource.PlayerTap);
            Assert.AreEqual(before + 1, kit.Battle.State.Events.Count);
            Assert.AreEqual(StepResult.WaitingForInput, kit.Step());

            Assert.IsTrue(kit.Battle.SetFocus(2));

            AssertFocus(kit, 2, FocusSource.PlayerTap);
            CollectionAssert.AreEqual(new[] { "->1 Default", "1>3 PlayerTap", "3>2 PlayerTap" }, Changes(kit));
            Assert.IsEmpty(kit.PlayerChoices());
        }

        [Test]
        public void TappedFocus_LastsAcrossRounds()
        {
            var kit = Three();
            kit.Battle.SetFocus(3);
            Attack(kit);

            NextPlayerTurn(kit);
            Attack(kit);

            Assert.AreEqual(2, kit.Battle.State.Round);
            AssertFocus(kit, 3, FocusSource.PlayerTap);
            AssertAction(kit, new[] { 3 }, new[] { 3 }, TargetRule.Focus);
        }

        [Test]
        public void RejectedSkill_KeepsTheTapAndAllowsAnother()
        {
            var kit = Three(skills: Skill(3));
            kit.Battle.SetFocus(3);

            Assert.IsFalse(kit.Battle.SubmitAction(ActionType.Skill, 0));
            AssertFocus(kit, 3, FocusSource.PlayerTap);
            Assert.IsTrue(kit.Battle.SetFocus(2));
            Attack(kit);

            CollectionAssert.AreEqual(new[] { 2 }, kit.PlayerChoices()[0].TargetIds);
        }

        [Test]
        public void TapOnTheFocusedEnemy_ChangesNothing()
        {
            var kit = Three();
            var before = kit.Snapshot();

            Assert.IsTrue(kit.Battle.SetFocus(1));

            Assert.AreEqual(before, kit.Snapshot());
            AssertFocus(kit, 1, FocusSource.Default);
        }

        [TestCase(0)]
        [TestCase(-1)]
        [TestCase(99)]
        public void TapOnNoEnemy_IsRejected(int unitId)
        {
            AssertTapRejected(Three(), unitId);
        }

        [Test]
        public void TapOnDeadEnemy_IsRejected()
        {
            var kit = Three(k => k.On(TriggerType.TurnStart, 0, () => k.Kill(2)));

            AssertTapRejected(kit, 2);
        }

        [Test]
        public void TapBeforeTheFirstStep_IsRejected()
        {
            var setup = Setup(Player(), Enemy(0), Enemy(1));
            setup.AutoBattle = false;

            AssertTapRejected(new BattleTestKit(setup), 2);
        }

        [Test]
        public void TapAfterAnEnemyTurn_IsRejected()
        {
            var kit = Three();
            Attack(kit);
            kit.Step();

            AssertTapRejected(kit, 2);
        }

        [Test]
        public void TapInATrigger_IsRejected()
        {
            var calls = 0;
            Three(k => k.On(TriggerType.TurnStart, 0, () =>
            {
                calls++;
                AssertTapRejected(k, 2);
            }));

            Assert.AreEqual(1, calls);
        }

        [Test]
        public void TapInTheFilter_IsRejected()
        {
            var kit = Three();
            var calls = 0;
            kit.Rules.OnFilterTargets = (battle, actor) =>
            {
                calls++;
                AssertTapRejected(kit, 2);
            };

            Attack(kit);

            Assert.AreEqual(1, calls);
        }

        [Test]
        public void TapAfterTheAction_IsRejected()
        {
            var kit = Three();
            kit.Battle.SubmitAction(ActionType.BasicAttack);

            AssertTapRejected(kit, 2);
        }

        [Test]
        public void TapInAutoBattle_IsRejected()
        {
            var kit = Three();
            kit.Battle.SetAutoBattle(true);

            AssertTapRejected(kit, 2);
        }

        [Test]
        public void TapAfterTheEnd_IsRejected()
        {
            var kit = Waiting(Setup(Player(atk: 100), Enemy(0, hp: 10)));
            Attack(kit);

            AssertTapRejected(kit, 1);
        }

        [Test]
        public void TapAfterAnException_IsRejected()
        {
            var kit = Three();
            kit.Rules.OnFilterTargets = (battle, actor) => throw new NotSupportedException();
            kit.Battle.SubmitAction(ActionType.BasicAttack);
            Assert.Throws<NotSupportedException>(() => kit.Step());

            AssertTapRejected(kit, 2);
        }

        [TestCase(ActionType.BasicAttack, null)]
        [TestCase(ActionType.Skill, 0)]
        public void ManualSingleAction_HitsTheFocus(ActionType action, int? skill)
        {
            var kit = Three(skills: Skill(1));
            kit.Battle.SetFocus(3);

            Attack(kit, action, skill);

            AssertAction(kit, new[] { 3 }, new[] { 3 }, TargetRule.Focus);
            StringAssert.Contains("type=SingleEnemy rule=Focus requested=3 resolved=3\n", BattleLogText.Write(kit.Battle.State));
        }

        [Test]
        public void AutoBattleTurnedOnAfterTheInput_KeepsTheFocusForThatAction()
        {
            var kit = Three();
            kit.Battle.SetFocus(3);
            kit.Battle.SubmitAction(ActionType.BasicAttack);
            kit.Battle.SetAutoBattle(true);

            kit.Step();

            Assert.AreEqual(Chooser.Manual, kit.PlayerChoices()[0].ChosenBy);
            AssertAction(kit, new[] { 3 }, new[] { 3 }, TargetRule.Focus);

            while (kit.PlayerChoices().Length < 2) kit.Step();

            CollectionAssert.AreEqual(new[] { 1 }, kit.PlayerChoices()[1].TargetIds);
            Assert.AreEqual(TargetRule.Default, kit.Resolved().Last().Rule);
        }

        [TestCase(TargetType.AllEnemies, "1,2,3")]
        [TestCase(TargetType.LowestHpEnemy, "1")]
        [TestCase(TargetType.RandomEnemy, "3")]
        public void OtherTypes_IgnoreAndKeepTheFocus(TargetType type, string targets)
        {
            var kit = Three(skills: Skill(1, type));
            kit.Battle.SetFocus(2);

            Attack(kit, ActionType.Skill, 0);

            AssertAction(kit, Numbers(targets), Numbers(targets), null);
            AssertFocus(kit, 2, FocusSource.PlayerTap);
        }

        [Test]
        public void AutoBattle_IgnoresTheFocusAndManualUsesItAgain()
        {
            var kit = Three();
            kit.Battle.SetFocus(3);
            kit.Battle.SetAutoBattle(true);

            kit.Step();

            AssertAction(kit, new[] { 1 }, new[] { 1 }, TargetRule.Default);
            AssertFocus(kit, 3, FocusSource.PlayerTap);

            kit.Battle.SetAutoBattle(false);
            NextPlayerTurn(kit);
            Attack(kit);

            AssertAction(kit, new[] { 3 }, new[] { 3 }, TargetRule.Focus);
        }

        [Test]
        public void FocusDeadAtBeforeAction_FallsBackWithTheSameRule()
        {
            var kit = Three(k => k.On(TriggerType.BeforeAction, 0, () => k.Kill(3)));
            kit.Battle.SetFocus(3);

            Attack(kit);

            AssertAction(kit, new[] { 3 }, new[] { 1 }, TargetRule.Focus, fallback: true);
        }

        [Test]
        public void FilteredFocus_HitsTheFrontCandidateAndStays()
        {
            var kit = Three();
            kit.Rules.Filter = candidates => candidates.Where(unit => unit.UnitId != 3).ToArray();
            kit.Battle.SetFocus(3);

            Attack(kit);

            AssertAction(kit, new[] { 1 }, new[] { 1 }, TargetRule.Focus, filter: true);
            AssertFocus(kit, 3, FocusSource.PlayerTap);
        }

        [Test]
        public void DeadFilteredSubstitute_FallsBackToTheDefaultTarget()
        {
            var filtering = true;
            var kit = Three(k => k.On(TriggerType.BeforeAction, 0, () =>
            {
                filtering = false;
                k.Kill(1);
            }));
            kit.Battle.SetFocus(3);
            kit.Rules.Filter = candidates => candidates.Where(unit => !filtering || unit.UnitId != 3).ToArray();

            Attack(kit);

            AssertAction(kit, new[] { 1 }, new[] { 2 }, TargetRule.Focus, fallback: true);
        }

        [Test]
        public void MonsterSingleAttack_UsesTheDefaultRule()
        {
            var kit = Three();
            Attack(kit);

            kit.Step();

            AssertAction(kit, new[] { 0 }, new[] { 0 }, TargetRule.Default);
        }

        [TestCase(0, false, 3, TargetRule.Focus)]
        [TestCase(0, true, 1, TargetRule.Default)]
        [TestCase(1, false, 0, TargetRule.Default)]
        public void EffectSingleEnemy_FollowsTheOwnerAndAutoBattle(int owner, bool auto, int target, TargetRule rule)
        {
            TargetsResolvedPayload effect = null;
            var kit = Three(k => k.On(TriggerType.BeforeAction, 0, () =>
            {
                k.Battle.SelectTargets(k.Unit(owner), TargetType.SingleEnemy);
                effect = k.Resolved().Last();
            }));
            kit.Battle.SetFocus(3);
            kit.Battle.SetAutoBattle(auto);
            if (!auto) kit.Battle.SubmitAction(ActionType.BasicAttack);

            kit.Step();

            CollectionAssert.AreEqual(new[] { target }, effect.ResolvedIds);
            Assert.AreEqual(rule, effect.Rule);
        }

        /// <summary>대상을 하나씩 따로 고르는 스킬과, 행동 안팎의 모든 시점에서 때리는 패시브와 펫. 펫의 스킬이 0 번, 능동 스킬이 1 번이다.</summary>
        private static BattleSetup StrikingEverywhere()
        {
            var strike = new DamageEffect(1, targetType: TargetType.SingleEnemy);
            var player = Player(energy: new EnergySetup(3, 3, 0, 0), skills: new[]
            {
                Active(1, TargetType.SingleEnemy, "slash", new DamageEffect(1), new DamageEffect(1, 2, targetType: TargetType.SingleEnemy), new ApplyStatusEffect(Stun, targetType: TargetType.SingleEnemy)),
                Passive("attack", SkillTrigger.OnAttack, TargetType.SingleEnemy, strike),
                Passive("after", SkillTrigger.OnAfterAction, TargetType.SingleEnemy, strike),
                Passive("end", SkillTrigger.OnTurnEnd, TargetType.SingleEnemy, strike)
            });
            var setup = Setup(player, Enemy(0), Enemy(1));
            setup.Companions.Add(new CompanionSetup { PetId = "p", Skills = { Passive("pet", SkillTrigger.OnEveryNRounds, TargetType.SingleEnemy, new DamageEffect(1)) } });
            return setup;
        }

        /// <summary>플레이어가 고른 대상을 순서대로.</summary>
        private static string PlayerTargets(BattleTestKit kit)
        {
            return string.Join(" ", kit.Battle.State.Events.Where(e => e.Type == EventType.TargetsResolved && e.ActorId == 0).Select(e => ((TargetsResolvedPayload)e.Payload).ResolvedIds.Single()));
        }

        /// <summary>
        /// 행동 하나는 그 행동을 고른 쪽의 기준을 끝까지 쓴다. 행동이 끝난 뒤의 턴 끝 패시브와 펫은 그때의 자동전투 여부를 본다.
        /// </summary>
        [TestCase(false, "2 2 2 2 2 2 2")]
        [TestCase(true, "2 2 2 2 2 1 1")]
        public void ManualAction_KeepsTheFocusWhenAutoBattleIsTurnedOn(bool turnOn, string targets)
        {
            var kit = Waiting(StrikingEverywhere());
            kit.Battle.SetFocus(2);
            kit.Battle.SubmitAction(ActionType.Skill, 1);
            if (turnOn) kit.Battle.SetAutoBattle(true);
            while (kit.Battle.State.Round == 1) kit.Step();

            // 행동 전 패시브, 스킬, 대상을 따로 고르는 효과 둘, 행동 뒤 패시브, 턴 끝 패시브, 라운드 끝의 펫
            Assert.AreEqual(targets, string.Join(" ", PlayerTargets(kit).Split(' ').Take(7)));
        }

        [Test]
        public void AutoAction_KeepsTheFrontWhenAutoBattleIsTurnedOff()
        {
            var kit = Waiting(StrikingEverywhere(), k => k.On(TriggerType.BeforeAction, 0, () => k.Battle.SetAutoBattle(false)));
            kit.Battle.SetFocus(2);
            kit.Battle.SetAutoBattle(true);
            kit.Step(4);

            Assert.AreEqual("1 1 1 1 1 2 2", PlayerTargets(kit));
        }

        /// <summary>한 턴에 처음 낸 행동만 받고, 그 뒤에 자동전투를 켜도 그 행동을 한 번만 한다.</summary>
        [Test]
        public void OnlyTheFirstSubmission_IsUsed()
        {
            var kit = Waiting(StrikingEverywhere());
            kit.Battle.SetFocus(2);
            Assert.IsTrue(kit.Battle.SubmitAction(ActionType.Skill, 1));
            Assert.IsFalse(kit.Battle.SubmitAction(ActionType.BasicAttack));
            Assert.IsFalse(kit.Battle.SetFocus(1));
            kit.Battle.SetAutoBattle(true);
            kit.Step();

            Assert.AreEqual(1, kit.PlayerChoices().Length);
            Assert.AreEqual(Chooser.Manual, kit.PlayerChoices()[0].ChosenBy);
            Assert.AreEqual("status=0:status_stun", kit.Lines(EventType.StatusApplied).Single().Split(' ')[3]);
        }

        /// <summary>행동 전 구독이 묻는 대상과, 행동이 부른 처치 패시브도 그 행동의 기준을 쓴다.</summary>
        [Test]
        public void SubscriberAndKillPassive_UseTheRuleOfTheAction()
        {
            var reap = Passive("reap", SkillTrigger.OnKill, TargetType.SingleEnemy, new DamageEffect(1));
            var asked = 0;
            var kit = Waiting(Setup(Player(energy: new EnergySetup(3, 3, 0, 0), skills: new[] { Skill(1, TargetType.LowestHpEnemy), reap }), Enemy(0), Enemy(1, hp: 1), Enemy(2)),
                k => k.On(TriggerType.BeforeAction, 0, () => asked = k.Battle.SelectTargets(k.Unit(0), TargetType.SingleEnemy).NextHit()[0].UnitId));
            kit.Battle.SetFocus(3);
            kit.Battle.SubmitAction(ActionType.Skill, 0);
            kit.Battle.SetAutoBattle(true);
            kit.Step();

            Assert.AreEqual(3, asked);
            Assert.AreEqual("3 2 3", PlayerTargets(kit));
        }

        /// <summary>적의 행동 중에 발동한 플레이어의 패시브는 적의 기준이 아니라 포커스를 따른다.</summary>
        [Test]
        public void PassiveInAnEnemyAction_UsesTheFocus()
        {
            var answer = Passive("answer", SkillTrigger.OnHitTaken, TargetType.SingleEnemy, new DamageEffect(1));
            var kit = Waiting(Setup(Player(skills: answer), Enemy(0), Enemy(1)));
            kit.Battle.SetFocus(2);
            kit.Battle.SubmitAction(ActionType.BasicAttack);
            while (kit.Battle.State.Round == 1) kit.Step();

            Assert.AreEqual("2 2 2", PlayerTargets(kit));
        }
    }
}
