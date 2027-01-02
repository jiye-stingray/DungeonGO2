using System;
using System.Collections.Generic;
using System.Linq;
using DungeonGO2.Battle;
using NUnit.Framework;
using static DungeonGO2.Tests.EditMode.Battle.BattleTestKit;

namespace DungeonGO2.Tests.EditMode.Battle
{
    /// <summary>패시브가 언제, 누구에게, 몇 번 발동하는가. 플레이어는 유닛 0 이고 먼저 움직인다.</summary>
    public class BattlePassiveTests
    {
        /// <summary>눈에 보이지만 전투를 바꾸지 않는 효과.</summary>
        private static readonly EffectDef Mark = new HealEffect(maxHpPercent: 1, targetType: TargetType.Self);
        private static readonly EffectDef Strike = new DamageEffect(10);

        private static SkillDef Counter(int coef = 10, int max = 1, int chance = 100, string id = "counter")
        {
            return new SkillDef(id, SkillTrigger.OnHitTaken, TargetType.Attacker, new[] { new DamageEffect(coef) }, chance: chance, maxTriggersPerTurn: max);
        }

        private static SkillDef On(SkillTrigger trigger, string id = "p", int? param = null, int max = 1, int chance = 100, params EffectDef[] effects)
        {
            return new SkillDef(id, trigger, TargetType.Self, effects.Length == 0 ? new[] { Mark } : effects, triggerParam: param, chance: chance, maxTriggersPerTurn: max);
        }

        private static BattleTestKit Auto(params UnitSetup[] units) => new BattleTestKit(Setup(units[0], units.Skip(1).ToArray()));

        /// <summary>패시브 발동과 그 앞뒤에 볼 이벤트의 순서.</summary>
        private static string[] Around(BattleTestKit kit, params EventType[] others)
        {
            return kit.Battle.State.Events.Where(e => e.Type == EventType.PassiveTriggered || others.Contains(e.Type)).Select(e => e.Type + " " + e.ActorId).ToArray();
        }

        // ---- 트리거 표

        [Test]
        public void OnBattleStart_FiresOnceForEveryUnitBeforeTheFirstRound()
        {
            var kit = Auto(Player(skills: On(SkillTrigger.OnBattleStart, "a")), Enemy(1, skills: On(SkillTrigger.OnBattleStart, "c")), Enemy(0, skills: On(SkillTrigger.OnBattleStart, "b")));
            kit.Step(6);

            CollectionAssert.AreEqual(new[] { "0 a", "1 b", "2 c" }, kit.Fired());
            CollectionAssert.AreEqual(
                new[] { EventType.FocusChanged, EventType.PassiveTriggered, EventType.TargetsResolved, EventType.Healed },
                kit.EventTypes().Take(4));
            Assert.Greater(Array.IndexOf(kit.EventTypes(), EventType.RoundStarted), Array.LastIndexOf(kit.EventTypes(), EventType.PassiveTriggered));
        }

        [Test]
        public void OnRoundStart_FiresEveryRound()
        {
            var kit = Auto(Player(skills: On(SkillTrigger.OnRoundStart)), Enemy(0, skills: On(SkillTrigger.OnRoundStart, "q")));
            kit.Step(5);

            CollectionAssert.AreEqual(
                new[] { "RoundStarted ", "PassiveTriggered 0", "PassiveTriggered 1", "TurnStarted 0", "TurnStarted 1", "RoundStarted ", "PassiveTriggered 0", "PassiveTriggered 1" },
                Around(kit, EventType.RoundStarted, EventType.TurnStarted).Take(8));
        }

        [Test]
        public void OnTurnStart_AndOnTurnEnd_AreForTheOwnTurn()
        {
            var kit = Auto(Player(skills: new[] { On(SkillTrigger.OnTurnEnd, "end"), On(SkillTrigger.OnTurnStart, "start") }), Enemy(0, skills: On(SkillTrigger.OnTurnStart, "e")));
            kit.Step(3);

            CollectionAssert.AreEqual(new[] { "0 start", "0 end", "1 e", "0 start", "0 end" }, kit.Fired());
            CollectionAssert.AreEqual(new[] { "TurnStarted 0", "PassiveTriggered 0", "ActionChosen 0", "PassiveTriggered 0", "TurnStarted 1", "PassiveTriggered 1", "ActionChosen 1" },
                Around(kit, EventType.TurnStarted, EventType.ActionChosen).Take(7));
        }

