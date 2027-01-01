using System;
using System.Linq;
using DungeonGO2.Battle;
using NUnit.Framework;
using static DungeonGO2.Tests.EditMode.Battle.BattleTestKit;

namespace DungeonGO2.Tests.EditMode.Battle
{
    public class BattleAutoChoiceTests
    {
        /// <summary>
        /// 플레이어의 첫 턴에 자동으로 고른 행동의 스킬 번호. 번호는 목록 순으로 0 부터다.
        /// 턴이 시작하면 damage 만큼 다치고 적은 dead 마리가 죽는다.
        /// </summary>
        private static int? FirstChoice(int energy, SkillDef[] skills, SkillPriority priority = SkillPriority.HighestCost,
            int hp = 100, int damage = 0, int enemies = 1, int dead = 0, EnergyUse energyUse = EnergyUse.Immediate, bool healFirst = false, int maxEnergy = 3)
        {
            var player = Player(hp: hp, energy: new EnergySetup(maxEnergy, energy, 0, 0), skills: skills);
            var setup = Setup(player, Enumerable.Range(0, enemies).Select(slot => Enemy(slot)).ToArray());
            setup.AutoBattlePolicy = Policy(priority, energyUse, healFirst);
            var kit = new BattleTestKit(setup);
            kit.On(TriggerType.TurnStart, 0, () =>
            {
                if (damage > 0) kit.DealPiercing(0, damage, 1);
                for (var unitId = 1; unitId <= dead; unitId++) kit.Kill(unitId);
            });
            kit.Step();

            var choice = kit.PlayerChoices()[0];
            Assert.AreEqual(Chooser.AutoBattle, choice.ChosenBy);
            Assert.AreEqual(choice.SkillInstanceId == null ? ActionType.BasicAttack : ActionType.Skill, choice.Action);
            return choice.SkillInstanceId;
        }

        private static SkillDef[] Skills(params SkillDef[] skills) => skills;

        private static SkillDef Heal(int cost) => Skill(cost, TargetType.Self);

        private static SkillDef All(int cost) => Skill(cost, TargetType.AllEnemies);

        [Test]
        public void HighestCost_PicksTheCostliestAffordable()
        {
            Assert.AreEqual(1, FirstChoice(2, Skills(Skill(1), Skill(2), Skill(3))));
        }

        [Test]
        public void HighestCost_TiePicksTheEarlier()
        {
            Assert.AreEqual(1, FirstChoice(3, Skills(Skill(1), Skill(2), Skill(2))));
        }

        [Test]
        public void LowestCost_TiePicksTheEarlier()
        {
            Assert.AreEqual(1, FirstChoice(2, Skills(Skill(2), Skill(1), Skill(1)), SkillPriority.LowestCost));
        }

        [Test]
        public void Sequential_SkipsTheUnaffordable()
        {
            Assert.AreEqual(1, FirstChoice(2, Skills(Skill(3), Skill(2), Skill(1)), SkillPriority.Sequential));
        }

        [Test]
        public void Sequential_IgnoresCost()
        {
            Assert.AreEqual(0, FirstChoice(2, Skills(Skill(1), Skill(2)), SkillPriority.Sequential));
        }

        [Test]
        public void NoAffordableSkill_IsBasicAttack()
        {
            Assert.IsNull(FirstChoice(0, Skills(Skill(1))));
        }

        [Test]
        public void Heal_AboveThreshold_IsNotACandidate()
        {
            Assert.AreEqual(0, FirstChoice(3, Skills(Skill(1), Heal(2)), damage: 49));
        }

        [Test]
        public void Heal_AtThreshold_IsACandidate()
        {
            Assert.AreEqual(1, FirstChoice(3, Skills(Skill(1), Heal(2)), damage: 50));
        }

        [TestCase(1000, 495)]
        [TestCase(30000000, 5000000)]
        public void Heal_AboveThreshold_IsComparedWithoutRounding(int hp, int damage)
        {
            Assert.AreEqual(0, FirstChoice(3, Skills(Skill(1), Heal(2)), hp: hp, damage: damage));
        }

        [Test]
        public void OnlyHealAboveThreshold_IsBasicAttack()
        {
            Assert.IsNull(FirstChoice(1, Skills(Heal(1)), damage: 49));
        }

