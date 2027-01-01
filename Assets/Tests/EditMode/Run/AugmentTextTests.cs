using System;
using System.IO;
using System.Linq;
using System.Text;
using DungeonGO2.Run;
using NUnit.Framework;

namespace DungeonGO2.Tests.EditMode.Run
{
    /// <summary>카드 문구: 자리표를 그 레벨의 스킬 정의와 보정으로 채운다. 숫자는 문구 파일에 없다.</summary>
    public class AugmentTextTests
    {
        private static AugmentTexts Texts => RunFixture.Texts;
        private static AugmentDef Card(string id) => RunFixture.Trial.Catalog[id];
        /// <summary>숫자를 # 로 바꾼 문구 모양. 수치는 밸런스로 바뀌므로 숫자가 데이터를 따르는지는 Numbers_FollowTheSkillData 가 본다.</summary>
        private static string Shape(string text) => System.Text.RegularExpressions.Regex.Replace(text, "\\d+", "#");

        [TestCase("aug_heal", "공격력 #% 만큼 회복", "#%", "#%", "+ 최대 HP #% 쉴드")]
        [TestCase("aug_venom", "피해 #%, 독 #스택", "#%", "#%", "+ 독을 #스택 더")]
        [TestCase("aug_shield_bash", "피해 #%, 기절 #%", "#%", "#%", "+ 최대 HP #% 쉴드")]
        [TestCase("aug_war_cry", "공격력 업, 쉴드 #%", "#%", "#%", "+ 에너지 #")]
        [TestCase("aug_cleave", "적 전체 피해 #%", "#%", "#%", "+ 적 전체 공격력 감소")]
        [TestCase("aug_counter", "맞으면 #% 반격", "#%", "#%", "+ 반격 때 HP #% 쉴드")]
        [TestCase("aug_toxic_touch", "공격 뒤 #% 독", "#%", "#%", "+ 독을 #스택 더")]
        [TestCase("aug_last_stand", "HP #% 이하 쉴드 #%", "#%", "#%", "+ #턴 공격력 업")]
        [TestCase("aug_kill_energy", "처치하면 에너지 +#", "+#", "+#", "+ 최대 HP #% 회복")]
        [TestCase("aug_venom_hunter", "공격에 독, 독 # 적 +#%", "+#%", "+#%", "+ 스킬 피해 #% 추가타")]
        public void SkillCard_FillsFromLevelOneTwoAndEvolved(string id, string line, string level1, string level2, string evolved)
        {
            var card = Card(id);

            Assert.That(Shape(Texts.Line(card)), Is.EqualTo(line));
            Assert.That(Shape(Texts.Change(card, 1)), Is.EqualTo(level1));
            Assert.That(Shape(Texts.Change(card, 2)), Is.EqualTo(level2));
            Assert.That(Texts.Change(card, 2), Is.Not.EqualTo(Texts.Change(card, 1)), "level 2 shows the next value");
            Assert.That(Shape(Texts.Evolved(card)), Is.EqualTo(evolved));
            Assert.That(Texts.Name(card, evolved: true), Is.EqualTo(card.EvolvedSkill.Name));
        }

        [TestCase("aug_atk_training", "공격력 +#%", "+#%", "+#%")]
        [TestCase("aug_hp_training", "최대 HP +#%", "+#%", "+#%")]
        [TestCase("aug_def_training", "방어력 +#%", "+#%", "+#%")]
        [TestCase("aug_crit_training", "치명타 확률 +#%p", "+#%p", "+#%p")]
        public void StatCard_ValueIsTheSumOfStacks(string id, string line, string one, string two)
        {
            var card = Card(id);

            Assert.That(Shape(Texts.Line(card)), Is.EqualTo(line));
            Assert.That(Shape(Texts.Change(card, 1)), Is.EqualTo(one));
            Assert.That(Shape(Texts.Change(card, 2)), Is.EqualTo(two));
            Assert.Throws<ArgumentException>(() => Texts.Evolved(card));
        }