        /// <summary>시점의 구독이 먼저이고 패시브가 뒤다. 턴 종료만 반대다.</summary>
        [TestCase(SkillTrigger.OnBattleStart, TriggerType.BattleStart, false)]
        [TestCase(SkillTrigger.OnRoundStart, TriggerType.RoundStart, false)]
        [TestCase(SkillTrigger.OnEveryNRounds, TriggerType.RoundEnd, false)]
        [TestCase(SkillTrigger.OnTurnStart, TriggerType.TurnStart, false)]
        [TestCase(SkillTrigger.OnAttack, TriggerType.BeforeAction, false)]
        [TestCase(SkillTrigger.OnAfterAction, TriggerType.AfterAction, false)]
        [TestCase(SkillTrigger.OnTurnEnd, TriggerType.TurnEnd, true)]
        public void PassiveRuns_AfterTheSubscribersExceptAtTurnEnd(SkillTrigger trigger, TriggerType moment, bool passiveFirst)
        {
            var kit = Auto(Player(skills: Passive("p", trigger, TargetType.Self, Mark)), Enemy(0));
            var fired = -1;
            kit.Battle.Subscribe(moment, (type, unit, source) =>
            {
                if (fired < 0) fired = kit.Fired().Length;
            });
            kit.Step(trigger == SkillTrigger.OnEveryNRounds ? 3 : 1);

            Assert.AreEqual(passiveFirst ? 1 : 0, fired);
            Assert.AreEqual(1, kit.Fired().Length);
        }

        [Test]
        public void OnAttack_ComesBeforeTheHitAndReachesItsTarget()
        {
            var weaken = new SkillDef("weaken", SkillTrigger.OnAttack, TargetType.ActionTarget, new[] { new StatModEffect(new StatChange(StatType.DmgTaken, ModifierKind.Flat, 50)) });
            var kit = Waiting(Setup(Player(atk: 100, skills: weaken), Enemy(0), Enemy(1)));
            kit.Battle.SetFocus(2);
            kit.Battle.SubmitAction(ActionType.BasicAttack);
            kit.Step();

            CollectionAssert.AreEqual(new[] { "ActionChosen 0", "PassiveTriggered 0", "StatChanged 0", "Damaged 0" }, Around(kit, EventType.ActionChosen, EventType.StatChanged, EventType.Damaged));
            Assert.AreEqual(850, kit.Unit(2).CurrentHp);
            Assert.AreEqual(1000, kit.Unit(1).CurrentHp);
        }

        [Test]
        public void OnAttack_ReachesEveryTargetOfTheAction()
        {
            var weaken = new SkillDef("weaken", SkillTrigger.OnAttack, TargetType.ActionTarget, new[] { new StatModEffect(new StatChange(StatType.DmgTaken, ModifierKind.Flat, 5)) });
            var kit = UseFirstSkill(Setup(Player(energy: new EnergySetup(3, 1, 0, 0), skills: new[] { Skill(1, TargetType.AllEnemies), weaken }), Enemy(0), Enemy(1)));

            Assert.AreEqual(2, kit.Lines(EventType.StatChanged).Length);
        }

        [TestCase(true, true)]
        [TestCase(false, false)]
        public void OnAttack_IsForDamagingActionsEvenWhenTheyMiss(bool damaging, bool fires)
        {
            var skill = Skill(1, damaging ? TargetType.SingleEnemy : TargetType.Self);
            var setup = WithZeroAccuracy(Setup(Player(energy: new EnergySetup(3, 1, 0, 0), skills: new[] { skill, On(SkillTrigger.OnAttack), On(SkillTrigger.OnAfterAction, "after") }), Enemy(0)));

            CollectionAssert.AreEqual(fires ? new[] { "0 p", "0 after" } : new[] { "0 after" }, UseFirstSkill(setup).Fired());
        }

        /// <summary>대상이 먼저 죽어 행동이 다른 적에게 가면, 앞의 트리거에는 대상이 없고 뒤의 트리거는 바뀐 대상을 받는다.</summary>
        [Test]
        public void ActionTarget_FollowsTheRetargetedAction()
        {
            SkillDef Slow(SkillTrigger trigger) => new SkillDef(trigger.ToString(), trigger, TargetType.ActionTarget, new[] { new StatModEffect(new StatChange(StatType.Spd, ModifierKind.Flat, -1)) });
            var kit = Auto(Player(skills: new[] { Slow(SkillTrigger.OnAttack), Slow(SkillTrigger.OnAfterAction) }), Enemy(0), Enemy(1));
            kit.On(TriggerType.BeforeAction, 0, () => kit.Kill(1));
            kit.Step();

            CollectionAssert.AreEqual(new[] { "", "2", "2" }, kit.Resolved().Select(resolved => string.Join(",", resolved.ResolvedIds)));
            CollectionAssert.AreEqual(new[] { "0 OnAttack", "0 OnAfterAction" }, kit.Fired());
        }

