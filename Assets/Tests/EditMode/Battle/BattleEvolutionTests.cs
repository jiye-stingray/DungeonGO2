using System.Collections.Generic;
using System.Linq;
using DungeonGO2.Battle;
using NUnit.Framework;
using static DungeonGO2.Tests.EditMode.Battle.BattleTestKit;

namespace DungeonGO2.Tests.EditMode.Battle
{
    /// <summary>
    /// 10 의 카드 표에서 진화한 스킬을 지금 효과 체계로 적을 수 있는지. 진화는 레벨 2 의 값에 효과 하나를 더한 다른 SkillDef 다(10 규칙 5).
    /// 진화한 스킬의 값은 AI 가 정한 임시값이고 skills.json 에 있다.
    /// </summary>
    public class BattleEvolutionTests
    {
        /// <summary>카드 표의 순서. 맹독 사냥꾼은 트리거가 바뀌어 따로 본다.</summary>
        private static readonly (string Skill, string Added)[] Cards =
        {
            ("skill_heal", "Shield 10hp"),
            ("skill_venom", "Status 100%1"),
            ("skill_shield_bash", "Shield 10hp"),
            ("skill_war_cry", "Energy 1"),
            ("skill_cleave", "Status 100%1"),
            ("passive_counter", "Shield 3hp"),
            ("passive_toxic_touch", "Status 100%1"),
            ("passive_last_stand", "Status 100%1"),
            ("passive_kill_energy", "Heal 5hp")
        };

        private static IEnumerable<string> CardSkills() => Cards.Select(card => card.Skill);

        private static SkillDef Skill(string id) => BattleDataFile.Skills[id];

        [TestCaseSource(nameof(CardSkills))]
        public void Evolved_IsLevelTwoWithOneMoreEffect(string id)
        {
            var two = Skill(id).AtLevel(2);
            var evolved = Skill(id + "_evolved");
            var added = Cards.Single(card => card.Skill == id).Added;

            Assert.AreEqual(BattleSkillLevelTests.Values(two).Replace(" chance ", " | " + added + " chance "), BattleSkillLevelTests.Values(evolved));
            Assert.AreEqual(two.Cost + " " + two.TargetType + " " + two.Trigger + " " + two.TriggerParam + " " + two.MaxTriggersPerTurn,
                evolved.Cost + " " + evolved.TargetType + " " + evolved.Trigger + " " + evolved.TriggerParam + " " + evolved.MaxTriggersPerTurn);
            Assert.AreEqual(0, evolved.Levels.Count);
        }

        [Test]
        public void EvolvedStatuses_AreTheCardTable()
        {
            Assert.AreEqual("status_poison", ((ApplyStatusEffect)Skill("skill_venom_evolved").Effects[2]).Grant.Status.Id);
            Assert.AreEqual("status_atk_down", ((ApplyStatusEffect)Skill("skill_cleave_evolved").Effects[1]).Grant.Status.Id);
            Assert.AreEqual("status_poison", ((ApplyStatusEffect)Skill("passive_toxic_touch_evolved").Effects[1]).Grant.Status.Id);
            var buff = (ApplyStatusEffect)Skill("passive_last_stand_evolved").Effects[1];
            Assert.AreEqual("status_atk_mod 2", buff.Grant.Status.Id + " " + buff.Grant.DurationTurns);
            Assert.AreEqual(TargetType.Self, Skill("skill_shield_bash_evolved").Effects[2].TargetType);
            Assert.AreEqual(TargetType.Self, Skill("passive_counter_evolved").Effects[1].TargetType);
        }

        [Test]
        public void VenomHunter_EvolvesIntoABasicAttackPoisoner()
        {
            var two = Skill("passive_venom_hunter").AtLevel(2);
            var evolved = Skill("passive_venom_hunter_evolved");

            Assert.AreEqual("Always Self", two.Trigger + " " + two.TargetType);
            Assert.AreEqual("OnAttack BasicAttack ActionTarget", evolved.Trigger + " " + evolved.TriggerAction + " " + evolved.TargetType);
            Assert.AreEqual("Status 100%1 chance 100", BattleSkillLevelTests.Values(evolved));
            Assert.AreEqual(two.ConditionalDamage.Status.Id + two.ConditionalDamage.MinStacks + two.ConditionalDamage.Kind + two.ConditionalDamage.BonusPercent,
                evolved.ConditionalDamage.Status.Id + evolved.ConditionalDamage.MinStacks + evolved.ConditionalDamage.Kind + evolved.ConditionalDamage.BonusPercent);
        }

        [Test]
        public void VenomHunterEvolved_PoisonsOnBasicAttacksOnly_AndBoostsSkillsOnFivePoison()
        {
            var hero = Player(1000, 100, 10, new EnergySetup(9, 9, 0, 0), Skill("skill_venom"), Skill("passive_venom_hunter_evolved"));
            var kit = Waiting(Setup(hero, Enemy(0, hp: 100000)));
            int Stacks() => kit.Unit(1).Statuses.SingleOrDefault(status => status.Def.Id == "status_poison")?.Stacks ?? 0;
            void Act(int? skill)
            {
                Assert.IsTrue(kit.Battle.SubmitAction(skill == null ? ActionType.BasicAttack : ActionType.Skill, skill));
                while (kit.Step() == StepResult.Advanced) { }
            }

            Act(null);
            Assert.AreEqual(1, Stacks());
            Act(0);
            Assert.AreEqual(3, Stacks());
            Act(null);
            Assert.AreEqual(4, Stacks());
            Act(null);
            Assert.AreEqual(5, Stacks());
            Act(0);

            var skillHits = kit.Battle.State.Events.Where(e => e.Type == EventType.Damaged && e.ActorId == 0).Select(e => (DamageResult)e.Payload)
                .Where(hit => hit.Kind == DamageKind.Skill).ToArray();
            Assert.AreEqual("0 1", string.Join(" ", skillHits.Select(hit => hit.ConditionalBonuses.Count)));
            Assert.AreEqual("161", skillHits[1].Layers[DamageLayer.Attacker].ToString());
        }

        private static IEnumerable<string> EvolvedSkills() => CardSkills().Append("passive_venom_hunter").Select(id => id + "_evolved");

        /// <summary>진화한 스킬을 가진 플레이어가 슬라임 셋과 자동전투로 끝까지 싸운다.</summary>
        [TestCaseSource(nameof(EvolvedSkills))]
        public void Evolved_RunsInABattle(string id)
        {
            foreach (var seed in new[] { 1, 2, 3 })
            {
                var setup = Setup(Player(1000, 100, 10, new EnergySetup(3, 1, 0, 1), Skill(id)), Enemy(0, 400, 60), Enemy(1, 400, 60), Enemy(2, 400, 60));
                setup.Seed = seed;
                var kit = new BattleTestKit(setup);
                while (kit.Step() != StepResult.Ended) { }

                Assert.AreNotEqual(Result.None, kit.Battle.State.Result, id);
            }
        }
    }
}