        /// <summary>스킬 수치가 바뀌면 문구의 숫자도 따라 바뀐다. 문구 파일에는 숫자가 없다.</summary>
        [Test]
        public void Numbers_FollowTheSkillData()
        {
            var skills = File.ReadAllText(RunFixture.Find("Data", "Battle", "skills.json"));
            var changed = skills.Replace("\"levelTable\": { \"2\": { \"coefPercent\": 96 } }, \"vfxKey\": \"vfx_venom\"", "\"levelTable\": { \"2\": { \"coefPercent\": 99 } }, \"vfxKey\": \"vfx_venom\"");
            Assert.That(changed, Is.Not.EqualTo(skills), "the venom level table is in skills.json");
            var files = new RunFixture().Files();
            files.Skills = new[] { Encoding.UTF8.GetBytes(changed) };
            var data = RunData.Read(files);
            var texts = AugmentTexts.Read(File.ReadAllBytes(RunFixture.Find("Data", "Run", "augment-texts.json")), data.Catalog);

            Assert.That(texts.Change(data.Catalog["aug_venom"], 2), Is.EqualTo("99%"));
            var outsidePlaceholders = System.Text.RegularExpressions.Regex.Replace(File.ReadAllText(RunFixture.Find("Data", "Run", "augment-texts.json")), "\\{[^}]*\\}", "");
            Assert.That(outsidePlaceholders.Any(char.IsDigit), Is.False, "card texts hold no numbers outside placeholders");
        }

        [TestCase("{\"augments\":[]}", "has no text")]
        [TestCase("{\"augments\":[{\"id\":\"aug_nope\",\"line\":\"a\",\"change\":{\"value\":\"b\"}}]}", "unknown augment")]
        [TestCase("{\"augments\":[],\"more\":1}", "unknown key: more")]
        public void BadFile_IsRejected(string json, string message)
        {
            var e = Assert.Throws<ArgumentException>(() => AugmentTexts.Read(Encoding.UTF8.GetBytes(json), RunFixture.Trial.Catalog));
            StringAssert.Contains(message, e.Message);
        }

        [TestCase("aug_venom", "{nope}", "is unknown")]
        [TestCase("aug_heal", "{maxhp}", "has 0 effects with the value")]
        [TestCase("aug_venom", "{stacks.0}", "has no such value")]
        [TestCase("aug_venom", "{coef.9}", "has no effect 9")]
        [TestCase("aug_venom", "{value}", "only for a Stat card")]
        [TestCase("aug_venom", "{bonus}", "needs conditionalDamage")]
        [TestCase("aug_venom", "{coef", "unclosed")]
        [TestCase("aug_venom", "coef}", "without {")]
        [TestCase("aug_atk_training", "{coef}", "only for a skill card")]
        public void BadPlaceholder_IsRejectedWhenRead(string id, string line, string message)
        {
            var json = File.ReadAllText(RunFixture.Find("Data", "Run", "augment-texts.json"));
            var before = "\"id\": \"" + id + "\",\n            \"line\": \"";
            var at = json.IndexOf(before, StringComparison.Ordinal);
            Assert.That(at, Is.GreaterThanOrEqualTo(0), id);
            var end = json.IndexOf('"', at + before.Length);
            var broken = json.Substring(0, at + before.Length) + line + json.Substring(end);

            var e = Assert.Throws<ArgumentException>(() => AugmentTexts.Read(Encoding.UTF8.GetBytes(broken), RunFixture.Trial.Catalog));
            StringAssert.Contains(id, e.Message);
            StringAssert.Contains(message, e.Message);
        }

        [Test]
        public void EvolvedLine_IsOnlyForSkillCards()
        {
            var json = File.ReadAllText(RunFixture.Find("Data", "Run", "augment-texts.json"));
            var noEvolved = json.Replace(",\n            \"evolved\": \"+ 독을 {stacks.2}스택 더\"", "");
            Assert.That(noEvolved, Is.Not.EqualTo(json));
            StringAssert.Contains("required for a skill card", Assert.Throws<ArgumentException>(() => AugmentTexts.Read(Encoding.UTF8.GetBytes(noEvolved), RunFixture.Trial.Catalog)).Message);

            var statEvolved = json.Replace("\"line\": \"공격력 +{value}%\"", "\"line\": \"공격력 +{value}%\", \"evolved\": \"x\"");
            Assert.That(statEvolved, Is.Not.EqualTo(json));
            StringAssert.Contains("only for a skill card", Assert.Throws<ArgumentException>(() => AugmentTexts.Read(Encoding.UTF8.GetBytes(statEvolved), RunFixture.Trial.Catalog)).Message);
        }
    }
}