        /// <summary>자신에게 쓴 행동의 대상은 적이 아니므로 ActionTarget 이 비어 있다.</summary>
        [Test]
        public void ActionTarget_IsNeverTheOwner()
        {
            // 스킬의 대상은 자신이고 피해 효과만 적을 고른다. 행동의 대상은 스킬의 대상이다.
            var skill = Active(1, TargetType.Self, "s", new DamageEffect(10, targetType: TargetType.SingleEnemy));
            var before = new SkillDef("before", SkillTrigger.OnAttack, TargetType.ActionTarget, new[] { Strike });
            var after = new SkillDef("after", SkillTrigger.OnAfterAction, TargetType.ActionTarget, new[] { Strike });
            var kit = UseFirstSkill(Setup(Player(atk: 100, energy: new EnergySetup(3, 1, 0, 0), skills: new[] { skill, before, after }), Enemy(0)));

            CollectionAssert.AreEqual(new[] { "0 before", "0 after" }, kit.Fired());
            Assert.AreEqual(1, kit.Lines(EventType.Damaged).Length);
            Assert.AreEqual(1000, kit.Unit(0).CurrentHp);
        }

        [TestCase(0, 0, 1000, 1)]
        [TestCase(0, 100, 1000, 1)]
        [TestCase(60, 0, 1000, 0)]
        [TestCase(0, 0, 100, 0)]
        public void OnHitTaken_NeedsAHitAndASurvivor(int missSeedDodge, int shield, int hp, int counters)
        {
            var setup = Setup(Player(atk: 100), Enemy(0, hp: hp, atk: 100, skills: Counter()), Enemy(1));
            if (missSeedDodge > 0) WithZeroAccuracy(setup);
            GiveShield(setup.Enemies[0], shield);
            var kit = new BattleTestKit(setup);
            kit.Step();

            Assert.AreEqual(counters, kit.Fired().Count(fired => fired == "1 counter"));
            Assert.AreEqual(1000 - 10 * counters, kit.Unit(0).CurrentHp);
        }

        [TestCase(5, 2)]
        [TestCase(1, 1)]
        public void OnKill_FiresOncePerKillUpToTheLimit(int max, int times)
        {
            var player = Player(atk: 100, energy: new EnergySetup(3, 1, 0, 0), skills: new[] { Skill(1, TargetType.AllEnemies), On(SkillTrigger.OnKill, max: max), On(SkillTrigger.OnAfterAction, "after") });
            var kit = UseFirstSkill(Setup(player, Enemy(0, hp: 100), Enemy(1, hp: 100), Enemy(2)));

            CollectionAssert.AreEqual(new[] { "0 after" }.Concat(Enumerable.Repeat("0 p", times)), kit.Fired());
        }

        [Test]
        public void OnKill_CountsEveryDamageEffectButNoMiss()
        {
            var skill = Active(1, TargetType.SingleEnemy, "s", new DamageEffect(100), new DamageEffect(1, targetType: TargetType.AllEnemies));
            var kit = UseFirstSkill(Setup(Player(atk: 100, energy: new EnergySetup(3, 1, 0, 0), skills: new[] { skill, On(SkillTrigger.OnKill) }), Enemy(0, hp: 100), Enemy(1)));
            CollectionAssert.AreEqual(new[] { "0 p" }, kit.Fired());

            var missed = new BattleTestKit(WithZeroAccuracy(Setup(Player(atk: 100, skills: On(SkillTrigger.OnKill)), Enemy(0))));
            missed.Step();
            Assert.AreEqual(1, missed.Lines(EventType.Miss).Length);
            Assert.IsEmpty(missed.Fired());
        }

        /// <summary>처치 패시브가 마지막 적을 죽여도 그 발동을 마친 뒤에 이긴다.</summary>
        [Test]
        public void OnKill_ThatWins_FinishesItsEffects()
        {
            var kill = On(SkillTrigger.OnKill, "kill", null, 1, 100, new DamageEffect(100, targetType: TargetType.SingleEnemy), new ShieldEffect(10));
            var kit = Auto(Player(atk: 100, skills: kill), Enemy(0, hp: 100), Enemy(1, hp: 100));
            kit.Step();

            Assert.AreEqual(Result.Win, kit.Battle.State.Result);
            Assert.AreEqual(10, kit.Unit(0).Shield);
        }

        /// <summary>행동에 맞고 살아남은 적이 뒤따른 일로 죽으면 처치로 세지 않는다.</summary>
        [Test]
        public void OnKill_CountsOnlyTheActionsOwnHits()
        {
            var kit = Auto(Player(atk: 100, skills: On(SkillTrigger.OnKill, max: 5)), Enemy(0), Enemy(1));
            kit.On(TriggerType.HitTaken, 1, () => kit.Kill(1));
            kit.Step();

            Assert.IsFalse(kit.Unit(1).IsAlive);
            Assert.IsEmpty(kit.Fired());
        }

