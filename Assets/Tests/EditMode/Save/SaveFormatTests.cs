using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Xml.Linq;
using DungeonGO2.Run;
using DungeonGO2.Save;
using DungeonGO2.Tests.EditMode.Run;
using NUnit.Framework;
using static DungeonGO2.Tests.EditMode.Save.SaveTestKit;

namespace DungeonGO2.Tests.EditMode.Save
{
    /// <summary>저장 파일의 모양, 쓰기·읽기, 읽지 못하는 파일의 이유, 옛 버전 옮기기.</summary>
    public sealed class SaveFormatTests
    {
        private static string Version(int version) => "\"version\": " + version + ",";

        private static SaveData WithRun()
        {
            var run = new RunSession(RunFixture.TrialWithoutPetsData, 42);
            while (run.Phase != RunPhase.Offer) Step(run);
            return Meta().WithRun(SavedRun.Of(run));
        }

        private static SaveProblem ProblemOf(string json) => ProblemOf(Encoding.UTF8.GetBytes(json));

        private static SaveProblem ProblemOf(byte[] bytes) => Assert.Throws<SaveFormatException>(() => SaveFormat.Current.Read(bytes)).Problem;

        [Test]
        public void WriteThenRead_GivesTheSameSave()
        {
            var data = WithRun();
            var bytes = SaveFormat.Current.Write(data);
            var again = SaveFormat.Current.Read(bytes);
            Assert.AreEqual(Encoding.UTF8.GetString(bytes), Json(again));
            Assert.AreEqual(3, again.Settings.Speed);
            Assert.IsTrue(again.Settings.AutoBattle);
            CollectionAssert.AreEqual(new Dictionary<string, int> { ["char_elf"] = 1, ["char_knight"] = 4 }, again.Characters.Owned);
            Assert.AreEqual("char_knight", again.Characters.SelectedId);
            CollectionAssert.AreEqual(new[] { "pet_moss", null, "pet_freya" }, again.Pets.Slots);
            Assert.AreEqual(1, again.Pets.Owned.Single(pet => pet.PetId == "pet_freya").Evolution);
            Assert.AreEqual(RunPhase.Offer, again.Run.State.Phase);
            Assert.AreEqual("trial", again.Run.RunId);
        }

        [Test]
        public void EmptySave_WritesEmptyCollectionsAndNoRun()
        {
            var json = Json(SaveData.Empty);
            StringAssert.Contains("\"owned\": []", json);
            StringAssert.Contains("\"slots\": [null, null, null]", json);
            StringAssert.Contains("\"run\": null", json);
            Assert.AreEqual(json, Json(SaveFormat.Current.Read(Encoding.UTF8.GetBytes(json))));
        }

        /// <summary>사람이 열어 읽는 파일: UTF-8(BOM 없음), 두 칸 들여쓰기, 형식 이름과 버전이 맨 위, 주석 없음, 한글은 그대로.</summary>
        [Test]
        public void File_IsReadableJsonWithoutComments()
        {
            var bytes = SaveFormat.Current.Write(WithRun().WithCharacters(new CharacterCollection(new Dictionary<string, int> { ["기사"] = 2 }, "기사")));
            Assert.AreNotEqual(0xEF, bytes[0]);
            var text = Encoding.UTF8.GetString(bytes);
            var lines = text.Split('\n');
            Assert.AreEqual("{", lines[0]);
            Assert.AreEqual("  \"format\": \"dungeongo2-save\",", lines[1]);
            Assert.AreEqual("  \"version\": " + SaveFormat.LatestVersion + ",", lines[2]);
            Assert.IsTrue(text.EndsWith("}\n", StringComparison.Ordinal));
            StringAssert.Contains("\"characterId\": \"기사\"", text);
            StringAssert.Contains("\"phase\": \"Offer\"", text);
            Assert.IsFalse(text.Contains("//") || text.Contains("/*") || text.Contains("_comment"), text);
            Assert.IsTrue(lines.All(line => line.Length - line.TrimStart(' ').Length is var indent && indent % 2 == 0), text);
        }

        /// <summary>어떤 글자의 캐릭터·펫 키도 그대로 돌아온다. JSON 읽기가 형식 힌트로 가로채는 "__type" 도 값이라 괜찮다.</summary>
        [TestCase("__type")]
        [TestCase("a b\"c\\d")]
        [TestCase("기사")]
        [TestCase("1st")]
        public void AnyId_ComesBack(string id)
        {
            var data = SaveData.Empty
                .WithCharacters(new CharacterCollection(new Dictionary<string, int> { [id] = 2, ["char_knight"] = 1 }, id))
                .WithPets(new PetCollection(new[] { new OwnedPet(id, 1, 0) }, new[] { id, null, null }));
            var again = SaveFormat.Current.Read(SaveFormat.Current.Write(data));
            Assert.AreEqual(2, again.Characters.Owned[id]);
            Assert.AreEqual(id, again.Characters.SelectedId);
            Assert.AreEqual(id, again.Pets.Slots[0]);
        }

