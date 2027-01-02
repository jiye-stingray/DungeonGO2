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
        private static string Shape(string text) => System.Text.RegularExpressions.Regex.Replace(text, "\\d+(\\.\\d+)?", "#");

        [TestCase("aug_heal", "공격력 #% 만큼 회복", "#%", "#%", "+ 최대 HP #% 쉴드")]
        [TestCase("aug_venom", "피해 #%, 독 #스택", "#%·독#", "#%·독#", "피해 #%, 독 #스택 더")]
        [TestCase("aug_shield_bash", "피해 #%, 기절 #%", "#%", "#%", "+ 최대 HP #% 쉴드")]
        [TestCase("aug_war_cry", "공격력 업, 쉴드 #%", "#%", "#%", "+ 에너지 #")]
        [TestCase("aug_cleave", "적 전체 피해 #%", "#%", "#%", "+ 적 전체 공격력 감소")]
        [TestCase("aug_counter", "맞으면 #% 반격", "#%", "#%", "+ 반격 때 HP #% 쉴드")]
        [TestCase("aug_toxic_touch", "공격 뒤 #% 독", "#%", "#%", "+ 독을 #스택 더")]
        [TestCase("aug_last_stand", "HP #% 이하 쉴드 #%", "#%", "#%", "+ #턴 공격력 업")]
        [TestCase("aug_kill_energy", "처치하면 에너지 +#", "+#", "+#", "+ 최대 HP #% 회복")]
        [TestCase("aug_venom_hunter", "독 #스택 적 스킬 +#%", "+#%", "+#%", "+ 스킬 피해 #% 추가타")]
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

        /// <summary>스킬 수치가 바뀌면 문구의 숫자도 따라 바뀐다. 소수로 바꿔도 따라간다. 문구 파일에는 숫자가 없다.</summary>
        [TestCase("137.5")]
        [TestCase("104.0")]
        [TestCase("131")]
        public void Numbers_FollowTheSkillData(string other)
        {
            var skills = File.ReadAllText(RunFixture.Find("Data", "Battle", "skills.json"));
            // 독침 정의 뒤에 처음 나오는 레벨 표가 독침의 것이다. 그 레벨 2 계수만 다른 값으로 바꾼다.
            var venom = skills.IndexOf("\"id\": \"skill_venom\"", StringComparison.Ordinal);
            var levelTwo = new System.Text.RegularExpressions.Regex("\"levelTable\"\\s*:\\s*\\{\\s*\"2\"\\s*:\\s*\\{\\s*\"coefPercent\"\\s*:\\s*(\\d+(?:\\.\\d+)?)\\s*,\\s*\"effects\"\\s*:\\s*\\{\\s*\"1\"\\s*:\\s*\\{\\s*\"stacks\"\\s*:\\s*(\\d+)").Match(skills, venom);
            Assert.That(venom >= 0 && levelTwo.Success, "the venom level table is in skills.json");
            var number = levelTwo.Groups[1];
            var poison = "·독" + levelTwo.Groups[2].Value;
            Assert.That(Texts.Change(Card("aug_venom"), 2), Is.EqualTo(number.Value + "%" + poison), "the card shows the level 2 value of skills.json");
            var changed = skills.Substring(0, number.Index) + other + skills.Substring(number.Index + number.Length);
            Assert.That(changed, Is.Not.EqualTo(skills), "the venom level table is in skills.json");
            var files = new RunFixture().Files();
            files.Skills = new[] { Encoding.UTF8.GetBytes(changed) };
            var data = RunData.Read(files);
            var texts = AugmentTexts.Read(File.ReadAllBytes(RunFixture.Find("Data", "Run", "augment-texts.json")), data.Catalog);

            // 적은 값을 스탯 수의 글자(소수점 아래 0 은 빼고 한 자리)로 바꾼 것이 카드에 보인다.
            var shown = DungeonGO2.Battle.StatNumber.FromTenths((long)(decimal.Parse(other, System.Globalization.CultureInfo.InvariantCulture) * 10)).ToString();
            Assert.That(texts.Change(data.Catalog["aug_venom"], 2), Is.EqualTo(shown + "%" + poison));
            Assert.That(Shape(texts.Change(data.Catalog["aug_venom"], 2)), Is.EqualTo("#%·독#"), "a decimal value has the same shape");
            Assert.That(TextFieldsWithNumbers(File.ReadAllText(RunFixture.Find("Data", "Run", "augment-texts.json"))), Is.Empty, "card texts hold no numbers outside placeholders");
        }

        /// <summary>문구 칸(line, change 의 value, evolved, newChip) 가운데 자리표 밖에 숫자를 적은 것. JSON 으로 읽어 이스케이프를 푼 글자를 본다.</summary>
        private static string[] TextFieldsWithNumbers(string json)
        {
            using (var reader = System.Runtime.Serialization.Json.JsonReaderWriterFactory.CreateJsonReader(Encoding.UTF8.GetBytes(json), System.Xml.XmlDictionaryReaderQuotas.Max))
            {
                return System.Xml.Linq.XElement.Load(reader).Descendants()
                    .Where(field => !field.HasElements && new[] { "line", "value", "evolved", "newChip" }.Contains(field.Name.LocalName))
                    .Select(field => field.Value)
                    .Where(text => System.Text.RegularExpressions.Regex.Replace(text, "\\{[^}]*\\}", "").Any(char.IsDigit))
                    .ToArray();
            }
        }

        /// <summary>JSON 이스케이프는 풀어서 본다. 따옴표 뒤의 숫자는 잡고, 유니코드 이스케이프의 숫자는 문구 숫자가 아니다.</summary>
        [TestCase("공격력 \\\"강\\\" 130% 회복", true)]
        [TestCase("\\uD53C\\uD574 {coef}%", false)]
        public void TextFieldEscapes_AreRead(string line, bool caught)
        {
            var json = File.ReadAllText(RunFixture.Find("Data", "Run", "augment-texts.json"));
            var value = CardField(json, "aug_heal", "line");
            var written = json.Substring(0, value.Index) + line + json.Substring(value.Index + value.Length);

            Assert.That(TextFieldsWithNumbers(written).Length, Is.EqualTo(caught ? 1 : 0));
        }

        /// <summary>자리표 대신 숫자를 적은 문구 칸은 어느 칸이든 잡는다. 칸 밖의 JSON(중괄호, 키)은 보지 않는다.</summary>
        [TestCase("line")]
        [TestCase("value")]
        [TestCase("evolved")]
        [TestCase("newChip")]
        public void NumberWrittenInATextField_IsCaught(string field)
        {
            var json = File.ReadAllText(RunFixture.Find("Data", "Run", "augment-texts.json"));
            Assert.That(TextFieldsWithNumbers(json), Is.Empty);
            var first = System.Text.RegularExpressions.Regex.Match(json, "\"" + field + "\"\\s*:\\s*\"([^\"]*)\"");
            Assert.That(first.Success, "augment-texts.json has a " + field + " field");
            var written = json.Substring(0, first.Groups[1].Index) + "피해 130%" + json.Substring(first.Groups[1].Index + first.Groups[1].Length);

            Assert.That(TextFieldsWithNumbers(written), Is.EqualTo(new[] { "피해 130%" }));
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
            var value = CardField(json, id, "line");
            var broken = json.Substring(0, value.Index) + line + json.Substring(value.Index + value.Length);

            var e = Assert.Throws<ArgumentException>(() => AugmentTexts.Read(Encoding.UTF8.GetBytes(broken), RunFixture.Trial.Catalog));
            StringAssert.Contains(id, e.Message);
            StringAssert.Contains(message, e.Message);
        }

        [Test]
        public void EvolvedLine_IsOnlyForSkillCards()
        {
            var json = File.ReadAllText(RunFixture.Find("Data", "Run", "augment-texts.json"));
            var evolved = CardField(json, "aug_venom", "evolved");
            var key = json.LastIndexOf(",", json.LastIndexOf("\"evolved\"", evolved.Index, StringComparison.Ordinal), StringComparison.Ordinal);
            var noEvolved = json.Substring(0, key) + json.Substring(evolved.Index + evolved.Length + 1);
            StringAssert.Contains("required for a skill card", Assert.Throws<ArgumentException>(() => AugmentTexts.Read(Encoding.UTF8.GetBytes(noEvolved), RunFixture.Trial.Catalog)).Message);

            var statLine = CardField(json, "aug_atk_training", "line");
            var afterLine = statLine.Index + statLine.Length + 1;
            var statEvolved = json.Substring(0, afterLine) + ", \"evolved\": \"x\"" + json.Substring(afterLine);
            StringAssert.Contains("only for a skill card", Assert.Throws<ArgumentException>(() => AugmentTexts.Read(Encoding.UTF8.GetBytes(statEvolved), RunFixture.Trial.Catalog)).Message);
        }

        /// <summary>문구 파일에서 그 카드의 한 칸 값(따옴표 안). 카드의 id 뒤에 처음 나오는 그 이름의 칸이다. 줄바꿈과 들여쓰기에 묶이지 않는다.</summary>
        private static System.Text.RegularExpressions.Group CardField(string json, string id, string field)
        {
            var card = System.Text.RegularExpressions.Regex.Match(json, "\"id\"\\s*:\\s*\"" + id + "\"");
            Assert.That(card.Success, id);
            var value = new System.Text.RegularExpressions.Regex("\"" + field + "\"\\s*:\\s*\"([^\"]*)\"").Match(json, card.Index);
            Assert.That(value.Success, id + " " + field);
            return value.Groups[1];
        }
    }
}