        // 최대 HP 1000 의 30%
        [TestCase(700, 1)]
        [TestCase(699, 0)]
        [TestCase(999, 1)]
        [TestCase(1000, 0)]
        public void OnHpBelow_FiresAtTheThresholdWhileAlive(int damage, int times)
        {
            var kit = Auto(Player(spd: 1), Enemy(0, skills: On(SkillTrigger.OnHpBelow, param: 30)), Enemy(1));
            kit.On(TriggerType.TurnStart, 1, () => kit.DealPiercing(1, damage, 0));
            kit.Step();

            Assert.AreEqual(times, kit.Fired().Length);
        }

        [Test]
        public void OnHpBelow_WorksForHugeHp()
        {
            var kit = Auto(Player(hp: 100000000, spd: 1, skills: On(SkillTrigger.OnHpBelow, param: 50)), Enemy(0));
            kit.On(TriggerType.TurnStart, 1, () => kit.DealPiercing(0, 80000000, 1));
            kit.Step();

            Assert.AreEqual(1, kit.Fired().Length);
        }

        [Test]
        public void OnHpBelow_FiresBeforeTheHitTakenSubscribers()
        {
            var kit = Auto(Player(spd: 1, skills: On(SkillTrigger.OnHpBelow, param: 100)), Enemy(0));
            var fired = -1;
            kit.On(TriggerType.HitTaken, 0, () => fired = kit.Fired().Length);
            kit.Step();

            Assert.AreEqual(1, fired);
        }

        [Test]
        public void OnHpBelow_FiresOnceInABattle_BeforeHitTaken()
        {
            var kit = Auto(Player(hp: 1000, spd: 1, skills: new[] { Counter(id: "back"), On(SkillTrigger.OnHpBelow, "low", 50, 1, 100, new HealEffect(maxHpPercent: 60)) }), Enemy(0, atk: 600));
            kit.Step(3);

            // 600 을 맞고 60% 를 채워 1000, 다시 600 을 맞아도 없다.
            CollectionAssert.AreEqual(new[] { "0 low", "0 back", "0 back" }, kit.Fired());
            Assert.AreEqual(400, kit.Unit(0).CurrentHp);
        }

        [Test]
        public void OnHpBelow_ThatFailsItsChance_HasNoSecondTry()
        {
            var rolls = new List<int>();
            var setup = Setup(Player(hp: 1000, spd: 1, skills: On(SkillTrigger.OnHpBelow, param: 80, chance: 0)), Enemy(0));
            var kit = new BattleTestKit(setup);
            kit.On(TriggerType.TurnStart, 1, () =>
            {
                kit.DealPiercing(0, 300, 1);
                kit.DealPiercing(0, 300, 1);
                rolls.Add(kit.Battle.Roll(0, 1000000));
            });
            kit.Step();

            Assert.IsEmpty(kit.Fired());
            Assert.AreEqual(RollAfter(1, 1), rolls[0]);
        }

        /// <summary>한 피해로 임계치에 닿은 패시브는 앞의 패시브가 HP 를 채워도 모두 발동한다.</summary>
        [Test]
        public void OnHpBelow_IsDecidedByTheDamage_NotByAnEarlierHeal()
        {
            var kit = Auto(Player(hp: 1000, spd: 1, skills: new[]
            {
                On(SkillTrigger.OnHpBelow, "half", 50, 1, 100, new HealEffect(maxHpPercent: 50)), On(SkillTrigger.OnHpBelow, "third", 30)
            }), Enemy(0));
            kit.On(TriggerType.TurnStart, 1, () => kit.DealPiercing(0, 700, 1));
            kit.Step();

            CollectionAssert.AreEqual(new[] { "0 half", "0 third" }, kit.Fired());
        }

        /// <summary>앞의 패시브가 최대 HP 를 올려 비율이 내려가도, 뒤의 패시브는 다음 피해까지 난수도 쓰지 않는다.</summary>
        [Test]
        public void OnHpBelow_IsDecidedByTheDamage_NotByAnEarlierMaxHpChange()
        {
            var next = 0;
            var fired = Array.Empty<string>();
            var kit = Auto(Player(hp: 1000, spd: 1, skills: new[]
            {
                On(SkillTrigger.OnHpBelow, "half", 50, 1, 100, new StatModEffect(new StatChange(StatType.Hp, ModifierKind.Percent, 100))), On(SkillTrigger.OnHpBelow, "third", 30)
            }), Enemy(0));
            kit.On(TriggerType.TurnStart, 1, () =>
            {
                kit.DealPiercing(0, 699, 1);
                fired = kit.Fired();
                next = kit.Battle.Roll(0, 1000000);
                kit.DealPiercing(0, 1, 1);
            });
            kit.Step();

            CollectionAssert.AreEqual(new[] { "0 half" }, fired);
            Assert.AreEqual(RollAfter(1, 1), next);
            CollectionAssert.AreEqual(new[] { "0 half", "0 third" }, kit.Fired());
        }

