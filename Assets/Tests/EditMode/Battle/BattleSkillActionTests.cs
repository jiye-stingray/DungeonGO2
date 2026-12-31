using System;
using System.Collections.Generic;
using System.Linq;
using DungeonGO2.Battle;
using NUnit.Framework;
using static DungeonGO2.Tests.EditMode.Battle.BattleTestKit;

namespace DungeonGO2.Tests.EditMode.Battle
{
    public class BattleSkillActionTests
    {
        /// <summary>수동 전투를 첫 입력 대기까지 돌린다. 플레이어 스킬 번호는 목록 순으로 0 부터다.</summary>
        private static BattleTestKit Waiting(int initial, params SkillDef[] skills) => Waiting(initial, kit => { }, skills);

        private static BattleTestKit Waiting(int initial, Action<BattleTestKit> subscribe, params SkillDef[] skills)
        {
            var setup = Setup(Player(atk: 100, energy: new EnergySetup(3, initial, 0, 1), skills: skills), Enemy(0), Enemy(1));
            return BattleTestKit.Waiting(setup, subscribe);
        }

        private static void AssertInputRejected(BattleTestKit kit, ActionType action, int? skillInstanceId)
        {
            var before = kit.Snapshot();
            Assert.IsFalse(kit.Battle.SubmitAction(action, skillInstanceId));
            Assert.AreEqual(before, kit.Snapshot());
        }

        [Test]
        public void CostlySkill_IsRejectedAndKeepsWaiting()
        {
            var kit = Waiting(2, Skill(1), Skill(2), Skill(3));

            AssertInputRejected(kit, ActionType.Skill, 2);
            Assert.AreEqual(StepResult.WaitingForInput, kit.Step());

            Assert.IsTrue(kit.Battle.SubmitAction(ActionType.Skill, 1));
            Assert.AreEqual(StepResult.Advanced, kit.Step());
            Assert.AreEqual(1, kit.PlayerChoices().Length);
            Assert.AreEqual(1, kit.PlayerChoices()[0].SkillInstanceId);
            Assert.AreEqual(Chooser.Manual, kit.PlayerChoices()[0].ChosenBy);
            Assert.AreEqual(1, kit.Count("Resolve 0"));

            kit.Step();
            Assert.AreEqual(1, kit.Battle.State.Events.Last(e => e.Type == EventType.TurnStarted).ActorId);
        }

        [Test]
        public void SecondSkillInSameTurn_IsRejectedAndEnergyCarriesOver()
        {
            var kit = Waiting(3, Skill(1), Skill(1));

            Assert.IsTrue(kit.Battle.SubmitAction(ActionType.Skill, 0));
            AssertInputRejected(kit, ActionType.Skill, 1);
            kit.Step();

            Assert.AreEqual(1, kit.Count("Resolve 0"));
            Assert.AreEqual(1, kit.Count("TurnEnd 0"));
            Assert.AreEqual(2, kit.Unit(0).Energy);

            kit.Step(2);
            Assert.AreEqual(StepResult.WaitingForInput, kit.Step());
            Assert.IsTrue(kit.Battle.SubmitAction(ActionType.Skill, 0));
            kit.Step();

            Assert.AreEqual(1, kit.Unit(0).Energy);
            CollectionAssert.AreEqual(new int?[] { 0, 0 }, kit.PlayerChoices().Select(choice => choice.SkillInstanceId));
        }

        [TestCase(ActionType.Skill, null)]
        [TestCase(ActionType.Skill, 99)]
        [TestCase(ActionType.BasicAttack, 0)]
        public void WrongSkillInput_IsRejected(ActionType action, int? skillInstanceId)
        {
            var kit = Waiting(2, Skill(1));

            AssertInputRejected(kit, action, skillInstanceId);

            Assert.AreEqual(StepResult.WaitingForInput, kit.Step());
        }

        [Test]
        public void SkillOfAnotherUnit_IsRejected()
        {
            var setup = Setup(Player(energy: new EnergySetup(3, 2, 0, 1), skills: Skill(1)),
                Enemy(0, unitType: UnitType.Boss, energy: new EnergySetup(3, 0, 0, 1), skills: Skill(1)));
            setup.AutoBattle = false;
            var kit = new BattleTestKit(setup);
            kit.Step();
            var bossSkill = kit.Unit(1).Skills[0];
            Assert.AreEqual(1, bossSkill.InstanceId);

            AssertInputRejected(kit, ActionType.Skill, bossSkill.InstanceId);
            Assert.IsFalse(kit.Unit(0).CanUse(bossSkill));
        }

        [Test]
        public void SkillInput_BeforeWaiting_IsRejected()
        {
            var setup = Setup(Player(energy: new EnergySetup(3, 2, 0, 1), skills: Skill(1)), Enemy(0));
            setup.AutoBattle = false;
            var kit = new BattleTestKit(setup);

            AssertInputRejected(kit, ActionType.Skill, 0);
        }

