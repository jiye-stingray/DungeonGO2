using System.Collections.Generic;
using System.Linq;
using DungeonGO2.Battle;
using NUnit.Framework;
using static DungeonGO2.Tests.EditMode.Battle.BattleTestKit;

namespace DungeonGO2.Tests.EditMode.Battle
{
    /// <summary>
    /// 10 의 카드 표에서 진화한 스킬을 지금 효과 체계로 적을 수 있는지. 진화는 레벨 2 의 값에 효과 하나를 더한 다른 SkillDef 다(10 규칙 5).
    /// 독침만 진화의 피해 계수가 레벨 2 보다 높다(레벨 2 120%, 진화 150%). 진화한 스킬의 값은 skills.json 에 있다.
    /// </summary>
    public class BattleEvolutionTests
    {
        /// <summary>카드 표의 순서. 맹독 사냥꾼은 더한 효과와 조건부 피해를 함께 보므로 따로 본다.</summary>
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

        /// <summary>진화하며 피해 계수도 바뀌는 카드: 레벨 2 의 계수와 진화의 계수.</summary>
        private static readonly Dictionary<string, (int LevelTwo, int Evolved)> EvolvedDamage = new Dictionary<string, (int, int)>
        {
            ["skill_venom"] = (120, 150)
        };

        private static IEnumerable<string> CardSkills() => Cards.Select(card => card.Skill);

        private static SkillDef Skill(string id) => BattleDataFile.Skills[id];

        [TestCaseSource(nameof(CardSkills))]
        public void Evolved_IsLevelTwoWithOneMoreEffect(string id)
        {
            var two = Skill(id).AtLevel(2);
            var evolved = Skill(id + "_evolved");
            var added = Cards.Single(card => card.Skill == id).Added;
            var expected = BattleSkillLevelTests.Values(two).Replace(" chance ", " | " + added + " chance ");
            if (EvolvedDamage.TryGetValue(id, out var damage)) expected = expected.Replace("Damage " + damage.LevelTwo + "x", "Damage " + damage.Evolved + "x");

            Assert.AreEqual(expected, BattleSkillLevelTests.Values(evolved));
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

        /// <summary>레벨 1 부터 일반 공격에 독을 건다. 진화하면 같은 시점에 독 건 대상을 스킬 피해로 한 번 더 친다.</summary>
        [Test]
        public void VenomHunter_EvolvesIntoABasicAttackPoisonerThatAlsoHits()
        {
            var two = Skill("passive_venom_hunter").AtLevel(2);
            var evolved = Skill("passive_venom_hunter_evolved");

            Assert.AreEqual("OnAttack BasicAttack ActionTarget", two.Trigger + " " + two.TriggerAction + " " + two.TargetType);
            Assert.AreEqual("OnAttack BasicAttack ActionTarget", evolved.Trigger + " " + evolved.TriggerAction + " " + evolved.TargetType);
            Assert.AreEqual("Status 100%1 chance 100", BattleSkillLevelTests.Values(two));
            Assert.AreEqual("Status 100%1 | Damage 30x1 chance 100", BattleSkillLevelTests.Values(evolved));
            Assert.AreEqual(two.ConditionalDamage.Status.Id + two.ConditionalDamage.MinStacks + two.ConditionalDamage.Kind + two.ConditionalDamage.BonusPercent,
                evolved.ConditionalDamage.Status.Id + evolved.ConditionalDamage.MinStacks + evolved.ConditionalDamage.Kind + evolved.ConditionalDamage.BonusPercent);
        }

        /// <summary>독침은 피해 뒤에 독을 건다. 그래서 독침의 피해는 그 전의 스택으로 조건을 본다.</summary>
        [Test]
        public void VenomHunter_PoisonsOnBasicAttacksOnly_AndBoostsSkillsOnThreePoison()
        {
            var kit = VenomKit("passive_venom_hunter");

            kit.Act(null);
            Assert.AreEqual(1, kit.Stacks());
            kit.Act(0);
            Assert.AreEqual(3, kit.Stacks());
            kit.Act(0);
            Assert.AreEqual(5, kit.Stacks());

            var skillHits = kit.SkillHits();
            Assert.AreEqual("0 1", string.Join(" ", skillHits.Select(hit => hit.ConditionalBonuses.Count)));
            Assert.AreEqual("151", skillHits[1].Layers[DamageLayer.Attacker].ToString());
        }

        /// <summary>진화하면 일반 공격마다 독을 건 뒤 스킬 피해 30% 로 친다. 이 피해도 독 3스택부터 조건부 피해를 받는다.</summary>
        [Test]
        public void VenomHunterEvolved_PoisonsAndHitsOnBasicAttacks_AndBoostsSkillsOnThreePoison()
        {
            var kit = VenomKit("passive_venom_hunter_evolved");

            kit.Act(null);
            Assert.AreEqual(1, kit.Stacks());
            kit.Act(0);
            Assert.AreEqual(3, kit.Stacks());
            kit.Act(null);
            Assert.AreEqual(4, kit.Stacks());

            var skillHits = kit.SkillHits();
            Assert.AreEqual("passive_venom_hunter_evolved skill_venom passive_venom_hunter_evolved", string.Join(" ", skillHits.Select(kit.SkillId)));
            Assert.AreEqual("0 0 1", string.Join(" ", skillHits.Select(hit => hit.ConditionalBonuses.Count)));
            Assert.AreEqual("161", skillHits[2].Layers[DamageLayer.Attacker].ToString());
        }

        /// <summary>독침과 맹독 사냥꾼을 가진 플레이어와 잘 죽지 않는 적 하나. 행동은 손으로 고른다.</summary>
        private static VenomBattle VenomKit(string hunter)
        {
            var hero = Player(1000, 100, 10, new EnergySetup(9, 9, 0, 0), Skill("skill_venom"), Skill(hunter));
            return new VenomBattle(Waiting(Setup(hero, Enemy(0, hp: 100000))));
        }

        private sealed class VenomBattle
        {
            private readonly BattleTestKit _kit;

            public VenomBattle(BattleTestKit kit) => _kit = kit;

            public int Stacks() => _kit.Unit(1).Statuses.SingleOrDefault(status => status.Def.Id == "status_poison")?.Stacks ?? 0;

            public void Act(int? skill)
            {
                Assert.IsTrue(_kit.Battle.SubmitAction(skill == null ? ActionType.BasicAttack : ActionType.Skill, skill));
                while (_kit.Step() == StepResult.Advanced) { }
            }

            public string SkillId(DamageResult hit) => _kit.Unit(0).Skills.Single(skill => skill.InstanceId == hit.SkillInstanceId).Def.Id;

            public DamageResult[] SkillHits() => _kit.Battle.State.Events.Where(e => e.Type == EventType.Damaged && e.ActorId == 0).Select(e => (DamageResult)e.Payload)
                .Where(hit => hit.Kind == DamageKind.Skill).ToArray();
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