        /// <summary>앞의 패시브를 실행하는 중에 또 피해를 받아도 임계치마다 한 번이다.</summary>
        [TestCase(700)]
        [TestCase(600)]
        public void OnHpBelow_FiresOncePerThreshold_WhenDamagedAgainInside(int damage)
        {
            var kit = Auto(Player(hp: 1000, spd: 1, skills: new[]
            {
                On(SkillTrigger.OnHpBelow, "half", 50, 1, 100, new DamageEffect(10, targetType: TargetType.SingleEnemy)), On(SkillTrigger.OnHpBelow, "third", 30)
            }), Enemy(0));
            kit.On(TriggerType.HitTaken, 1, () => kit.DealPiercing(0, 100, 1));
            kit.On(TriggerType.TurnStart, 1, () => kit.DealPiercing(0, damage, 1));
            kit.Step();

            CollectionAssert.AreEqual(new[] { "0 half", "0 third" }, kit.Fired());
        }

        /// <summary>최대 HP 가 줄면 비율은 오르고, 늘면 내려간다. 어느 쪽도 피해가 아니라 발동하지 않는다.</summary>
        [TestCase(-90)]
        [TestCase(300)]
        public void OnHpBelow_IgnoresAChangedMaxHp(int percent)
        {
            var kit = Auto(Player(hp: 1000, spd: 1, skills: On(SkillTrigger.OnHpBelow, param: 30)), Enemy(0));
            kit.On(TriggerType.TurnStart, 1, () => kit.Battle.AddModifier(kit.Unit(0), Percent(StatType.Hp, percent)));
            kit.Step();

            Assert.AreEqual(percent < 0 ? 0 : 1, kit.Fired().Length);
            Assert.AreEqual(percent < 0 ? 0 : 1, Around(kit, EventType.Damaged).Count(line => line == "PassiveTriggered 0"));
            Assert.Greater(Array.IndexOf(kit.EventTypes(), EventType.Damaged), Array.IndexOf(kit.EventTypes(), EventType.StatChanged));
            if (percent > 0) Assert.Greater(Array.IndexOf(kit.EventTypes(), EventType.PassiveTriggered), Array.IndexOf(kit.EventTypes(), EventType.Damaged));
        }

        [Test]
        public void OnHpBelow_NeedsHpDamage()
        {
            var setup = Setup(Player(hp: 1000, spd: 1, skills: On(SkillTrigger.OnHpBelow, param: 100)), Enemy(0, atk: 50));
            GiveShield(setup.Player, 60);
            var kit = new BattleTestKit(setup);
            kit.Step();
            CollectionAssert.AreEqual(new[] { "0 start_shield" }, kit.Fired());

            kit.Step(2);
            CollectionAssert.AreEqual(new[] { "0 start_shield", "0 p" }, kit.Fired());
        }

        [Test]
        public void OnEveryNRounds_FiresAtTheEndOfEveryNthRound()
        {
            var kit = Auto(Player(skills: On(SkillTrigger.OnEveryNRounds, param: 2)), Enemy(0));
            while (kit.Battle.State.Round < 8) kit.Step();

            CollectionAssert.AreEqual(new[] { 2, 4, 6 }, FiredRounds(kit));
            var events = kit.Battle.State.Events.ToList();
            var first = events.FindIndex(e => e.Type == EventType.PassiveTriggered);
            Assert.AreEqual(EventType.RoundStarted, events.Skip(first).First(e => e.Type == EventType.RoundStarted || e.Type == EventType.TurnStarted).Type);
        }

        private static int[] FiredRounds(BattleTestKit kit)
        {
            var round = 0;
            var rounds = new List<int>();
            foreach (var e in kit.Battle.State.Events)
            {
                if (e.Type == EventType.RoundStarted) round++;
                if (e.Type == EventType.PassiveTriggered) rounds.Add(round);
            }

            return rounds.ToArray();
        }

        [Test]
        public void DeadUnits_AndEndedBattles_FireNothing()
        {
            var all = new[]
            {
                On(SkillTrigger.OnTurnStart, "ts"), On(SkillTrigger.OnTurnEnd, "te"), On(SkillTrigger.OnRoundStart, "rs"), On(SkillTrigger.OnAfterAction, "aa"),
                On(SkillTrigger.OnEveryNRounds, "nr", 1), On(SkillTrigger.OnHpBelow, "hp", 100), Counter()
            };
            var kit = Auto(Player(hp: 100, spd: 1), Enemy(0, skills: all), Enemy(1, atk: 100, spd: 9));
            kit.On(TriggerType.TurnStart, 2, () => kit.Kill(1));
            while (kit.Step() != StepResult.Ended) { }

            Assert.AreEqual(Result.Lose, kit.Battle.State.Result);
            CollectionAssert.AreEqual(new[] { "1 rs" }, kit.Fired());

            var last = Auto(Player(atk: 100, skills: new[] { On(SkillTrigger.OnTurnEnd, "te"), On(SkillTrigger.OnEveryNRounds, "nr", 1), On(SkillTrigger.OnAfterAction, "aa") }), Enemy(0, hp: 100));
            last.Step();
            Assert.AreEqual(Result.Win, last.Battle.State.Result);
            CollectionAssert.AreEqual(new[] { "0 aa" }, last.Fired());
        }

