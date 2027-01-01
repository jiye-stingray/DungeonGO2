using System;
using System.Collections.Generic;
using System.Linq;
using DungeonGO2.Battle;
using NUnit.Framework;
using static DungeonGO2.Tests.EditMode.Battle.BattleTestKit;

namespace DungeonGO2.Tests.EditMode.Battle
{
    /// <summary>10 규칙 8-3, 8-4 의 조건부 피해와, 행동을 정해 둔 패시브. 플레이어는 유닛 0 이고 먼저 움직인다.</summary>
    public class BattleConditionalDamageTests
    {
        /// <summary>독 2스택 이상인 적에게 스킬 피해 +50. 스탯의 DmgDealt 1 이 있어 공격 측 층은 101 에서 시작한다.</summary>
        private static SkillDef Hunter(DamageKind kind = DamageKind.Skill, int minStacks = 2, int bonus = 50, string id = "hunter")
        {
            return new SkillDef(id, SkillTrigger.Always, TargetType.Self, new EffectDef[0], conditionalDamage: new ConditionalDamage(Poison, minStacks, kind, bonus));
        }

        private static SkillDef Envenom(int stacks = 2) => Active(1, TargetType.SingleEnemy, "envenom", new ApplyStatusEffect(Poison, 100, stacks));

        private static SkillDef Strike => Active(1, TargetType.SingleEnemy, "strike", new DamageEffect(100));

        private static UnitSetup Hero(params SkillDef[] skills) => Player(1000, 100, 10, new EnergySetup(9, 9, 0, 0), skills);

        /// <summary>플레이어 턴마다 그 스킬을 쓴다. null 은 일반 공격이다.</summary>
        private static BattleTestKit Use(BattleSetup setup, params int?[] skills)
        {
            var kit = Waiting(setup);
            foreach (var skill in skills)
            {
                Assert.IsTrue(kit.Battle.SubmitAction(skill == null ? ActionType.BasicAttack : ActionType.Skill, skill));
                while (kit.Step() == StepResult.Advanced) { }
            }

            return kit;
        }

        /// <summary>플레이어가 준 피해를 "종류 공격측층 조건부" 로.</summary>
        private static string[] Hits(BattleTestKit kit)
        {
            return kit.Battle.State.Events.Where(e => e.ActorId == 0 && (e.Type == EventType.Damaged || e.Type == EventType.StatusTicked))
                .Select(e => e.Payload as DamageResult ?? ((StatusTickedPayload)e.Payload).Damage)
                .Select(hit => hit.Kind + " " + (hit.Layers.TryGetValue(DamageLayer.Attacker, out var layer) ? layer.ToString() : "-") + " "
                    + string.Join(",", hit.ConditionalBonuses.Select(bonus => bonus.SkillInstanceId + ":" + bonus.SkillId + ":" + bonus.BonusPercent)))
                .ToArray();
        }

        [Test]
        public void Bonus_IsAddedToTheAttackerLayer_OnlyWhenTheTargetHasEnoughStacks()
        {
            // 스택 0 에서 치고, 2스택을 건 뒤 친다. 적의 턴 시작에 독이 틱한다.
            var kit = Use(Setup(Hero(Strike, Envenom(), Hunter()), Enemy(0, hp: 100000)), 0, 1, 0);

            CollectionAssert.AreEqual(new[] { "Skill 101 ", "Dot - ", "Skill 151 2:hunter:50", "Dot - " }, Hits(kit));
        }

        [Test]
        public void Bonus_NeedsTheMinimumStacks()
        {
            var kit = Use(Setup(Hero(Strike, Envenom(1), Hunter(minStacks: 2)), Enemy(0, hp: 100000)), 1, 0, 1, 0);

            CollectionAssert.AreEqual(new[] { "Dot - ", "Skill 101 ", "Dot - ", "Dot - ", "Skill 151 2:hunter:50", "Dot - " }, Hits(kit));
        }

        [Test]
        public void Bonus_FollowsTheDamageKind()
        {
            var kit = Use(Setup(Hero(Strike, Envenom(), Hunter(DamageKind.Basic)), Enemy(0, hp: 100000)), 1, 0, null);

            CollectionAssert.AreEqual(new[] { "Dot - ", "Skill 101 ", "Dot - ", "Basic 151 2:hunter:50", "Dot - " }, Hits(kit));
        }

        [Test]
        public void EveryHit_LooksAtTheTargetJustBeforeItLands()
        {
            // 피해, 독 2스택, 피해 순서의 스킬 하나. 앞 피해는 독이 붙기 전, 뒤 피해는 붙은 뒤다.
            var combo = Active(1, TargetType.SingleEnemy, "combo", new DamageEffect(100), new ApplyStatusEffect(Poison, 100, 2), new DamageEffect(100));
            var kit = Use(Setup(Hero(combo, Hunter()), Enemy(0, hp: 100000)), 0);

            CollectionAssert.AreEqual(new[] { "Skill 101 ", "Skill 151 1:hunter:50", "Dot - " }, Hits(kit));
        }

