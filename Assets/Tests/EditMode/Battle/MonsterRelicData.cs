using System;
using System.IO;
using System.Text;
using DungeonGO2.Battle.Data;
using DungeonGO2.Battle.Monsters;
using DungeonGO2.Battle.Relics;

namespace DungeonGO2.Tests.EditMode.Battle
{
    /// <summary>Assets/Data/Monster 와 Assets/Data/Relic 의 JSON 을 게임과 같은 읽기로. 글자를 바꿔 읽으면 잘못된 데이터를 만든다.</summary>
    internal static class MonsterRelicData
    {
        private static MonsterBook _book;
        private static RelicBook _relics;

        private static BattleDataReader Reader => new BattleDataReader(BattleDataFile.Bytes("skills.json"), BattleDataFile.Bytes("statuses.json"), BattleDataFile.Bytes("battle-config.json"));

        public static MonsterBook Book => _book ?? (_book = ReadBook());

        public static RelicBook Relics => _relics ?? (_relics = ReadRelics());

        /// <summary>file 의 글자에 change 를 한 뒤 몬스터 묶음을 읽는다. file 은 monsters.json, patterns.json, encounters.json, elite-traits.json 중 하나다.</summary>
        public static MonsterBook ReadBook(string file = null, Func<string, string> change = null)
        {
            byte[] Load(string name) => name == file ? Changed(Monster(name), change) : File.ReadAllBytes(Monster(name));
            return Reader.Monsters(Load("monsters.json"), Load("patterns.json"), Load("encounters.json"), Load("elite-traits.json"));
        }

        public static RelicBook ReadRelics(Func<string, string> change = null)
        {
            var path = BattleGoldenLogTests.FindAsset("Data", "Relic", "relics.json");
            return Reader.Relics(change == null ? File.ReadAllBytes(path) : Changed(path, change));
        }

        public static string Text(string folder, string name) => File.ReadAllText(BattleGoldenLogTests.FindAsset("Data", folder, name), Encoding.UTF8);

        /// <summary>text 에서 처음 나오는 from 하나를 to 로 바꾼다. 없으면 실패다.</summary>
        public static string Once(string text, string from, string to)
        {
            var at = text.IndexOf(from, StringComparison.Ordinal);
            NUnit.Framework.Assert.GreaterOrEqual(at, 0, from);
            return text.Substring(0, at) + to + text.Substring(at + from.Length);
        }

        /// <summary>text 에서 처음 나오는 "field": 숫자 하나의 숫자를 to 로 바꾼다. 데이터의 지금 수치를 몰라도 된다. 없으면 실패다.</summary>
        public static string Field(string text, string field, string to)
        {
            var pattern = new System.Text.RegularExpressions.Regex("(\"" + field + "\": )-?[0-9]+(\\.[0-9]+)?");
            NUnit.Framework.Assert.IsTrue(pattern.IsMatch(text), field);
            return pattern.Replace(text, "${1}" + to, 1);
        }

        private static string Monster(string name) => BattleGoldenLogTests.FindAsset("Data", "Monster", name);

        private static byte[] Changed(string path, Func<string, string> change)
        {
            var before = File.ReadAllText(path, Encoding.UTF8);
            var after = change(before);
            if (after == before) throw new InvalidOperationException("the change did nothing to " + Path.GetFileName(path));
            return Encoding.UTF8.GetBytes(after);
        }
    }
}