        [Test]
        public void DeadUnit_HasNoRoundPassiveInTheNextRound()
        {
            var kit = Auto(Player(atk: 100), Enemy(0, hp: 100, skills: On(SkillTrigger.OnRoundStart, "r")), Enemy(1));
            kit.Step(4);

            CollectionAssert.AreEqual(new[] { "1 r" }, kit.Fired());
        }

        /// <summary>이긴 뒤에는 같은 시점의 다음 패시브도, 행동도, 라운드도 없다.</summary>
        [TestCase(SkillTrigger.OnBattleStart)]
        [TestCase(SkillTrigger.OnTurnStart)]
        public void PassiveThatWins_EndsTheBattleThere(SkillTrigger trigger)
        {
            var sweep = On(trigger, "sweep", null, 1, 100, new DamageEffect(100, targetType: TargetType.AllEnemies));
            var kit = Auto(Player(atk: 100, skills: new[] { sweep, On(trigger, "next") }), Enemy(0, hp: 10));

            Assert.AreEqual(StepResult.Ended, kit.Step());
            CollectionAssert.AreEqual(new[] { "0 sweep" }, kit.Fired());
            Assert.AreEqual(EventType.BattleEnded, kit.EventTypes().Last());
            Assert.IsEmpty(kit.PlayerChoices());
        }

        [Test]
        public void UnitThatDiesInItsTurnEndPassive_HasNoTurnEndMoment()
        {
            var poke = new SkillDef("poke", SkillTrigger.OnTurnEnd, TargetType.SingleEnemy, new[] { new DamageEffect(1) });
            var kit = Auto(Player(atk: 100, spd: 1), Enemy(0, hp: 100, skills: poke), Enemy(1));
            kit.On(TriggerType.HitTaken, 0, () =>
            {
                if (kit.Fired().Length == 1 && kit.Unit(1).IsAlive) kit.Kill(1);
            });
            kit.Step();

            Assert.IsFalse(kit.Unit(1).IsAlive);
            Assert.AreEqual(0, kit.Count("TurnEnd 1"));
        }

        // ---- 발동 규칙

        /// <summary>앞의 패시브가 조건이나 확률에 걸려도 같은 트리거의 다음 패시브는 발동한다.</summary>
        [Test]
        public void PassiveThatDoesNotFire_LeavesTheNextOne()
        {
            var kit = Auto(Player(skills: new[]
            {
                On(SkillTrigger.OnTurnStart, "never", chance: 0), On(SkillTrigger.OnTurnStart, "always"),
                On(SkillTrigger.OnEveryNRounds, "n2", 2), On(SkillTrigger.OnEveryNRounds, "n1", 1)
            }), Enemy(0));
            kit.Step(2);
            kit.Step();

            CollectionAssert.AreEqual(new[] { "0 always", "0 n1", "0 always" }, kit.Fired());
        }

        [Test]
        public void FailedChance_IsNotCounted()
        {
            var next = 0;
            var kit = Auto(Player(spd: 1, skills: Counter(chance: 0)), Enemy(0));
            kit.On(TriggerType.TurnStart, 1, () =>
            {
                kit.DealPiercing(0, 1, 1);
                kit.DealPiercing(0, 1, 1);
                next = kit.Battle.Roll(0, 1000000);
            });
            kit.Step();

            Assert.AreEqual(RollAfter(1, 2), next);
        }

        [Test]
        public void RoundPassive_IsNotCountedForTheTurn()
        {
            var count = -1;
            var kit = Auto(Player(skills: On(SkillTrigger.OnEveryNRounds, param: 1)), Enemy(0));
            kit.Battle.Subscribe(TriggerType.RoundStart, (type, unit, source) => count = kit.Unit(0).Skills[0].TriggersThisTurn);
            kit.Step(3);

            Assert.AreEqual(1, kit.Fired().Length);
            Assert.AreEqual(0, count);
        }

        /// <summary>턴 시작 구독이 준 피해(지속 피해의 자리)의 발동도 그 턴의 횟수에 든다.</summary>
        [Test]
        public void TurnLimit_ResetsBeforeTheTurnStartSubscribers()
        {
            var kit = Auto(Player(spd: 1, skills: Counter()), Enemy(0));
            kit.On(TriggerType.TurnStart, 1, () => kit.DealPiercing(0, 1, 1));
            kit.Step();

            Assert.AreEqual(1, kit.Fired().Length);
        }