        [Test]
        public void ManyEnemies_PreferAllEnemiesSkill()
        {
            Assert.AreEqual(0, FirstChoice(3, Skills(All(1), Skill(3)), enemies: 3));
        }

        [Test]
        public void DeadEnemies_AreNotCounted()
        {
            Assert.AreEqual(1, FirstChoice(3, Skills(All(1), Skill(3)), enemies: 4, dead: 2));
        }

        [Test]
        public void UnaffordableAllEnemiesSkill_DoesNotNarrow()
        {
            Assert.AreEqual(1, FirstChoice(2, Skills(All(3), Skill(1)), enemies: 3));
        }

        private const EnergyUse Save = EnergyUse.SaveForHighestCost;

        [Test]
        public void Save_WaitsForTheCostliest()
        {
            Assert.IsNull(FirstChoice(2, Skills(Skill(1), Skill(2), Skill(3)), energyUse: Save));
        }

        [Test]
        public void Save_UsesTheCostliestWhenCharged()
        {
            Assert.AreEqual(2, FirstChoice(3, Skills(Skill(1), Skill(2), Skill(3)), energyUse: Save));
        }

        [Test]
        public void Save_TiePicksTheEarlier()
        {
            Assert.AreEqual(0, FirstChoice(3, Skills(Skill(3), Skill(1), Skill(3)), energyUse: Save));
        }

        [Test]
        public void Save_SkipsSkillsAboveMaxEnergy()
        {
            Assert.AreEqual(0, FirstChoice(1, Skills(Skill(1), Skill(4)), energyUse: Save, maxEnergy: 3));
        }

        [Test]
        public void Save_WithOnlySkillsAboveMaxEnergy_IsBasicAttack()
        {
            Assert.IsNull(FirstChoice(3, Skills(Skill(4)), energyUse: Save, maxEnergy: 3));
        }

        [Test]
        public void Save_WithOnlyPassives_IsBasicAttack()
        {
            Assert.IsNull(FirstChoice(3, Skills(Passive(SkillTrigger.OnTurnEnd, TargetType.Self, new HealEffect(10))), energyUse: Save));
        }

        /// <summary>목표에 닿은 턴은 바로 쓰기와 같은 후보에서 고른다. 적이 많으면 전체 공격이 코스트 높은 단일 공격보다 앞선다.</summary>
        [Test]
        public void Save_WhenCharged_StillPrefersAllEnemiesSkill()
        {
            Assert.AreEqual(0, FirstChoice(3, Skills(All(2), Skill(3)), enemies: 3, energyUse: Save));
        }

        [Test]
        public void Save_ChargesWithBasicAttacksBetweenSkills()
        {
            var setup = Setup(Player(energy: new EnergySetup(3, 2, 0, 1), skills: new[] { Skill(1), Skill(3) }), Enemy(0, hp: 100000));
            setup.AutoBattlePolicy = Policy(energyUse: Save);
            var kit = new BattleTestKit(setup);
            kit.Step(14);

            CollectionAssert.AreEqual(new int?[] { null, 1, null, null, null, 1, null }, kit.PlayerChoices().Select(choice => choice.SkillInstanceId));
        }

        private const EnergyUse Rotate = EnergyUse.Rotate;

        /// <summary>자동전투로 판을 돌려 플레이어가 고른 스킬 번호를 차례로 얻는다. 적은 잘 죽지 않는다.</summary>
        private static int?[] RotateChoices(EnergySetup energy, int steps, int enemies = 1, params SkillDef[] skills)
        {
            var setup = Setup(Player(energy: energy, skills: skills), Enumerable.Range(0, enemies).Select(slot => Enemy(slot, hp: 100000)).ToArray());
            setup.AutoBattlePolicy = Policy(energyUse: Rotate);
            var kit = new BattleTestKit(setup);
            kit.Step(steps);
            return kit.PlayerChoices().Select(choice => choice.SkillInstanceId).ToArray();
        }

        /// <summary>둘 다 쓰지 않았으면 비싼 것부터, 그 뒤로는 덜 쓴 것을 목표로 일반 공격으로 모았다 쓴다.</summary>
        [Test]
        public void Rotate_ChargesForTheLeastUsedSkill()
        {
            CollectionAssert.AreEqual(new int?[] { null, 1, null, 0, null, null, null, 1 },
                RotateChoices(new EnergySetup(3, 2, 0, 1), 16, 1, Skill(1), Skill(3)));
        }