        [Test]
        public void Write_IsTheSameEveryTime()
        {
            CollectionAssert.AreEqual(SaveFormat.Current.Write(WithRun()), SaveFormat.Current.Write(WithRun()));
        }

        [Test]
        public void EmptyFile_IsEmpty()
        {
            Assert.AreEqual(SaveProblem.Empty, ProblemOf(new byte[0]));
        }

        /// <summary>쓰다 끊긴 파일: 어느 바이트에서 끊겨도 읽지 않는다.</summary>
        [Test]
        public void CutFile_IsNotJson()
        {
            var bytes = SaveFormat.Current.Write(WithRun());
            for (var length = 1; length < bytes.Length; length++)
            {
                var cut = bytes.Take(length).ToArray();
                // 마지막 줄바꿈만 잘린 파일은 온전한 JSON 이다.
                if (length == bytes.Length - 1) continue;
                Assert.AreEqual(SaveProblem.NotJson, Assert.Throws<SaveFormatException>(() => SaveFormat.Current.Read(cut), "cut at " + length).Problem, "cut at " + length);
            }
        }

        [TestCase("not json at all")]
        [TestCase("{\"format\": \"dungeongo2-save\", \"version\": 1,")]
        [TestCase("{\"format\": \"dungeongo2-save\" // comment\n}")]
        [TestCase("\u0000\u0000\u0000")]
        public void BrokenFile_IsNotJson(string text)
        {
            Assert.AreEqual(SaveProblem.NotJson, ProblemOf(text));
        }

        [TestCase("{\"format\": \"dungeongo2-save\", \"version\": 1,}")]
        [TestCase("{\"format\": \"dungeongo2-save\", \"version\": 1 , \n\t }")]
        [TestCase("[1, 2,]")]
        [TestCase("[1, 2, \r\n]")]
        [TestCase("{\"a\": [1,], \"b\": 2}")]
        public void TrailingComma_IsNotJson(string text)
        {
            Assert.AreEqual(SaveProblem.NotJson, ProblemOf(text));
        }

        /// <summary>온전한 저장의 닫는 괄호마다 그 앞 값 뒤에 쉼표를 하나 넣어 본다. 객체든 목록이든 JSON 이 아니라고 거절한다.</summary>
        [Test]
        public void TrailingCommaBeforeEveryClosingBracket_IsNotJson()
        {
            var text = Json(Meta().WithRun(SavedRun.Of(RunFixture.WinAll(RunFixture.TrialWithoutPetsData, 3, untilBattle: 2))));
            var closings = 0;
            for (var i = 0; i < text.Length; i++)
            {
                if (text[i] != '}' && text[i] != ']') continue;
                var end = i;
                while (char.IsWhiteSpace(text[end - 1])) end--;
                var broken = text.Substring(0, end) + "," + text.Substring(end);
                Assert.AreEqual(SaveProblem.NotJson, ProblemOf(broken), "comma before the bracket at " + i);
                closings++;
            }

            Assert.Greater(closings, 15);
        }

        [Test]
        public void RandomBytes_AreNeverRead()
        {
            var random = new Random(918273);
            for (var i = 0; i < 200; i++)
            {
                var bytes = new byte[random.Next(1, 300)];
                random.NextBytes(bytes);
                Assert.Throws<SaveFormatException>(() => SaveFormat.Current.Read(bytes));
            }
        }

        /// <summary>한 바이트가 바뀐 파일은 읽지 않거나, 읽으면 값의 규칙을 지킨 저장이다.</summary>
        [Test]
        public void FlippedByte_IsRejectedOrStillFollowsTheRules()
        {
            var bytes = SaveFormat.Current.Write(WithRun());
            for (var at = 0; at < bytes.Length; at++)
            {
                var flipped = bytes.ToArray();
                flipped[at] ^= 0x01;
                try
                {
                    var data = SaveFormat.Current.Read(flipped);
                    Assert.AreEqual(Json(data), Json(SaveFormat.Current.Read(SaveFormat.Current.Write(data))));
                }
                catch (SaveFormatException)
                {
                }
            }
        }

