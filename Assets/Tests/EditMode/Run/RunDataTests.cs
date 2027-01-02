using System;
using System.Collections.Generic;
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
                "aug_venom_hunter", "aug_atk_training", "aug_hp_training", "aug_def_training", "aug_crit_training"
            }));
            Assert.That(data.Catalog.Augments.Count(card => card.Kind == AugmentKind.ActiveSkill), Is.EqualTo(5));
            Assert.That(data.Catalog.Augments.Count(card => card.Kind == AugmentKind.Passive), Is.EqualTo(5));
            Assert.That(data.Catalog.Augments.Count(card => card.Kind == AugmentKind.Stat), Is.EqualTo(4));
            Assert.That(data.Catalog.Config.Choices, Is.EqualTo(3));
            Assert.That(data.Catalog.Config.MaxLevel, Is.EqualTo(3));
            Assert.That(data.Catalog.Config.GradeWeights[AugmentGrade.Common], Is.EqualTo(70));
            Assert.That(data.Catalog.Config.GradeWeights[AugmentGrade.Rare], Is.EqualTo(25));
            Assert.That(data.Catalog.Config.GradeWeights[AugmentGrade.Legendary], Is.EqualTo(5));
            Assert.That(data.BattleCount, Is.EqualTo(5));
            Assert.That(data.Plan.WinHealPercent, Is.EqualTo(10));
        }

        /// <summary>기사(강타)와 무기 스킬 하나라 런 칸은 2칸이다(08 규칙 2, 희귀·무기 있음).</summary>
        [Test]
        public void TrialData_KnightWithWeapon_HasTwoRunSlots()
        {
            var data = RunFixture.Trial;

            Assert.That(data.RunSlotCount, Is.EqualTo(2));
            Assert.That(data.OwnSkillIds, Is.EquivalentTo(new[] { "skill_smash", "skill_fireball" }));
        }

        /// <summary>
        /// 진화 스킬은 레벨 2 의 효과를 모두 가지고 하나를 더한다. 코스트는 그대로이고, 능동 스킬은 대상 타입도 그대로다(규칙 5-3, 5-5).
        /// </summary>
        [Test]
        public void TrialData_EvolvedSkills_KeepCostTargetAndEffects()
        {
            var data = RunFixture.Trial;
            foreach (var card in data.Catalog.Augments.Where(card => card.IsSkill))
            {
                var before = card.Skill.AtLevel(data.Catalog.Config.MaxLevel - 1);
                var after = card.EvolvedSkill;
                Assert.That(after.Id, Is.EqualTo(before.Id + "_evolved"), card.Id);
                Assert.That(after.Cost, Is.EqualTo(before.Cost), card.Id);
                Assert.That(after.Trigger, Is.EqualTo(before.Trigger), card.Id);
                Assert.That(after.TriggerAction, Is.EqualTo(before.TriggerAction), card.Id);
                Assert.That(after.TargetType, Is.EqualTo(before.TargetType), card.Id);
                Assert.That(after.Chance, Is.EqualTo(before.Chance), card.Id);
                Assert.That(after.Name, Is.Not.EqualTo(before.Name), card.Id);
                Assert.That(after.Effects.Count, Is.EqualTo(before.Effects.Count + 1), card.Id + " adds one effect");
                for (var i = 0; i < before.Effects.Count; i++) Assert.That(after.Effects[i].Type, Is.EqualTo(before.Effects[i].Type), card.Id);
            }
        }

        /// <summary>
        /// 진화는 레벨 2 의 효과를 그대로 두고 하나를 더한다(규칙 5-3). 레벨 2 의 효과, 발동 조건, 조건부 피해가 속성 하나까지 같은지 본다.
        /// 진화 스킬은 레벨 2 의 수치를 skills.json 에 다시 적으므로, 레벨표가 바뀌면 이 시험이 알린다.
        /// </summary>
        [Test]
        public void TrialData_EvolvedSkills_KeepEveryLevelTwoValue()
        {
            var data = RunFixture.Trial;
            foreach (var card in data.Catalog.Augments.Where(card => card.IsSkill))
            {
                var before = card.Skill.AtLevel(data.Catalog.Config.MaxLevel - 1);
                var after = card.EvolvedSkill;
                Assert.That(after.Trigger, Is.EqualTo(before.Trigger), card.Id);
                Assert.That(after.TriggerParam, Is.EqualTo(before.TriggerParam), card.Id);
                Assert.That(after.MaxTriggersPerTurn, Is.EqualTo(before.MaxTriggersPerTurn), card.Id);
                Assert.That(after.VfxKey, Is.EqualTo(before.VfxKey), card.Id);
                Assert.That(after.ConditionalDamage == null, Is.EqualTo(before.ConditionalDamage == null), card.Id);
                if (before.ConditionalDamage != null) Same(before.ConditionalDamage, after.ConditionalDamage, card.Id + ".conditionalDamage");
                for (var i = 0; i < before.Effects.Count; i++)
                {
                    var where = card.Id + ".effects[" + i + "]";
                    if (i == 0 && EvolvedDamage.TryGetValue(card.Id, out var damage))
                    {
                        Assert.That(((DamageEffect)before.Effects[i]).CoefPercent, Is.EqualTo((StatNumber)damage.LevelTwo), where);
                        Assert.That(((DamageEffect)after.Effects[i]).CoefPercent, Is.EqualTo((StatNumber)damage.Evolved), where);
                        Same(before.Effects[i], after.Effects[i], where, "CoefPercent");
                    }
                    else Same(before.Effects[i], after.Effects[i], where);
                }
            }
        }

        /// <summary>진화하며 첫 피해 계수도 오르는 카드: 레벨 2 의 계수와 진화의 계수(지예 님 확정, 독 중첩 1안).</summary>
        private static readonly Dictionary<string, (int LevelTwo, int Evolved)> EvolvedDamage = new Dictionary<string, (int, int)>
        {
            ["aug_venom"] = (120, 150)
        };

        /// <summary>진화 이름은 지예 님이 정한 것이다(2027-01-01).</summary>
        [Test]
        public void TrialData_EvolvedSkills_HaveTheChosenNames()
        {
            var names = RunFixture.Trial.Catalog.Augments.Where(card => card.IsSkill).ToDictionary(card => card.Id, card => card.EvolvedSkill.Name);

            Assert.That(names, Is.EquivalentTo(new Dictionary<string, string>
            {
                ["aug_heal"] = "성스러운 회복", ["aug_venom"] = "맹독침", ["aug_shield_bash"] = "철벽 치기", ["aug_war_cry"] = "전쟁 함성", ["aug_cleave"] = "파멸의 베기",
                ["aug_counter"] = "가시 반격", ["aug_toxic_touch"] = "독 범벅", ["aug_last_stand"] = "불굴", ["aug_kill_energy"] = "피의 수확", ["aug_venom_hunter"] = "맹독 포식자"
            }));
        }

        /// <summary>카드 파일과 런 순서 파일도 전투 데이터 읽기처럼 UTF-8 BOM 을 받고, 형식 힌트로 읽히는 "__type" 키는 모르는 키로 거절한다.</summary>
        [Test]
        public void Read_BomAndTypeHint_LikeTheBattleReader()
        {
            var bom = "\uFEFF";
            Assert.That(new RunFixture { Augments = bom + new RunFixture().Augments, Run = bom + new RunFixture().Run }.Read().Catalog.Augments.Count, Is.EqualTo(14));

            var typed = new RunFixture { Augments = "{\"__type\":\"x\"," + new RunFixture().Augments.TrimStart().Substring(1) };
            Assert.That(() => typed.Read(), Throws.ArgumentException.With.Message.Contains("unknown key: __type"));
        }

        private static void Same(object before, object after, string where, string skip = null)
        {
            Assert.That(after.GetType(), Is.EqualTo(before.GetType()), where);
            foreach (var property in before.GetType().GetProperties(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance))
            {
                if (property.Name == skip) continue;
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
            Assert.That(after.Stacks, Is.EqualTo(before.Stacks), where);
        }

        /// <summary>런의 판 파일에는 적만 둔다. 플레이어와 펫은 런 순서 파일의 시작 구성으로 조립한다.</summary>
        [TestCase("player")]
        [TestCase("companions")]
        public void Read_BattleWithPlayerOrCompanions_IsRejected(string key)
        {
            var battle = RunFixture.TrialBattle(2).Replace("\"speed\": 1,", "\"speed\": 1, \"" + key + "\": {},");
            Assert.That(battle, Does.Contain(key));
            var fixture = new RunFixture().Battle("trial-2-battle.json", battle);

            Assert.That(() => fixture.Read(), Throws.ArgumentException.With.Message.Contains("trial-2-battle.json has " + (key == "player" ? "a player" : "companions")));
        }

        /// <summary>판 파일이 없는 스킬을 가리키면 ArgumentException 이다. 부르는 쪽은 ArgumentException 하나만 받으면 된다.</summary>
        [Test]
        public void Read_BattleWithUnknownSkill_IsRejected()
        {
            var fixture = new RunFixture();
            var battle = RunFixture.TrialBattle(5);
            Assert.That(battle, Does.Contain("\"skills\""), "the boss battle must give its enemy a skill");
            fixture.Battle("trial-5-battle.json", System.Text.RegularExpressions.Regex.Replace(battle, "\"id\": \"[a-z_]+\"", "\"id\": \"skill_missing\""));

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

        /// <summary>시작 구성의 캐릭터, 레벨, 무기, 펫으로 첫 판의 플레이어와 펫을 조립한다.</summary>
        [Test]
        public void Read_StartLoadout_BuildsThePlayerAndPets()
        {
            var start = "{\"characterId\":\"char_knight\",\"level\":2,\"weaponSkillId\":\"skill_fireball\",\"pets\":[\"pet_moss\",\"pet_freya\"]}";
            var data = new RunFixture { Run = RunFixture.Plan(start, 5, RunFixture.TrialBattles) }.Read();
            var battle = data.Battle(0, 1);

            Assert.That(battle.Player.SourceId, Is.EqualTo("char_knight"));
            Assert.That(battle.Player.Skills.Select(skill => skill.Def.Id + ":" + skill.Source), Is.EqualTo(new[] { "skill_smash:Character", "skill_fireball:Weapon" }));
            Assert.That(battle.Companions.Select(pet => pet.Slot + ":" + pet.PetId), Is.EqualTo(new[] { "0:pet_moss", "1:pet_freya" }));
            Assert.That(data.StartLoadout().Level, Is.EqualTo(2));
            Assert.That(battle.Player.Modifiers.Select(modifier => modifier.Source.Kind).Distinct(), Is.EqualTo(new[] { StatSourceKind.Pet }));
        }

        [TestCase("\"characterId\":\"char_knight\"", "\"characterId\":\"char_none\"", "start: unknown character char_none")]
        [TestCase("\"weaponSkillId\":\"skill_fireball\"", "\"weaponSkillId\":\"skill_none\"", "start: unknown weapon skill skill_none")]
        [TestCase("\"weaponSkillId\":\"skill_fireball\"", "\"weaponSkillId\":\"passive_counter\"", "start: the weapon skill passive_counter is not active")]
        [TestCase("\"pets\":[]", "\"pets\":[\"pet_none\"]", "start: unknown pet pet_none")]
        [TestCase("\"pets\":[]", "\"pets\":[\"pet_moss\",\"pet_moss\"]", "start: ")]
        [TestCase("\"pets\":[]", "\"pets\":[\"pet_moss\",\"pet_freya\",\"pet_pebble\",\"pet_moss\"]", "pets")]
        [TestCase("\"level\":1", "\"level\":0", "level")]
        [TestCase("\"pets\":[]", "\"pets\":[],\"talent\":1", "unknown key: talent")]
        public void Read_WrongStart_IsRejected(string from, string to, string message)
        {
            var start = RunFixture.TrialStart.Replace(from, to);
            Assert.That(start, Is.Not.EqualTo(RunFixture.TrialStart));
            var fixture = new RunFixture { Run = RunFixture.Plan(start, 5, RunFixture.TrialBattles) };

            Assert.That(() => fixture.Read(), Throws.ArgumentException.With.Message.Contains(message));
        }

        /// <summary>무기가 없으면 무기 칸도 런 스킬 칸이 된다(08 규칙 2).</summary>
        [Test]
        public void Read_StartWithoutWeapon_HasOneMoreRunSlot()
        {
            var start = RunFixture.TrialStart.Replace("\"weaponSkillId\":\"skill_fireball\",", "");
            var data = new RunFixture { Run = RunFixture.Plan(start, 5, RunFixture.TrialBattles) }.Read();

            Assert.That(data.RunSlotCount, Is.EqualTo(RunFixture.Trial.RunSlotCount + 1));
            Assert.That(data.OwnSkillIds, Is.EqualTo(new[] { "skill_smash" }));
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
        [TestCase("\"evolvedSkillId\":\"skill_heal_evolved\"", "\"evolvedSkillId\":\"skill_venom\"", "must keep the cost")]
        [TestCase("\"evolvedSkillId\":\"skill_heal_evolved\"", "\"evolvedSkillId\":\"skill_fireball\"", "must keep the targetType")]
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

        /// <summary>스킬 파일을 여러 개 줄 수 있고, 같은 id 가 두 파일에 있으면 거절한다.</summary>
        [Test]
        public void Read_SkillInTwoFiles_IsRejected()
        {
            var fixture = new RunFixture { MoreSkills = new[] { "[{\"id\":\"skill_heal\",\"name\":\"x\",\"kind\":\"Active\",\"trigger\":\"OnSelect\",\"cost\":1,\"targetType\":\"Self\",\"effects\":[{\"type\":\"Heal\",\"coefPercent\":100}]}]" } };

            Assert.That(() => fixture.Read(), Throws.ArgumentException.With.Message.Contains("skill skill_heal is defined twice"));
        }

        /// <summary>진화하기 전의 레벨(2)이 스킬의 레벨표에 없으면 카드를 읽지 않는다(규칙 5-2).</summary>
        [Test]
        public void Read_SkillCardWithoutLevelTwo_IsRejected()
        {
            var more = "[{\"id\":\"skill_plain\",\"name\":\"p\",\"kind\":\"Active\",\"trigger\":\"OnSelect\",\"cost\":1,\"targetType\":\"Self\",\"effects\":[{\"type\":\"Heal\",\"coefPercent\":100}]}," +
                "{\"id\":\"skill_plain_evolved\",\"name\":\"q\",\"kind\":\"Active\",\"trigger\":\"OnSelect\",\"cost\":1,\"targetType\":\"Self\",\"effects\":[{\"type\":\"Heal\",\"coefPercent\":100}]}]";
            var cards = RunFixture.Cards(extra: "," + RunFixture.SkillCard("aug_plain", "ActiveSkill", "Common", "skill_plain"));
            var fixture = new RunFixture { MoreSkills = new[] { more }, Augments = cards };

            Assert.That(() => fixture.Read(), Throws.ArgumentException.With.Message.Contains("skill_plain has no level 2"));
        }

        private static string ReplaceFirst(string text, string from, string to)
        {
            var at = text.IndexOf(from, StringComparison.Ordinal);
            return text.Substring(0, at) + to + text.Substring(at + from.Length);
        }
    }
}