        [Test]
        public void SelectTargets_DoesNotTakeActionTarget()
        {
            var kit = Auto(Player(), Enemy(0));
            var asked = false;
            kit.On(TriggerType.TurnStart, 0, () =>
            {
                asked = true;
                Assert.Throws<ArgumentException>(() => kit.Battle.SelectTargets(kit.Unit(0), TargetType.ActionTarget));
            });
            kit.Step();

            Assert.IsTrue(asked);
        }

        [TestCase(29, 1)]
        [TestCase(30, 0)]
        public void Chance_SucceedsBelowThePercent(int roll, int times)
        {
            var next = 0;
            var setup = Setup(Player(skills: On(SkillTrigger.OnTurnStart, chance: 30)), Enemy(0));
            setup.Seed = SeedRolling(roll);
            var kit = new BattleTestKit(setup);
            kit.On(TriggerType.BeforeAction, 0, () => next = kit.Battle.Roll(0, 1000000));
            kit.Step();

            Assert.AreEqual(times, kit.Fired().Length);
            Assert.AreEqual(RollAfter(setup.Seed, 1), next);
        }

        /// <summary>발동할 수 없는 패시브는 확률을 굴리지 않는다. 이미 횟수를 썼거나, 라운드가 아니거나, HP 가 높다.</summary>
        [Test]
        public void PassivesThatCannotFire_UseNoRandom()
        {
            var next = 0;
            var kit = Auto(Player(skills: new[] { On(SkillTrigger.OnEveryNRounds, "n", 2), On(SkillTrigger.OnHpBelow, "h", 10), Counter(max: 1) }), Enemy(0, spd: 1), Enemy(1));
            kit.On(TriggerType.BeforeAction, 0, () =>
            {
                for (var i = 0; i < 3; i++) kit.DealPiercing(0, 10, 1);
                next = kit.Battle.Roll(0, 1000000);
            });
            kit.Step();

            // 첫 반격만 확률 하나와 판정 셋을 쓴다.
            CollectionAssert.AreEqual(new[] { "0 counter" }, kit.Fired());
            Assert.AreEqual(RollAfter(1, 4), next);
        }

        [TestCase(1, 1)]
        [TestCase(2, 2)]
        [TestCase(5, 3)]
        public void TurnLimit_CountsFiresAndResetsEveryUnitTurn(int max, int times)
        {
            var triple = Skill(1, hits: 3);
            UnitSetup Boss(int slot) => Enemy(slot, unitType: UnitType.Boss, energy: new EnergySetup(3, 1, 0, 0), skills: triple);
            var kit = Auto(Player(spd: 1, skills: Counter(max: max)), Boss(0), Boss(1));

            kit.Step();
            Assert.AreEqual(times, kit.Fired().Length);
            Assert.AreEqual(times, kit.Unit(0).Skills[0].TriggersThisTurn);

            kit.Step();
            Assert.AreEqual(2 * times, kit.Fired().Length);
        }

        [Test]
        public void Counter_DoesNotCallACounter_ButTheHitTakenMomentStays()
        {
            var kit = Auto(Player(spd: 1, atk: 100, skills: Counter(max: 9)), Enemy(0, atk: 10, skills: Counter(max: 9)));
            var struck = new List<string>();
            kit.Battle.Subscribe(TriggerType.HitTaken, (type, unit, source) => struck.Add(unit.UnitId + " by " + source.UnitId));
            kit.Step();

            CollectionAssert.AreEqual(new[] { "0 counter" }, kit.Fired());
            CollectionAssert.AreEqual(new[] { "0 by 1", "1 by 0" }, struck);
        }

        [Test]
        public void PassiveDamage_CallsNoAttackHitOrKillPassive_ButCallsOnHpBelow()
        {
            var watch = new[] { On(SkillTrigger.OnAttack, "attack"), On(SkillTrigger.OnKill, "kill", max: 9), Counter(100) };
            var kit = Auto(Player(spd: 1, atk: 1000, skills: watch), Enemy(0, hp: 500, atk: 10), Enemy(1, hp: 1500, atk: 10, skills: new[] { On(SkillTrigger.OnHpBelow, "low", 50), Counter() }));
            kit.Step(2);

            // 반격이 첫 적을 죽이고 둘째 적을 절반 아래로 내린다.
            Assert.IsFalse(kit.Unit(1).IsAlive);
            CollectionAssert.AreEqual(new[] { "0 counter", "0 counter", "2 low" }, kit.Fired());
        }

        /// <summary>패시브의 피해에 이어 구독이 준 피해도 그 발동에서 나온 일이라 패시브를 부르지 않는다.</summary>
        [Test]
        public void DamageFromASubscriberInsideAPassive_CallsNoCounter()
        {
            var kit = Auto(Player(spd: 1, skills: Counter(max: 9)), Enemy(0));
            kit.On(TriggerType.HitTaken, 1, () => kit.DealPiercing(0, 1, 1));
            kit.Step();

            CollectionAssert.AreEqual(new[] { "0 counter" }, kit.Fired());
        }