        [TestCase("[]")]
        [TestCase("42")]
        [TestCase("{}")]
        [TestCase("{\"format\": \"other-game\", \"version\": 1}")]
        [TestCase("{\"format\": 1, \"version\": 1}")]
        public void OtherJson_IsNotASave(string text)
        {
            Assert.AreEqual(SaveProblem.NotASave, ProblemOf(text));
        }

        [Test]
        public void NewerVersion_IsNewerVersion()
        {
            var json = Json(Meta()).Replace(Version(SaveFormat.LatestVersion), Version(SaveFormat.LatestVersion + 1));
            Assert.AreEqual(SaveProblem.NewerVersion, ProblemOf(json));
        }

        [TestCase(0)]
        [TestCase(-3)]
        public void OlderVersionWithoutMigration_IsUnsupported(int version)
        {
            var json = Json(Meta()).Replace(Version(SaveFormat.LatestVersion), Version(version));
            Assert.AreEqual(SaveProblem.UnsupportedVersion, ProblemOf(json));
        }

        /// <summary>모양이 틀린 파일. 칸 하나를 바꾸거나 빼거나 더한 것이다.</summary>
        [TestCase("\"speed\": 3", "\"speed\": 0", "speed must be 1 or more")]
        [TestCase("\"speed\": 3", "\"speed\": \"3\"", "settings.speed must be a number")]
        [TestCase("\"speed\": 3", "\"speed\": 3.5", "settings.speed must be a whole number")]
        [TestCase("\"speed\": 3", "\"speed\": 03", "settings.speed must be a whole number")]
        [TestCase("\"speed\": 3", "\"speed\": 3e0", "settings.speed must be a whole number")]
        [TestCase("\"speed\": 3", "\"speed\": -0", "settings.speed must be a whole number")]
        [TestCase("\"autoBattle\": true", "\"autoBattle\": 1", "settings.autoBattle must be true or false")]
        [TestCase("\"autoBattle\": true", "\"autoBattle\": true, \"volume\": 3", "settings has an unknown key: volume")]
        [TestCase("\"autoBattle\": true", "\"autoBattle\": true, \"autoBattle\": false", "settings has the key autoBattle twice")]
        [TestCase("\"level\": 4", "\"level\": 0", "char_knight: level must be 1 or more")]
        [TestCase("\"selectedId\": \"char_knight\"", "\"selectedId\": \"char_mage\"", "selectedId char_mage is not owned")]
        [TestCase("\"slots\": [\"pet_moss\", null, \"pet_freya\"]", "\"slots\": [\"pet_moss\", null]", "slots must have 3 entries")]
        [TestCase("\"slots\": [\"pet_moss\", null, \"pet_freya\"]", "\"slots\": [\"pet_moss\", \"pet_moss\", null]", "pet pet_moss is in two slots")]
        [TestCase("\"slots\": [\"pet_moss\", null, \"pet_freya\"]", "\"slots\": [\"pet_owl\", null, null]", "slot pet pet_owl is not owned")]
        [TestCase("\"evolution\": 1", "\"evolution\": 3", "evolution must be between 0 and 2")]
        [TestCase("\"phase\": \"Offer\"", "\"phase\": \"Shop\"", "run.state.phase is unknown: Shop")]
        [TestCase("\"phase\": \"Offer\"", "\"phase\": \"1\"", "run.state.phase is unknown: 1")]
        [TestCase("\"adventure\": null", "\"adventure\": {}", "run holds exactly one of state and adventure")]
        [TestCase("\"runId\": \"trial\"", "\"runId\": \"\"", "run.runId must be a non-empty string")]
        [TestCase("\"pendingPick\": null,", "", "run.state needs the key pendingPick")]
        [TestCase("\"guaranteeRare\": false", "\"guaranteeRare\": null", "guaranteeRare must be true or false")]
        public void WrongShape_IsBadShape(string from, string to, string message)
        {
            var json = Json(WithRun());
            Assert.AreEqual(1, json.Split(new[] { from }, StringSplitOptions.None).Length - 1, "the test changes one place: " + from);
            var e = Assert.Throws<SaveFormatException>(() => SaveFormat.Current.Read(Encoding.UTF8.GetBytes(json.Replace(from, to))));
            Assert.AreEqual(SaveProblem.BadShape, e.Problem, e.Message);
            StringAssert.Contains(message, e.Message);
        }

        [Test]
        public void TopLevelUnknownKey_IsBadShape()
        {
            var json = Json(Meta()).Replace("\"run\": null", "\"run\": null,\n  \"account\": \"me@example.com\"");
            Assert.AreEqual(SaveProblem.BadShape, ProblemOf(json));
        }