        [Test]
        public void SkillInput_AfterTheTurn_IsRejected()
        {
            var kit = Waiting(2, Skill(1));
            kit.Battle.SubmitAction(ActionType.BasicAttack);
            kit.Step();

            AssertInputRejected(kit, ActionType.Skill, 0);
        }

        [Test]
        public void BasicAttack_IsAcceptedWithoutEnergy()
        {
            var kit = Waiting(0, Skill(1));

            Assert.IsTrue(kit.Battle.SubmitAction(ActionType.BasicAttack));
            kit.Step();

            Assert.AreEqual(1, kit.Count("Resolve 0"));
        }

        [Test]
        public void CannotActWithoutEnergy_DoesNotAttack()
        {
            var setup = Setup(Player(energy: new EnergySetup(3, 0, 0, 1)), Enemy(0));
            setup.AutoBattle = false;
            var kit = new BattleTestKit(setup);
            kit.Rules.CanActOverride = unit => unit.UnitId != 0;

            Assert.AreEqual(StepResult.Advanced, kit.Step());

            Assert.IsEmpty(kit.PlayerChoices());
            AssertInputRejected(kit, ActionType.BasicAttack, null);
        }

        [Test]
        public void Cost_IsPaidBeforeTargetsAndBeforeAction()
        {
            var seen = new List<int?>();
            var kit = Waiting(2, k => k.On(TriggerType.BeforeAction, 0, () => seen.Add(k.Unit(0).Energy)), Skill(2));
            kit.Rules.OnFilterTargets = (battle, actor) => seen.Add(actor.Energy);

            kit.Battle.SubmitAction(ActionType.Skill, 0);
            kit.Step();

            CollectionAssert.AreEqual(new int?[] { 0, 0 }, seen);
            Assert.AreEqual(2, kit.PlayerChoices()[0].EnergyBefore);
            Assert.AreEqual(0, kit.PlayerChoices()[0].EnergyAfter);
        }

        [Test]
        public void Cost_IsNotRefundedWhenTargetDies()
        {
            var kit = Waiting(2, k => k.On(TriggerType.BeforeAction, 0, () => k.Kill(1)), Skill(2));

            kit.Battle.SubmitAction(ActionType.Skill, 0);
            kit.Step();

            Assert.AreEqual(0, kit.Unit(0).Energy);
            Assert.AreEqual(900, kit.Unit(2).CurrentHp);
        }

        [Test]
        public void Cost_IsNotRefundedWhenNoTargetIsLeft()
        {
            var setup = Setup(Player(energy: new EnergySetup(3, 2, 0, 1), skills: Skill(2)), Enemy(0));
            var kit = new BattleTestKit(setup);
            kit.On(TriggerType.BeforeAction, 0, () => kit.Kill(1));

            kit.Step();

            Assert.AreEqual(0, kit.Unit(0).Energy);
            Assert.AreEqual(1, kit.Count("Resolve 0"));
        }

        [Test]
        public void Cost_IsNotRefundedOnMiss()
        {
            var kit = BattleTestKit.Waiting(WithZeroAccuracy(Setup(Player(energy: new EnergySetup(3, 2, 0, 1), skills: Skill(2)), Enemy(0))));

            kit.Battle.SubmitAction(ActionType.Skill, 0);
            kit.Step();

            Assert.Contains(EventType.Miss, kit.EventTypes());
            Assert.AreEqual(0, kit.Unit(0).Energy);
            Assert.AreEqual(1000, kit.Unit(1).CurrentHp);
        }

        private static void AssertFilterTargetsCannot(Action<BattleTestKit> change)
        {
            var kit = Waiting(2, Skill(1));
            var calls = 0;
            kit.Rules.OnFilterTargets = (battle, actor) =>
            {
                calls++;
                var before = kit.Snapshot();
                Assert.Throws<InvalidOperationException>(() => change(kit));
                Assert.AreEqual(before, kit.Snapshot());
            };

            kit.Battle.SubmitAction(ActionType.Skill, 0);
            kit.Step();

            Assert.AreEqual(1, calls);
        }

        [Test]
        public void DamageInFilterTargets_Throws()
        {
            AssertFilterTargetsCannot(kit => kit.DealPiercing(1, 1, 0));
        }

        [Test]
        public void EnergyChangeInFilterTargets_Throws()
        {
            AssertFilterTargetsCannot(kit => kit.Battle.ChangeEnergy(kit.Unit(0), 1, kit.Unit(0)));
        }

        [Test]
        public void SettingChangeInFilterTargets_Throws()
        {
            AssertFilterTargetsCannot(kit => kit.Battle.SetAutoBattle(true));
            AssertFilterTargetsCannot(kit => kit.Battle.SetSpeed(2));
        }

