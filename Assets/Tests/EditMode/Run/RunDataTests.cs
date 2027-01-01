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

        /// <summary>
        /// 진화는 기본 효과를 그대로 두고 하나를 더한다(규칙 5-3). 기본 스킬의 효과와 발동 조건이 속성 하나까지 같은지 본다. 독 중첩만 하나 늘 수 있다.
        /// 진화 스킬은 기본 스킬의 수치를 run-skills.json 에 다시 적으므로, 기본 수치가 바뀌면 이 시험이 알린다.
        /// </summary>
        [Test]
        public void TrialData_EvolvedSkills_KeepEveryBaseValue()
        {
            foreach (var card in RunFixture.Trial.Catalog.Augments.Where(card => card.IsSkill))
            {
                var before = card.Skill;
                var after = card.EvolvedSkill;
                Assert.That(after.Trigger, Is.EqualTo(before.Trigger), card.Id);
                Assert.That(after.TriggerParam, Is.EqualTo(before.TriggerParam), card.Id);
                Assert.That(after.MaxTriggersPerTurn, Is.EqualTo(before.MaxTriggersPerTurn), card.Id);
                Assert.That(after.VfxKey, Is.EqualTo(before.VfxKey), card.Id);
                for (var i = 0; i < before.Effects.Count; i++) Same(before.Effects[i], after.Effects[i], card.Id + ".effects[" + i + "]");
            }
        }

        private static void Same(object before, object after, string where)
        {
            Assert.That(after.GetType(), Is.EqualTo(before.GetType()), where);
            foreach (var property in before.GetType().GetProperties(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance))
            {
                var a = property.GetValue(before);
                var b = property.GetValue(after);
                var at = where + "." + property.Name;
                if (a is StatusDef status) Assert.That(((StatusDef)b).Id, Is.EqualTo(status.Id), at);
                else if (a is StatusGrant grant) SameGrant(grant, (StatusGrant)b, at);
                else Assert.That(b, Is.EqualTo(a), at);
            }
        }

        private static void SameGrant(StatusGrant before, StatusGrant after, string where)
        {
            Assert.That(after.Status.Id, Is.EqualTo(before.Status.Id), where);
            Assert.That(after.DurationTurns, Is.EqualTo(before.DurationTurns), where);
            var poisonUp = before.Status.Id == "status_poison" ? 1 : 0;
            Assert.That(after.Stacks, Is.InRange(before.Stacks, before.Stacks + poisonUp), where);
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

        /// <summary>판 파일이 없는 스킬을 가리키면 ArgumentException 이다. 부르는 쪽은 ArgumentException 하나만 받으면 된다.</summary>
        [Test]
        public void Read_BattleWithUnknownSkill_IsRejected()
        {
            var fixture = new RunFixture();
            foreach (var i in Enumerable.Range(1, 5))
            {
                fixture.Battle("trial-" + i + "-battle.json", RunFixture.TrialBattle(i).Replace("\"skill_fireball\"", "\"skill_missing\""));
            }

            Assert.That(() => fixture.Read(), Throws.ArgumentException.With.Message.Contains("skill_missing"));
        }

        /// <summary>읽은 뒤 부른 쪽이 바이트 배열을 바꿔도 읽은 데이터의 판은 그대로다.</summary>
        [Test]
        public void Read_KeepsItsOwnCopyOfTheBattleFiles()
        {
            var fixture = new RunFixture();
            var given = new System.Collections.Generic.Dictionary<string, byte[]>();
            var files = fixture.Files();
            var read = files.Battle;
            files.Battle = name => given.TryGetValue(name, out var bytes) ? bytes : given[name] = read(name);
            var data = RunData.Read(files);
            var before = data.Battle(0, 1).Enemies.Count;

            foreach (var bytes in given.Values) Array.Clear(bytes, 0, bytes.Length);

            Assert.That(data.Battle(0, 1).Enemies.Count, Is.EqualTo(before));
        }

        /// <summary>player 의 키 순서만 다른 판은 같은 플레이어다.</summary>
        [Test]
        public void Read_SamePlayerWithAnotherKeyOrder_IsAccepted()
        {
            var text = RunFixture.TrialBattle(2);
            var reordered = text.Replace("\"sourceId\": \"char_knight\",", "").Replace("\"initialEnergy\": 2,", "\"initialEnergy\": 2, \"sourceId\": \"char_knight\",");
            Assert.That(reordered, Is.Not.EqualTo(text));
            var fixture = new RunFixture().Battle("trial-2-battle.json", reordered);

            Assert.That(fixture.Read().BattleCount, Is.EqualTo(5));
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
        [TestCase("\"tags\":[]", "\"tags\":\"Heal\"", "tags must be an array")]
        [TestCase("\"tags\":[]", "\"tags\":[{\"x\":\"Heal\"}]", "tags must hold strings")]
        [TestCase("\"Legendary\":5", "\"Legendary\":[5]", "Legendary must be a number")]
        [TestCase("\"choices\":3", "\"choices\":1,\"choices\":3", "choices twice")]
        [TestCase("\"gradeWeights\":{", "\"gradeWeights\":{\"x\":{}},\"unused\":{", "unknown key")]
        public void Read_WrongCard_IsRejected(string from, string to, string message)
        {
            var cards = RunFixture.Cards();
            Assert.That(cards, Does.Contain(from));
            var fixture = new RunFixture { Augments = ReplaceFirst(cards, from, to) };

            Assert.That(() => fixture.Read(), Throws.ArgumentException.With.Message.Contains(message));
        }

        /// <summary>전투 설정 파일이 잘못돼도 읽기는 ArgumentException 하나로 알린다.</summary>
        [TestCase("\"autoBattlePolicy\": {", "\"autoBattlePolicy\": null, \"unused\": {")]
        [TestCase("\"maxRounds\": 50", "\"maxRounds\": 1e2")]
        public void Read_WrongConfig_IsAnArgumentException(string from, string to)
        {
            var config = System.IO.File.ReadAllText(RunFixture.Find("Data", "Battle", "battle-config.json"));
            Assert.That(config, Does.Contain(from));
            var files = new RunFixture().Files();
            files.Config = System.Text.Encoding.UTF8.GetBytes(config.Replace(from, to));

            Assert.That(() => RunData.Read(files), Throws.ArgumentException);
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