        [Test]
        public void Rotate_TiePicksTheEarlier()
        {
            CollectionAssert.AreEqual(new int?[] { 0, 1, 0, 1 }, RotateChoices(new EnergySetup(3, 3, 1, 0), 8, 1, Skill(1), Skill(1)));
        }

        [Test]
        public void Rotate_SkipsSkillsAboveMaxEnergy_AndHeals()
        {
            Assert.AreEqual(0, FirstChoice(3, Skills(Skill(1), Skill(4), Heal(3)), energyUse: Rotate, maxEnergy: 3));
        }

        [Test]
        public void Rotate_WithOnlyPassives_IsBasicAttack()
        {
            Assert.IsNull(FirstChoice(3, Skills(Passive(SkillTrigger.OnTurnEnd, TargetType.Self, new HealEffect(10))), energyUse: Rotate));
        }

        /// <summary>적이 PreferAoeWhenEnemies 마리 이상이면 전체 공격끼리만 돌려 쓰고, 덜 쓴 단일 공격이 있어도 쓰지 않는다.</summary>
        [Test]
        public void Rotate_WithManyEnemies_RotatesAllEnemiesSkillsOnly()
        {
            CollectionAssert.AreEqual(new int?[] { 0, 0, 0 }, RotateChoices(new EnergySetup(3, 3, 3, 0), 20, 3, All(3), Skill(1)).Take(3));
            CollectionAssert.AreEqual(new int?[] { 0, 1, 0 }, RotateChoices(new EnergySetup(3, 3, 3, 0), 20, 2, All(3), Skill(1)).Take(3));
        }

        [Test]
        public void Rotate_HealFirst_HealsWhileCharging()
        {
            Assert.AreEqual(2, FirstChoice(1, Skills(Skill(1), All(3), Heal(1)), damage: 50, energyUse: Rotate, healFirst: true));
        }

        [Test]
        public void Rotate_HealFirst_AboveThreshold_KeepsCharging()
        {
            Assert.IsNull(FirstChoice(1, Skills(Skill(3), Heal(1)), damage: 49, energyUse: Rotate, healFirst: true));
        }

        /// <summary>손으로 쓴 것도 쓴 횟수에 들어가므로, 도중에 자동전투를 켜면 손으로 쓰지 않은 스킬부터 쓴다.</summary>
        [Test]
        public void Rotate_CountsSkillsChosenByHand()
        {
            var setup = Setup(Player(energy: new EnergySetup(3, 3, 1, 0), skills: new[] { Skill(1), Skill(1) }), Enemy(0, hp: 100000));
            setup.AutoBattlePolicy = Policy(energyUse: Rotate);
            setup.AutoBattle = false;
            var kit = new BattleTestKit(setup);
            Assert.AreEqual(StepResult.WaitingForInput, kit.Step());
            Assert.IsTrue(kit.Battle.SubmitAction(ActionType.Skill, 0));
            kit.Step(2);

            kit.Battle.SetAutoBattle(true);
            kit.Step(4);

            CollectionAssert.AreEqual(new int?[] { 0, 1, 0 }, kit.PlayerChoices().Select(choice => choice.SkillInstanceId));
            CollectionAssert.AreEqual(new[] { Chooser.Manual, Chooser.AutoBattle, Chooser.AutoBattle }, kit.PlayerChoices().Select(choice => choice.ChosenBy.Value));
            CollectionAssert.AreEqual(new[] { 2, 1 }, kit.Unit(0).Skills.Select(skill => skill.UsesThisBattle));
        }