        [Test]
        public void SeveralBonuses_AddUp_InSkillOrder()
        {
            var kit = Use(Setup(Hero(Envenom(), Strike, Hunter(id: "a"), Hunter(bonus: 25, id: "b")), Enemy(0, hp: 100000)), 0, 1);

            CollectionAssert.AreEqual(new[] { "Dot - ", "Skill 176 2:a:50,3:b:25", "Dot - " }, Hits(kit));
        }

        [Test]
        public void Bonus_ChangesOnlyTheDamage_NotTheRandomNumbers()
        {
            // 편차와 치명타가 있는 같은 판에서 조건부 피해만 넣고 빼 본다. 난수 순서가 같으므로 층마다 같은 값을 뽑는다.
            BattleTestKit Play(bool hunter)
            {
                var skills = hunter ? new[] { Strike, Envenom(), Hunter() } : new[] { Strike, Envenom() };
                var setup = Setup(Player(1000, 100, 10, new EnergySetup(9, 9, 0, 0), skills), Enemy(0, hp: 100000));
                setup.Player.BaseStats = Changed(setup.Player.BaseStats, (StatType.CritRate, 50));
                setup.Config.Damage = Damage(5);
                return Use(setup, 1, 0, 0, 0);
            }

            string Rolls(BattleTestKit kit) => string.Join(" ", kit.Battle.State.Events.Select(e => e.Payload).OfType<DamageResult>()
                .Select(hit => hit.IsCrit + ":" + hit.Layers[DamageLayer.Variance]));

            Assert.AreEqual(Rolls(Play(false)), Rolls(Play(true)));
            Assert.AreNotEqual(Play(false).Unit(1).CurrentHp, Play(true).Unit(1).CurrentHp);
        }

        [Test]
        public void TextLog_ShowsTheBonusOnlyWhenItApplies()
        {
            var kit = Use(Setup(Hero(Strike, Envenom(), Hunter()), Enemy(0, hp: 100000)), 0, 1, 0);
            var damaged = BattleLogText.Write(kit.Battle.State).Split('\n').Where(line => line.Contains(" Damaged actor=0 ")).ToArray();

            Assert.AreEqual(2, damaged.Length);
            Assert.IsFalse(damaged[0].Contains("conditional="));
            StringAssert.EndsWith(" layers=Defense:99,Attacker:151,Target:100,Crit:100,Variance:100 conditional=2:hunter:50", damaged[1]);
        }

        [Test]
        public void MonsterPassive_CanHaveABonusToo()
        {
            // 적이 전투를 시작할 때 플레이어에게 독을 걸고, 독 걸린 상대에게 일반 공격 +50 이다.
            var opening = Passive("opening", SkillTrigger.OnBattleStart, TargetType.SingleEnemy, new ApplyStatusEffect(Poison));
            var kit = Use(Setup(Hero(Strike), Enemy(0, hp: 100000, atk: 100, skills: new[] { opening, Hunter(DamageKind.Basic, minStacks: 1) })), 0);

            var enemyHit = kit.Battle.State.Events.Where(e => e.Type == EventType.Damaged && e.ActorId == 1).Select(e => (DamageResult)e.Payload).Single();
            Assert.AreEqual("151 2:hunter:50", enemyHit.Layers[DamageLayer.Attacker] + " " + string.Join(",", enemyHit.ConditionalBonuses.Select(bonus => bonus.SkillInstanceId + ":" + bonus.SkillId + ":" + bonus.BonusPercent)));
        }

        // 행동을 정해 둔 패시브

        [Test]
        public void OnAttack_LimitedToBasicAttack_DoesNotFireForSkills()
        {
            var basicOnly = new SkillDef("poison_on_basic", SkillTrigger.OnAttack, TargetType.ActionTarget, new[] { new ApplyStatusEffect(Poison) }, triggerAction: ActionType.BasicAttack);
            var kit = Use(Setup(Hero(Strike, basicOnly), Enemy(0, hp: 100000)), 0, null, 0, null);

            var fired = kit.Battle.State.Events.Where(e => e.Type == EventType.PassiveTriggered).Select(e => e.Origin.ActivationId).ToArray();
            var actions = kit.PlayerChoices().Select(choice => choice.Action.ToString()).ToArray();
            CollectionAssert.AreEqual(new[] { "Skill", "BasicAttack", "Skill", "BasicAttack" }, actions);
            Assert.AreEqual(2, fired.Length);
            Assert.AreEqual(2, kit.Unit(1).Statuses.Single().Stacks);
        }

        [Test]
        public void OnAfterAction_LimitedToSkills_DoesNotFireForBasicAttacks()
        {
            var skillOnly = new SkillDef("poison_after_skill", SkillTrigger.OnAfterAction, TargetType.ActionTarget, new[] { new ApplyStatusEffect(Poison) }, triggerAction: ActionType.Skill);
            var kit = Use(Setup(Hero(Strike, skillOnly), Enemy(0, hp: 100000)), null, 0, null);

            Assert.AreEqual(1, kit.Battle.State.Events.Count(e => e.Type == EventType.PassiveTriggered));
        }