        [Test]
        public void SkillTurn_DoesNotChargeForBasicAttack()
        {
            var kit = Waiting(2, Skill(1));

            kit.Battle.SubmitAction(ActionType.Skill, 0);
            kit.Step();

            Assert.AreEqual(1, kit.Unit(0).Energy);
            Assert.IsFalse(kit.Battle.State.Events.Any(e => e.Type == EventType.EnergyChanged));
        }

        [Test]
        public void AllEnemiesSkill_HitsLivingEnemiesInSlotOrder()
        {
            var setup = Setup(Player(atk: 100, energy: new EnergySetup(3, 1, 0, 0), skills: Skill(1, TargetType.AllEnemies, 130)),
                Enemy(2), Enemy(0), Enemy(1));
            setup.AutoBattle = false;
            var kit = new BattleTestKit(setup);
            kit.On(TriggerType.TurnStart, 0, () => kit.Kill(2));
            kit.Step();

            kit.Battle.SubmitAction(ActionType.Skill, 0);
            kit.Step();

            CollectionAssert.AreEqual(new[] { 1, 3 }, kit.PlayerChoices()[0].TargetIds);
            CollectionAssert.AreEqual(new[] { 870, 0, 870 }, kit.Battle.State.Units.Skip(1).Select(unit => unit.CurrentHp));
        }

        [Test]
        public void HealSkill_SpendsEnergyAndKeepsHp()
        {
            var kit = Waiting(2,
                k => k.On(TriggerType.BeforeAction, 0, () => k.DealPiercing(0, 100, 1)),
                Skill(2, TargetType.Self));

            kit.Battle.SubmitAction(ActionType.Skill, 0);
            kit.Step();

            CollectionAssert.AreEqual(new[] { 0 }, kit.PlayerChoices()[0].TargetIds);
            Assert.AreEqual(0, kit.Unit(0).Energy);
            Assert.AreEqual(900, kit.Unit(0).CurrentHp);
        }

        [Test]
        public void MixedTurns_WriteEveryEvent()
        {
            var setup = Setup(Player(atk: 100, energy: new EnergySetup(3, 2, 0, 1), skills: Skill(2, coefPercent: 150, id: "skill_a")),
                Enemy(0, hp: 250, atk: 10));
            setup.AutoBattle = false;
            var kit = new BattleTestKit(setup);
            kit.Step();
            kit.Battle.SubmitAction(ActionType.Skill, 0);
            kit.Step(2);
            kit.Step();
            kit.Battle.SubmitAction(ActionType.BasicAttack);
            Assert.AreEqual(StepResult.Ended, kit.Step());

            CollectionAssert.AreEqual(
                new[]
                {
                    "battle seed=1 maxRounds=50",
                    "unit 0 Ally Player player slot=0 hp=1000 atk=100 spd=10 energy=2/3 gainPerTurn=0 gainPerBasicAttack=1 skills=0:skill_a",
                    "unit 1 Enemy Normal mon_slime_01 slot=0 hp=250 atk=10 spd=5",
                    "1 FocusChanged from=- to=1 reason=Default",
                    "2 RoundStarted round=1 queue=0,1",
                    "3 TurnStarted actor=0",
                    "4 ActionChosen actor=0 action=Skill skill=0:skill_a targets=1 energy=2->0 by=Manual",
                    "5 TargetsResolved actor=0 type=SingleEnemy rule=Focus requested=1 resolved=1",
                    "6 Damaged actor=0 target=1 kind=Skill skill=0:skill_a damage=150 hp=100 steps=base:150,defense:148.5,bonus:150,crit:150 layers=Defense:99,Attacker:101,Target:100,Crit:100,Variance:100",
                    "7 TurnStarted actor=1",
                    "8 ActionChosen actor=1 action=BasicAttack targets=0",
                    "9 TargetsResolved actor=1 type=SingleEnemy rule=Default requested=0 resolved=0",
                    "10 Damaged actor=1 target=0 kind=Basic damage=10 hp=990 steps=base:10,defense:9.9,bonus:10,crit:10 layers=Defense:99,Attacker:101,Target:100,Crit:100,Variance:100",
                    "11 RoundStarted round=2 queue=0,1",
                    "12 TurnStarted actor=0",
                    "13 ActionChosen actor=0 action=BasicAttack targets=1 energy=0->0 by=Manual",
                    "14 TargetsResolved actor=0 type=SingleEnemy rule=Focus requested=1 resolved=1",
                    "15 Damaged actor=0 target=1 kind=Basic damage=100 hp=0 steps=base:100,defense:99,bonus:100,crit:100 layers=Defense:99,Attacker:101,Target:100,Crit:100,Variance:100",
                    "16 UnitDied actor=0 target=1",
                    "17 FocusChanged from=1 to=- reason=Default",
                    "18 EnergyChanged actor=0 target=0 amount=1 energy=1",
                    "19 BattleEnded result=Win reason=EnemiesDefeated round=2",
                    ""
                },
                BattleLogText.Write(kit.Battle.State).Split('\n'));
        }