        /// <summary>쓴 횟수는 행동으로 고른 능동 스킬만 센다. 일반 공격과 패시브 발동은 세지 않고, 로그에는 나오지 않는다.</summary>
        [Test]
        public void UsesThisBattle_CountsChosenActiveSkillsOnly()
        {
            var passive = Passive(SkillTrigger.OnTurnEnd, TargetType.Self, new HealEffect(10));
            var setup = Setup(Player(energy: new EnergySetup(3, 2, 0, 1), skills: new[] { Skill(1), Skill(3), passive }), Enemy(0, hp: 100000));
            setup.AutoBattlePolicy = Policy(energyUse: Rotate);
            var kit = new BattleTestKit(setup);
            kit.Step(16);

            var skills = kit.Unit(0).Skills;
            var chosen = kit.PlayerChoices().Select(choice => choice.SkillInstanceId).ToArray();
            CollectionAssert.AreEqual(skills.Select(skill => chosen.Count(id => id == skill.InstanceId)), skills.Select(skill => skill.UsesThisBattle));
            Assert.AreEqual(0, skills.Single(skill => skill.Def.Kind == SkillKind.Passive).UsesThisBattle);
            Assert.Greater(kit.Battle.State.Events.Count(e => e.Type == EventType.PassiveTriggered), 0);
            StringAssert.DoesNotContain("uses", BattleLogText.Write(kit.Battle.State).ToLowerInvariant());
        }

        /// <summary>Rotate 는 플레이어에게만 쓴다. 몬스터는 같은 정책에서도 바로 쓴다.</summary>
        [TestCase(UnitType.Boss)]
        [TestCase(UnitType.Elite)]
        public void Rotate_DoesNotApplyToMonsters(UnitType unitType)
        {
            var setup = Setup(Player(), Enemy(0, unitType: unitType, energy: new EnergySetup(3, 3, 0, 0), skills: new[] { Skill(1), Skill(1) }));
            setup.AutoBattlePolicy = Policy(energyUse: Rotate);
            var kit = new BattleTestKit(setup);
            kit.Step(4);

            CollectionAssert.AreEqual(new int?[] { 0, 0 }, kit.Choices(1).Select(choice => choice.SkillInstanceId));
        }

        [Test]
        public void HealFirst_BeatsACostlierSkill()
        {
            Assert.AreEqual(1, FirstChoice(3, Skills(Skill(3), Heal(1)), damage: 50, healFirst: true));
        }

        [Test]
        public void HealFirst_HealsWhileSaving()
        {
            Assert.AreEqual(2, FirstChoice(1, Skills(Skill(1), All(3), Heal(1)), damage: 50, energyUse: Save, healFirst: true));
        }

        [Test]
        public void HealFirst_AboveThreshold_KeepsSaving()
        {
            Assert.IsNull(FirstChoice(1, Skills(Skill(1), All(3), Heal(1)), damage: 49, energyUse: Save, healFirst: true));
        }

        [Test]
        public void HealFirst_PicksByPriorityAmongHeals()
        {
            Assert.AreEqual(1, FirstChoice(3, Skills(Heal(1), Heal(2), Skill(3)), damage: 60, healFirst: true));
        }

        [Test]
        public void HealFirst_UnaffordableHeal_FallsBackToTheRule()
        {
            Assert.AreEqual(0, FirstChoice(1, Skills(Skill(1), Heal(2)), damage: 60, healFirst: true));
        }

        [Test]
        public void HealFirst_Off_ComparesHealByCost()
        {
            Assert.AreEqual(0, FirstChoice(3, Skills(Skill(3), Heal(1)), damage: 50));
        }

        /// <summary>
        /// 모았다 쓰기와 회복 먼저는 플레이어 자동전투의 규칙이다. 패턴 없는 보스는 첫 턴에 바로 쓰고 회복을 앞세우지 않는다.
        /// 보스는 턴이 시작하면 damage 만큼 다친다.
        /// </summary>
        [TestCase(1, 0)]
        [TestCase(3, 600)]
        public void BossWithoutPattern_IgnoresSaveAndHealFirst(int energy, int damage)
        {
            var setup = Setup(Player(),
                Enemy(0, spd: 20, unitType: UnitType.Boss, energy: new EnergySetup(3, energy, 0, 1), skills: new[] { Heal(1), Skill(energy), Skill(3) }));
            setup.AutoBattlePolicy = Policy(energyUse: Save, healFirst: true);
            var kit = new BattleTestKit(setup);
            kit.On(TriggerType.TurnStart, 1, () =>
            {
                if (damage > 0) kit.DealPiercing(1, damage, 0);
            });
            kit.Step();

            Assert.AreEqual(1, kit.Choices(1)[0].SkillInstanceId);
        }