        [Test]
        public void Bom_IsRead()
        {
            var bytes = new byte[] { 0xEF, 0xBB, 0xBF }.Concat(SaveFormat.Current.Write(Meta())).ToArray();
            Assert.AreEqual(Json(Meta()), Json(SaveFormat.Current.Read(bytes)));
        }

        /// <summary>
        /// 버전 1 로 쓴 파일을 얼려 둔 것. 형식을 바꿔도 이 파일은 계속 읽혀야 한다. 버전을 올리면 이 시험이 곧 옛 버전 읽기 시험이 된다.
        /// </summary>
        [Test]
        public void FrozenVersion1File_IsStillRead()
        {
            var bytes = File.ReadAllBytes(RunFixture.Find("Tests", "EditMode", "Save", "Fixtures", "save-v1.json"));
            var file = SaveFormat.Current.ReadFile(bytes);
            Assert.AreEqual(1, file.Seq);
            var data = file.Data;
            Assert.AreEqual(2, data.Settings.Speed);
            Assert.AreEqual(3, data.Characters.Owned["char_knight"]);
            CollectionAssert.AreEqual(new[] { "pet_freya", null, "pet_pebble" }, data.Pets.Slots);
            Assert.AreEqual(RunPhase.Replace, data.Run.State.Phase);
            // 시험 런 데이터가 바뀌면 이 런은 잇지 못할 수 있다. 그때도 예외 없이 이유를 돌려준다.
            var resumed = data.Run.Resume(RunFixture.TrialWithoutPetsData);
            Assert.IsTrue(resumed.Succeeded || resumed.Problem != null);
        }

        /// <summary>
        /// 옛 버전 옮기기. 버전 0 을 꾸며(설정이 맨 위에 흩어져 있고 펫이 없던 모양) 버전 1 형식으로 옮기기 단계가 도는지 본다.
        /// </summary>
        [Test]
        public void OldVersion_IsMigratedStepByStep()
        {
            var format = new SaveFormat(1, new[] { new SaveMigration(0, VersionZeroToOne) });
            var old = "{\"format\": \"dungeongo2-save\", \"version\": 0, \"speed\": 2, \"autoBattle\": true, \"characters\": {\"owned\": [{\"characterId\": \"char_knight\", \"level\": 5}], \"selectedId\": \"char_knight\"}, \"run\": null}";

            var data = format.Read(Encoding.UTF8.GetBytes(old));
            Assert.AreEqual(2, data.Settings.Speed);
            Assert.IsTrue(data.Settings.AutoBattle);
            Assert.AreEqual(5, data.Characters.Owned["char_knight"]);
            CollectionAssert.IsEmpty(data.Pets.Owned);
            StringAssert.Contains("\"version\": 1,", Encoding.UTF8.GetString(format.Write(data)));
        }

        [Test]
        public void MigrationThatFails_IsBadShape()
        {
            var format = new SaveFormat(1, new[] { new SaveMigration(0, VersionZeroToOne) });
            var old = "{\"format\": \"dungeongo2-save\", \"version\": 0, \"characters\": {\"owned\": [], \"selectedId\": null}, \"run\": null}";
            Assert.AreEqual(SaveProblem.BadShape, Assert.Throws<SaveFormatException>(() => format.Read(Encoding.UTF8.GetBytes(old))).Problem);
        }

        /// <summary>테스트용 버전 0 → 1: 맨 위의 speed, autoBattle 을 settings 로 묶고, 없던 pets 를 비워 더하고, 없던 순번을 0 으로, 검사합 자리를 더한다.</summary>
        private static XElement VersionZeroToOne(XElement root)
        {
            var speed = root.Element("speed") ?? throw new ArgumentException("speed is missing");
            var auto = root.Element("autoBattle") ?? throw new ArgumentException("autoBattle is missing");
            speed.Remove();
            auto.Remove();
            var converted = XElement.Parse("<root type=\"object\"><settings type=\"object\"/><pets type=\"object\"><owned type=\"array\"/>" +
                "<slots type=\"array\"><item type=\"null\"/><item type=\"null\"/><item type=\"null\"/></slots></pets></root>");
            var settings = converted.Element("settings");
            settings.Add(speed, auto);
            root.Element("characters").AddAfterSelf(converted.Element("pets"));
            root.Element("characters").AddBeforeSelf(settings);
            root.Element("settings").AddBeforeSelf(new XElement("seq", new XAttribute("type", "number"), "0"));
            root.Element("settings").AddBeforeSelf(new XElement("checksum", new XAttribute("type", "string"), "migrated"));
            return root;
        }
    }
}
