using System;
using System.Linq;
using DungeonGO2.Battle;
using DungeonGO2.Run;
using NUnit.Framework;

namespace DungeonGO2.Tests.EditMode.Run
{
    /// <summary>카드, 진화 스킬, 시험 런 데이터와 그 읽기.</summary>
    public class RunDataTests
    {
        [Test]
        public void TrialData_ReadsEveryCardAndFiveBattles()
        {
            var data = RunFixture.Trial;

            Assert.That(data.Catalog.Augments.Select(card => card.Id), Is.EquivalentTo(new[]
            {
                "aug_heal", "aug_venom", "aug_shield_bash", "aug_war_cry", "aug_cleave", "aug_counter", "aug_toxic_touch", "aug_last_stand", "aug_kill_energy",
                "aug_atk_training", "aug_hp_training", "aug_def_training", "aug_crit_training"
            }));
            Assert.That(data.Catalog.Augments.Count(card => card.Kind == AugmentKind.ActiveSkill), Is.EqualTo(5));
            Assert.That(data.Catalog.Augments.Count(card => card.Kind == AugmentKind.Passive), Is.EqualTo(4));
            Assert.That(data.Catalog.Augments.Count(card => card.Kind == AugmentKind.Stat), Is.EqualTo(4));
            Assert.That(data.Catalog.Config.Choices, Is.EqualTo(3));
            Assert.That(data.Catalog.Config.MaxLevel, Is.EqualTo(3));
            Assert.That(data.Catalog.Config.GradeWeights[AugmentGrade.Common], Is.EqualTo(70));
            Assert.That(data.Catalog.Config.GradeWeights[AugmentGrade.Rare], Is.EqualTo(25));
            Assert.That(data.Catalog.Config.GradeWeights[AugmentGrade.Legendary], Is.EqualTo(5));
            Assert.That(data.BattleCount, Is.EqualTo(5));
            Assert.That(data.Plan.WinHealPercent, Is.EqualTo(5));
        }

        /// <summary>기사(강타)와 무기 스킬 하나라 런 칸은 2칸이다(08 규칙 2, 희귀·무기 있음).</summary>
        [Test]
        public void TrialData_KnightWithWeapon_HasTwoRunSlots()
        {
            var data = RunFixture.Trial;

            Assert.That(data.RunSlotCount, Is.EqualTo(2));
            Assert.That(data.OwnSkillIds, Is.EquivalentTo(new[] { "skill_smash", "skill_fireball" }));
        }

        /// <summary>진화 스킬은 원래 스킬의 효과를 모두 가지고 하나를 더하거나 독 스택을 하나 늘린다. 코스트와 대상 타입은 그대로다(규칙 5-3, 5-5).</summary>
        [Test]
        public void TrialData_EvolvedSkills_KeepCostTargetAndEffects()
        {
            foreach (var card in RunFixture.Trial.Catalog.Augments.Where(card => card.IsSkill))
            {
                var before = card.Skill;
                var after = card.EvolvedSkill;
                Assert.That(after.Id, Is.EqualTo(before.Id + "_evolved"), card.Id);
                Assert.That(after.Cost, Is.EqualTo(before.Cost), card.Id);
                Assert.That(after.TargetType, Is.EqualTo(before.TargetType), card.Id);
                Assert.That(after.Trigger, Is.EqualTo(before.Trigger), card.Id);
                Assert.That(after.Chance, Is.EqualTo(before.Chance), card.Id);
                Assert.That(after.Name, Is.Not.EqualTo(before.Name), card.Id);

                var more = after.Effects.Count - before.Effects.Count;
                var poisonUp = PoisonStacks(after) - PoisonStacks(before);
                Assert.That(more == 1 && poisonUp == 0 || more == 0 && poisonUp == 1, Is.True, card.Id + " adds one effect or one poison stack");
                for (var i = 0; i < before.Effects.Count; i++) Assert.That(after.Effects[i].Type, Is.EqualTo(before.Effects[i].Type), card.Id);
            }
        }

        private static int PoisonStacks(SkillDef skill) =>
            skill.Effects.OfType<ApplyStatusEffect>().Where(effect => effect.Grant.Status.Id == "status_poison").Sum(effect => effect.Grant.Stacks);

        /// <summary>플레이어 조립(08)이 들어오기 전에는 판 파일의 player 가 시작 플레이어라 다섯 판이 같아야 한다.</summary>
        [Test]
        public void Read_BattlesWithAnotherPlayer_AreRejected()
        {
            var other = RunFixture.TrialBattle(2).Replace("\"hp\": 1000", "\"hp\": 999");
            var fixture = new RunFixture().Battle("trial-2-battle.json", other);

            Assert.That(() => fixture.Read(), Throws.ArgumentException.With.Message.Contains("has another player"));
        }

        [Test]
        public void Read_StartPlayerWithRunSkill_IsRejected()
        {
            var plan = RunFixture.Plan(5, "boss.json");
            var fixture = new RunFixture { Run = plan }.Battle("boss.json", System.IO.File.ReadAllText(RunFixture.Find("Data", "Battle", "boss-battle.json")));

            Assert.That(() => fixture.Read(), Throws.ArgumentException.With.Message.Contains("cannot have the Run skill skill_cleave"));
        }