        [Test]
        public void AutoBattleTurnedOnWhileWaiting_ChoosesByPolicy()
        {
            var setup = Setup(Player(energy: new EnergySetup(3, 2, 0, 0), skills: new[] { Skill(1), Skill(2) }), Enemy(0));
            setup.AutoBattle = false;
            var kit = new BattleTestKit(setup);
            Assert.AreEqual(StepResult.WaitingForInput, kit.Step());

            kit.Battle.SetAutoBattle(true);
            kit.Step();

            Assert.AreEqual(1, kit.PlayerChoices()[0].SkillInstanceId);
            Assert.AreEqual(Chooser.AutoBattle, kit.PlayerChoices()[0].ChosenBy);
        }

        /// <summary>플레이어 뒤에 unit 1 이 행동하는 판.</summary>
        private static BattleTestKit Monster(UnitType unitType, EnergySetup energy, params SkillDef[] skills)
        {
            return new BattleTestKit(Setup(Player(), Enemy(0, unitType: unitType, energy: energy, skills: skills)));
        }

        [Test]
        public void BossCountsTheOtherSideAsEnemies()
        {
            var setup = Setup(Player(),
                Enemy(0, spd: 20, unitType: UnitType.Boss, energy: new EnergySetup(3, 3, 0, 0), skills: new[] { All(1), Skill(2) }),
                Enemy(1),
                Enemy(2));
            var kit = new BattleTestKit(setup);
            kit.Step();

            Assert.AreEqual(1, kit.Choices(1)[0].SkillInstanceId);
        }

        [TestCase(UnitType.Normal)]
        [TestCase(UnitType.Elite)]
        public void MonsterWithoutEnergy_AttacksWithoutChoosing(UnitType unitType)
        {
            var kit = Monster(unitType, null);
            kit.Rules.Pattern = unit => null;
            kit.Step(2);

            var choice = kit.Choices(1)[0];
            Assert.AreEqual(ActionType.BasicAttack, choice.Action);
            Assert.IsNull(choice.ChosenBy);
            Assert.IsNull(choice.EnergyBefore);
            Assert.IsNull(choice.EnergyAfter);
            Assert.AreEqual(0, kit.Count("TryGetPattern 1"));
        }

        [TestCase(UnitType.Boss)]
        [TestCase(UnitType.Elite)]
        public void MonsterWithoutPattern_ChargesThenUsesTheSkill(UnitType unitType)
        {
            var kit = Monster(unitType, new EnergySetup(3, 0, 0, 1), Skill(2));
            kit.Step(12);

            var choices = kit.Choices(1);
            CollectionAssert.AreEqual(new int?[] { null, null, 0, null, null, 0 }, choices.Select(choice => choice.SkillInstanceId));
            CollectionAssert.AreEqual(Enumerable.Repeat((Chooser?)Chooser.AutoBattle, 6), choices.Select(choice => choice.ChosenBy));
        }

        /// <summary>패턴이 언제나 코스트 3 스킬을 가리키는 보스의 첫 선택.</summary>
        private static ActionChosenPayload PatternSkillChoice(BattleTestKit kit)
        {
            kit.Rules.Pattern = unit => unit.Skills[0];
            kit.Step(2);
            return kit.Choices(1)[0];
        }

        [Test]
        public void PatternSkill_IsUsedWhenAffordable()
        {
            var kit = Monster(UnitType.Boss, new EnergySetup(3, 3, 0, 1), Skill(3));

            var choice = PatternSkillChoice(kit);

            Assert.AreEqual(ActionType.Skill, choice.Action);
            Assert.AreEqual(0, choice.SkillInstanceId);
            Assert.AreEqual(Chooser.Pattern, choice.ChosenBy);
            Assert.AreEqual(0, kit.Unit(1).Energy);
        }

        [Test]
        public void UnaffordablePatternSkill_BecomesBasicAttack()
        {
            var kit = Monster(UnitType.Boss, new EnergySetup(3, 2, 0, 1), Skill(3));

            var choice = PatternSkillChoice(kit);

            Assert.AreEqual(ActionType.BasicAttack, choice.Action);
            Assert.IsNull(choice.SkillInstanceId);
            Assert.AreEqual(Chooser.Pattern, choice.ChosenBy);
            Assert.AreEqual(3, kit.Unit(1).Energy);
        }

