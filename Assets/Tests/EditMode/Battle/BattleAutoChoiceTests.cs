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
            int hp = 100, int damage = 0, int enemies = 1, int dead = 0)
        {
            var player = Player(hp: hp, energy: new EnergyConfig(3, energy, 0, 0), skills: skills);
            var setup = Setup(player, Enumerable.Range(0, enemies).Select(slot => Enemy(slot)).ToArray());
            setup.AutoBattlePolicy = Policy(priority);
            var kit = new BattleTestKit(setup);
            kit.On(TriggerType.TurnStart, 0, () =>
            {
                kit.Battle.ApplyDamage(kit.Unit(0), damage, kit.Unit(1));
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

        [Test]
        public void AutoBattleTurnedOnWhileWaiting_ChoosesByPolicy()
        {
            var setup = Setup(Player(energy: new EnergyConfig(3, 2, 0, 0), skills: new[] { Skill(1), Skill(2) }), Enemy(0));
            setup.AutoBattle = false;
            var kit = new BattleTestKit(setup);
            Assert.AreEqual(StepResult.WaitingForInput, kit.Step());

            kit.Battle.SetAutoBattle(true);
            kit.Step();

            Assert.AreEqual(1, kit.PlayerChoices()[0].SkillInstanceId);
            Assert.AreEqual(Chooser.AutoBattle, kit.PlayerChoices()[0].ChosenBy);
        }

        /// <summary>플레이어 뒤에 unit 1 이 행동하는 판.</summary>
        private static BattleTestKit Monster(UnitType unitType, EnergyConfig energy, params SkillDef[] skills)
        {
            return new BattleTestKit(Setup(Player(), Enemy(0, unitType: unitType, energy: energy, skills: skills)));
        }

        [Test]
        public void BossCountsTheOtherSideAsEnemies()
        {
            var setup = Setup(Player(),
                Enemy(0, spd: 20, unitType: UnitType.Boss, energy: new EnergyConfig(3, 3, 0, 0), skills: new[] { All(1), Skill(2) }),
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
            var kit = Monster(unitType, new EnergyConfig(3, 0, 0, 1), Skill(2));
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
            var kit = Monster(UnitType.Boss, new EnergyConfig(3, 3, 0, 1), Skill(3));

            var choice = PatternSkillChoice(kit);

            Assert.AreEqual(ActionType.Skill, choice.Action);
            Assert.AreEqual(0, choice.SkillInstanceId);
            Assert.AreEqual(Chooser.Pattern, choice.ChosenBy);
            Assert.AreEqual(0, kit.Unit(1).Energy);
        }

        [Test]
        public void UnaffordablePatternSkill_BecomesBasicAttack()
        {
            var kit = Monster(UnitType.Boss, new EnergyConfig(3, 2, 0, 1), Skill(3));

            var choice = PatternSkillChoice(kit);

            Assert.AreEqual(ActionType.BasicAttack, choice.Action);
            Assert.IsNull(choice.SkillInstanceId);
            Assert.AreEqual(Chooser.Pattern, choice.ChosenBy);
            Assert.AreEqual(3, kit.Unit(1).Energy);
        }

        [Test]
        public void PatternBasicAttack_IgnoresUsableSkills()
        {
            var kit = Monster(UnitType.Boss, new EnergyConfig(3, 3, 0, 1), Skill(1));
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
            var setup = Setup(Player(energy: new EnergyConfig(3, 0, 0, 0), skills: Skill(1)),
                Enemy(0, unitType: UnitType.Boss, energy: new EnergyConfig(3, 3, 0, 1), skills: Skill(1)));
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
            var kit = Monster(UnitType.Boss, new EnergyConfig(3, 2, 0, 1), Skill(1));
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
            var setup = Setup(Player(energy: new EnergyConfig(3, 1, 0, 0), skills: Skill(1)), Enemy(0));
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
        public void InvalidPolicy_Throws(SkillPriority priority, int healThresholdPercent, int preferAoeWhenEnemies, string name)
        {
            var exception = Assert.Throws<ArgumentException>(
                () => new AutoBattlePolicy(priority, healThresholdPercent, preferAoeWhenEnemies));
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