        [Test]
        public void OnKill_LimitedToBasicAttack_CountsOnlyBasicKills()
        {
            var energy = new SkillDef("kill_energy", SkillTrigger.OnKill, TargetType.Self, new[] { new EnergyEffect(1) }, triggerAction: ActionType.BasicAttack, maxTriggersPerTurn: 5);
            var kill = Active(1, TargetType.SingleEnemy, "kill", new DamageEffect(10000));
            var kit = Use(Setup(Hero(kill, energy), Enemy(0, hp: 10), Enemy(1, hp: 10)), 0, null);

            Assert.AreEqual(1, kit.Battle.State.Events.Count(e => e.Type == EventType.PassiveTriggered));
        }

        // 정의

        private static TestCaseData Wrong(string word, Action create) => new TestCaseData(word, create).SetName("WrongConditional_Throws(" + word + ")");

        private static IEnumerable<TestCaseData> WrongDefinitions()
        {
            yield return Wrong("conditionalDamage status is null", () => new ConditionalDamage(null, 1, DamageKind.Skill, 50));
            yield return Wrong("minStacks of status_poison must be between 1 and 5", () => new ConditionalDamage(Poison, 0, DamageKind.Skill, 50));
            yield return Wrong("minStacks of status_poison must be between 1 and 5 ", () => new ConditionalDamage(Poison, 6, DamageKind.Skill, 50));
            yield return Wrong("damageKind of conditionalDamage must be Basic or Skill", () => new ConditionalDamage(Poison, 1, DamageKind.Dot, 50));
            yield return Wrong("damageKind of conditionalDamage must be Basic or Skill ", () => new ConditionalDamage(Poison, 1, DamageKind.True, 50));
            yield return Wrong("bonusPercent must be greater than 0", () => new ConditionalDamage(Poison, 1, DamageKind.Skill, 0));
            yield return Wrong("conditionalDamage is only for passives", () => new SkillDef("s", SkillTrigger.OnSelect, TargetType.SingleEnemy, new[] { new DamageEffect(100) }, 1,
                conditionalDamage: new ConditionalDamage(Poison, 1, DamageKind.Skill, 50)));
            yield return Wrong("an Always passive needs conditionalDamage", () => new SkillDef("s", SkillTrigger.Always, TargetType.Self, new EffectDef[0]));
            yield return Wrong("effects of an Always passive must be empty", () => new SkillDef("s", SkillTrigger.Always, TargetType.Self, new[] { new HealEffect(10) },
                conditionalDamage: new ConditionalDamage(Poison, 1, DamageKind.Skill, 50)));
            yield return Wrong("chance and maxTriggersPerTurn are not used by Always", () => new SkillDef("s", SkillTrigger.Always, TargetType.Self, new EffectDef[0], chance: 50,
                conditionalDamage: new ConditionalDamage(Poison, 1, DamageKind.Skill, 50)));
            yield return Wrong("triggerAction is only for OnAttack, OnAfterAction and OnKill", () => new SkillDef("s", SkillTrigger.OnHitTaken, TargetType.Attacker,
                new[] { new DamageEffect(100) }, triggerAction: ActionType.BasicAttack));
            yield return Wrong("triggerAction is unknown", () => new SkillDef("s", SkillTrigger.OnAttack, TargetType.ActionTarget, new[] { new DamageEffect(100) },
                triggerAction: (ActionType)9));
        }

        [TestCaseSource(nameof(WrongDefinitions))]
        public void WrongDefinition_Throws(string word, Action create)
        {
            StringAssert.Contains(word.Trim(), Assert.Throws<ArgumentException>(() => create()).Message);
        }

        [Test]
        public void ConditionalStatus_MustBeTheSameDefinitionAsTheOthers()
        {
            var otherPoison = new StatusDef("status_poison", StatusCategory.Dot, true, RefreshMode.Stack, 5, 3, 10);
            var other = new SkillDef("h", SkillTrigger.Always, TargetType.Self, new EffectDef[0], conditionalDamage: new ConditionalDamage(otherPoison, 1, DamageKind.Skill, 50));
            var error = Assert.Throws<ArgumentException>(() => new BattleSimulation(Setup(Hero(Envenom(), other), Enemy(0)), new TemporaryBattleRules()));

            StringAssert.Contains("status status_poison has two definitions", error.Message);
        }

        [Test]
        public void Data_ReadsTheVenomHunter()
        {
            var hunter = BattleDataFile.Skills["passive_venom_hunter"];
            var conditional = hunter.ConditionalDamage;

            Assert.AreEqual("OnAttack BasicAttack ActionTarget Passive 1", hunter.Trigger + " " + hunter.TriggerAction + " " + hunter.TargetType + " " + hunter.Kind + " " + hunter.Effects.Count);
            Assert.AreEqual("status_poison 3 Skill 50", string.Join(" ", conditional.Status.Id, conditional.MinStacks, conditional.Kind, conditional.BonusPercent));
            Assert.AreSame(BattleDataFile.Statuses["status_poison"], conditional.Status);
            Assert.AreEqual("60", hunter.AtLevel(2).ConditionalDamage.BonusPercent.ToString());
        }
    }
}