        [Test]
        public void PatternBasicAttack_IgnoresUsableSkills()
        {
            var kit = Monster(UnitType.Boss, new EnergySetup(3, 3, 0, 1), Skill(1));
            kit.Rules.Pattern = unit => null;
            kit.Step(2);

            var choice = kit.Choices(1)[0];
            Assert.AreEqual(ActionType.BasicAttack, choice.Action);
            Assert.AreEqual(Chooser.Pattern, choice.ChosenBy);
            Assert.AreEqual(3, kit.Unit(1).Energy);
        }

        [Test]
        public void PatternSkillOfAnotherUnit_Throws()
        {
            var setup = Setup(Player(energy: new EnergySetup(3, 0, 0, 0), skills: Skill(1)),
                Enemy(0, unitType: UnitType.Boss, energy: new EnergySetup(3, 3, 0, 1), skills: Skill(1)));
            var kit = new BattleTestKit(setup);
            kit.Rules.Pattern = unit => kit.Unit(0).Skills[0];
            kit.Step();
            var events = kit.Battle.State.Events.Count;

            Assert.Throws<ArgumentException>(() => kit.Step());

            // 턴 시작까지만 남는다.
            CollectionAssert.AreEqual(new[] { EventType.TurnStarted }, kit.EventTypes().Skip(events));
            Assert.AreEqual(3, kit.Unit(1).Energy);
            Assert.AreEqual(1000, kit.Unit(0).CurrentHp);
        }

        [TestCase(true)]
        [TestCase(false)]
        public void Pattern_CannotChangeTheBattle(bool damage)
        {
            var kit = Monster(UnitType.Boss, new EnergySetup(3, 2, 0, 1), Skill(1));
            kit.Rules.Pattern = unit =>
            {
                if (damage) kit.Kill(1);
                else kit.Battle.ChangeEnergy(unit, 1, unit);
                return null;
            };
            kit.Step();
            var events = kit.Battle.State.Events.Count;
            var hp = kit.Unit(1).CurrentHp;

            Assert.Throws<InvalidOperationException>(() => kit.Step());

            CollectionAssert.AreEqual(new[] { EventType.TurnStarted }, kit.EventTypes().Skip(events));
            Assert.AreEqual(2, kit.Unit(1).Energy);
            Assert.AreEqual(hp, kit.Unit(1).CurrentHp);
        }

        [Test]
        public void PlayerAutoBattle_DoesNotAskThePattern()
        {
            var setup = Setup(Player(energy: new EnergySetup(3, 1, 0, 0), skills: Skill(1)), Enemy(0));
            var kit = new BattleTestKit(setup);
            kit.Rules.Pattern = unit => null;
            kit.Step();

            Assert.AreEqual(0, kit.PlayerChoices()[0].SkillInstanceId);
            Assert.AreEqual(Chooser.AutoBattle, kit.PlayerChoices()[0].ChosenBy);
            Assert.AreEqual(0, kit.Count("TryGetPattern 0"));
        }

        [TestCase((SkillPriority)99, 50, 3, "skillPriority")]
        [TestCase(SkillPriority.HighestCost, -1, 3, "healThresholdPercent")]
        [TestCase(SkillPriority.HighestCost, 101, 3, "healThresholdPercent")]
        [TestCase(SkillPriority.HighestCost, 50, 0, "preferAoeWhenEnemies")]
        [TestCase(SkillPriority.HighestCost, 50, -1, "preferAoeWhenEnemies")]
        [TestCase(SkillPriority.HighestCost, 50, 3, "energyUse", (EnergyUse)99)]
        public void InvalidPolicy_Throws(SkillPriority priority, int healThresholdPercent, int preferAoeWhenEnemies, string name,
            EnergyUse energyUse = EnergyUse.Immediate)
        {
            var exception = Assert.Throws<ArgumentException>(
                () => new AutoBattlePolicy(priority, healThresholdPercent, preferAoeWhenEnemies, energyUse, false));
            StringAssert.Contains(name, exception.Message);
        }

        [Test]
        public void MissingPolicy_Throws()
        {
            var setup = Setup(Player(), Enemy(0));
            setup.AutoBattlePolicy = null;

            AssertRejected(setup, "autoBattlePolicy");
        }
    }
}