        /// <summary>공격자가 앞의 반격에 죽어도 뒤의 패시브는 발동한다. 공격자를 노리는 효과만 대상이 없다.</summary>
        [Test]
        public void SecondCounter_AfterTheAttackerDied_HasNoTarget()
        {
            var second = new SkillDef("second", SkillTrigger.OnHitTaken, TargetType.Attacker, new[] { Strike, Mark });
            var kit = Auto(Player(hp: 1000, atk: 100, spd: 1, skills: new[] { Counter(100), second }), Enemy(0, hp: 100, atk: 50), Enemy(1));
            kit.Step();

            CollectionAssert.AreEqual(new[] { "0 counter", "0 second" }, kit.Fired());
            Assert.AreEqual(2, kit.Lines(EventType.Damaged).Length);
            Assert.AreEqual(960, kit.Unit(0).CurrentHp);
        }

        [Test]
        public void SameTrigger_FiresBySourceThenByTheOrderGained()
        {
            var player = Player();
            foreach (var (id, source) in new[] { ("run1", SkillSource.Run), ("talent", SkillSource.Talent), ("weapon", SkillSource.Weapon), ("run2", SkillSource.Run), ("character", SkillSource.Character) })
            {
                player.Skills.Add(new SkillSetup(On(SkillTrigger.OnEveryNRounds, id, 1), source));
            }

            var setup = Setup(player, Enemy(0, skills: On(SkillTrigger.OnEveryNRounds, "monster", 1)));
            setup.Companions.Add(new CompanionSetup { PetId = "pet", Skills = { On(SkillTrigger.OnEveryNRounds, "pet", 1) } });
            var kit = new BattleTestKit(setup);
            kit.Step(3);

            CollectionAssert.AreEqual(new[] { "0 character", "0 weapon", "0 pet", "0 talent", "0 run1", "0 run2", "1 monster" }, kit.Fired());
        }

        [Test]
        public void OnAfterAction_ComesBeforeOnKill()
        {
            var kit = Auto(Player(atk: 100, skills: new[] { On(SkillTrigger.OnKill, "kill"), On(SkillTrigger.OnAfterAction, "after") }), Enemy(0, hp: 100), Enemy(1));
            kit.Step();

            CollectionAssert.AreEqual(new[] { "0 after", "0 kill" }, kit.Fired());
        }

        // ---- 몬스터

        [Test]
        public void MonsterPassives_Work()
        {
            var kit = Auto(Player(atk: 100), Enemy(0, atk: 200, skills: new[] { Counter(), On(SkillTrigger.OnBattleStart, "guard", null, 1, 100, new ShieldEffect(20)), On(SkillTrigger.OnTurnStart, "regen", null, 1, 100, new HealEffect(10)) }));
            kit.Step(2);

            CollectionAssert.AreEqual(new[] { "1 guard", "1 counter", "1 regen" }, kit.Fired());
            // 쉴드 40 이 100 중 40 을 막고, 20 을 회복한다.
            Assert.AreEqual(960, kit.Unit(1).CurrentHp);
            Assert.AreEqual(1000 - 20 - 200, kit.Unit(0).CurrentHp);
        }

        [Test]
        public void EliteWithOnlyPassives_NeedsNoEnergy()
        {
            var kit = Auto(Player(), Enemy(0, unitType: UnitType.Elite, skills: On(SkillTrigger.OnTurnStart)));
            kit.Step(2);

            Assert.IsNull(kit.Unit(1).Energy);
            Assert.IsNull(kit.Choices(1)[0].ChosenBy);
        }

        // ---- 고르기

        [TestCase(true)]
        [TestCase(false)]
        public void Passives_CannotBeChosen(bool auto)
        {
            var setup = Setup(Player(energy: new EnergySetup(3, 3, 0, 0), skills: new[] { On(SkillTrigger.OnBattleStart), Counter() }), Enemy(0));
            setup.AutoBattle = auto;
            var kit = new BattleTestKit(setup);
            kit.Step();

            if (!auto)
            {
                var before = kit.Snapshot();
                Assert.IsFalse(kit.Battle.SubmitAction(ActionType.Skill, 0));
                Assert.IsFalse(kit.Battle.SubmitAction(ActionType.Skill, 1));
                Assert.AreEqual(before, kit.Snapshot());
                Assert.IsTrue(kit.Battle.SubmitAction(ActionType.BasicAttack));
                kit.Step();
            }

            Assert.AreEqual(ActionType.BasicAttack, kit.PlayerChoices().Single().Action);
        }
    }
}