        [Test]
        public void LogText_GivesTheLastEnergyOfEachUnit()
        {
            var setup = Setup(Player(atk: 100, energy: new EnergySetup(3, 2, 0, 1), skills: Skill(2)),
                Enemy(0, hp: 250, unitType: UnitType.Boss, energy: new EnergySetup(3, 0, 1, 1)), Enemy(1, hp: 50));
            setup.AutoBattle = false;
            var kit = new BattleTestKit(setup);
            kit.Step();
            kit.Battle.SubmitAction(ActionType.Skill, 0);
            kit.Battle.SetAutoBattle(true);
            while (kit.Step() != StepResult.Ended) { }

            var energy = new Dictionary<string, string>();
            foreach (var line in BattleLogText.Write(kit.Battle.State).Split('\n'))
            {
                var words = line.Split(' ');
                var value = words.FirstOrDefault(word => word.StartsWith("energy=", StringComparison.Ordinal))?.Substring(7);
                if (value == null) continue;

                if (words[0] == "unit") energy[words[1]] = value.Split('/')[0];
                else if (words[1] == "ActionChosen") energy[words[2].Substring("actor=".Length)] = value.Split('>')[1];
                else energy[words[3].Substring("target=".Length)] = value;
            }

            CollectionAssert.AreEqual(
                kit.Battle.State.Units.Where(unit => unit.Energy != null).Select(unit => unit.UnitId + "=" + unit.Energy),
                energy.OrderBy(pair => pair.Key).Select(pair => pair.Key + "=" + pair.Value));
        }

        private static void AssertSkillRejected(Action create, string name)
        {
            var exception = Assert.Throws<ArgumentException>(() => create());
            StringAssert.Contains(name, exception.Message);
        }

        [TestCase("", 1, TargetType.SingleEnemy, EffectType.Damage, 100, "id")]
        [TestCase("a\nb", 1, TargetType.SingleEnemy, EffectType.Damage, 100, "id")]
        [TestCase(null, 1, TargetType.SingleEnemy, EffectType.Damage, 100, "id")]
        [TestCase("s", 0, TargetType.SingleEnemy, EffectType.Damage, 100, "cost")]
        [TestCase("s", -1, TargetType.SingleEnemy, EffectType.Damage, 100, "cost")]
        [TestCase("s", 1, TargetType.SingleEnemy, EffectType.Damage, 0, "coefPercent")]
        [TestCase("s", 1, TargetType.SingleEnemy, EffectType.Damage, 10001, "coefPercent")]
        [TestCase("s", 1, (TargetType)99, EffectType.Damage, 100, "targetType")]
        [TestCase("s", 1, TargetType.SingleEnemy, (EffectType)99, 100, "effect")]
        [TestCase("s", 1, TargetType.Self, EffectType.Damage, 100, "targetType")]
        [TestCase("s", 1, TargetType.SingleEnemy, EffectType.Heal, 100, "targetType")]
        [TestCase("s", 1, TargetType.AllEnemies, EffectType.Heal, 100, "targetType")]
        [TestCase("s", 1, TargetType.Attacker, EffectType.Damage, 100, "targetType")]
        [TestCase("s", 1, TargetType.Attacker, EffectType.Heal, 100, "targetType")]
        [TestCase("s", 1, TargetType.RandomEnemy, EffectType.Heal, 100, "targetType")]
        [TestCase("s", 1, TargetType.LowestHpEnemy, EffectType.Heal, 100, "targetType")]
        public void InvalidSkill_Throws(string id, int cost, TargetType targetType, EffectType effect, int coefPercent, string name)
        {
            AssertSkillRejected(() => new SkillDef(id, cost, targetType, effect, coefPercent), name);
        }

        /// <summary>결과 XML 에 쓸 수 없는 문자라 테스트 이름에 넣지 않는다.</summary>
        [Test]
        public void SkillIdWithControlCharacter_Throws()
        {
            AssertSkillRejected(() => new SkillDef("a\0b", 1, TargetType.SingleEnemy, EffectType.Damage, 100), "id");
        }

        [Test]
        public void NormalWithSkill_Throws() => AssertRejected(Setup(Player(), Enemy(0, skills: Skill(1))), "skills");

        [Test]
        public void NullSkillList_Throws()
        {
            var setup = Setup(Player(), Enemy(0));
            setup.Player.Skills = null;

            AssertRejected(setup, "skills");
        }

        [Test]
        public void NullSkill_Throws() => AssertRejected(Setup(Player(skills: new SkillDef[] { null }), Enemy(0)), "skills");
    }
}