        /// <summary>스탯 카드가 한 번에 보여 주는 수보다 적으면 후보가 모자랄 수 있어 읽지 않는다(규칙 4-7).</summary>
        [Test]
        public void Read_FewerStatCardsThanChoices_IsRejected()
        {
            var fixture = new RunFixture { Augments = RunFixture.Cards(choices: 4) };

            Assert.That(() => fixture.Read(), Throws.ArgumentException.With.Message.Contains("at least 4 Stat augments"));
        }

        [TestCase("\"tags\":[]", "\"tags\":[\"Poison\",\"Heal\",\"Attack\"]", "tags has more than 2")]
        [TestCase("\"tags\":[]", "\"tags\":[\"Poison\",\"Poison\"]", "tags has a duplicate")]
        [TestCase("\"tags\":[]", "\"tags\":[\"Fire\"]", "tags is unknown: Fire")]
        [TestCase("\"grade\":\"Common\"", "\"grade\":\"Epic\"", "grade is unknown: Epic")]
        [TestCase("\"skillId\":\"skill_heal\"", "\"skillId\":\"skill_none\"", "skillId is unknown: skill_none")]
        [TestCase("\"evolvedSkillId\":\"skill_heal_evolved\"", "\"evolvedSkillId\":\"skill_fireball\"", "must keep the cost")]
        [TestCase("\"evolvedSkillId\":\"skill_heal_evolved\"", "\"evolvedSkillId\":\"skill_venom\"", "must keep the targetType")]
        [TestCase("\"evolvedSkillId\":\"skill_heal_evolved\"", "\"evolvedSkillId\":\"passive_counter_evolved\"", "must be Active")]
        [TestCase("\"evolvedSkillId\":\"skill_heal_evolved\"", "\"evolvedSkillId\":\"skill_heal\"", "another skill than skillId")]
        [TestCase("\"evolvedSkillId\":\"skill_heal_evolved\"", "\"evolvedSkillId\":\"skill_heal_evolved\",\"price\":3", "unknown key: price")]
        [TestCase("\"kind\":\"Stat\",\"grade\":\"Rare\"", "\"kind\":\"Stat\",\"grade\":\"Rare\",\"skillId\":\"skill_heal\"", "has no skillId")]
        [TestCase("\"stat\":\"CritRate\",\"kind\":\"Flat\"", "\"stat\":\"CritRate\",\"kind\":\"Percent\"", "must be Flat")]
        [TestCase("\"maxLevel\":3", "\"maxLevel\":1", "maxLevel must be 2 or more")]
        [TestCase("\"Legendary\":5", "\"Legendary\":0", "gradeWeights must be 1 or more")]
        [TestCase(",\"Legendary\":5", "", "gradeWeights needs")]
        [TestCase("\"id\":\"aug_hp\"", "\"id\":\"aug_atk\"", "aug_atk is defined twice")]
        public void Read_WrongCard_IsRejected(string from, string to, string message)
        {
            var cards = RunFixture.Cards();
            Assert.That(cards, Does.Contain(from));
            var fixture = new RunFixture { Augments = ReplaceFirst(cards, from, to) };

            Assert.That(() => fixture.Read(), Throws.ArgumentException.With.Message.Contains(message));
        }

        [Test]
        public void Read_TwoCardsWithOneSkill_AreRejected()
        {
            var fixture = new RunFixture { Augments = RunFixture.Cards(extra: "," + RunFixture.SkillCard("aug_heal_again", "ActiveSkill", "Rare", "skill_heal")) };

            Assert.That(() => fixture.Read(), Throws.ArgumentException.With.Message.Contains("skill skill_heal is given by two augments"));
        }

        [TestCase("\"winHealPercent\":5", "\"winHealPercent\":101", "winHealPercent")]
        [TestCase("\"battles\":[\"trial-1-battle.json\"]", "\"battles\":[]", "battles is empty")]
        [TestCase("\"battles\":[\"trial-1-battle.json\"]", "\"battles\":[\"nope.json\"]", "battle nope.json is missing")]
        [TestCase("\"runId\":\"test\"", "\"runId\":\"test\",\"nodes\":[]", "unknown key: nodes")]
        public void Read_WrongPlan_IsRejected(string from, string to, string message)
        {
            var fixture = new RunFixture { Run = RunFixture.Plan(5, "trial-1-battle.json").Replace(from, to) };

            Assert.That(() => fixture.Read(), Throws.ArgumentException.With.Message.Contains(message));
        }

        [Test]
        public void Read_RunSkillAlsoInSkills_IsRejected()
        {
            var fixture = new RunFixture { RunSkills = "[{\"id\":\"skill_heal\",\"name\":\"x\",\"kind\":\"Active\",\"trigger\":\"OnSelect\",\"cost\":1,\"targetType\":\"Self\",\"effects\":[{\"type\":\"Heal\",\"coefPercent\":100}]}]" };

            Assert.That(() => fixture.Read(), Throws.ArgumentException.With.Message.Contains("run skill skill_heal is defined twice"));
        }

        private static string ReplaceFirst(string text, string from, string to)
        {
            var at = text.IndexOf(from, StringComparison.Ordinal);
            return text.Substring(0, at) + to + text.Substring(at + from.Length);
        }
    }
}
