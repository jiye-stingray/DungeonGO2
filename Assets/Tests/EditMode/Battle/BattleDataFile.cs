using System.Collections.Generic;
using System.IO;
using System.Linq;
using DungeonGO2.Battle;
using DungeonGO2.Battle.Data;

namespace DungeonGO2.Tests.EditMode.Battle
{
    /// <summary>
    /// Assets/Data/Battle 의 JSON 을 테스트가 쓰는 전투로 읽는다. 읽기는 데모와 같은 <see cref="BattleDataReader"/> 이고,
    /// 터미널 도구의 읽기와는 따로 있어 두 읽기가 같은 기준 로그를 내는지 본다.
    /// </summary>
    internal static class BattleDataFile
    {
        private const int GoldenSeed = 918273;

        private static BattleDataReader _reader;
        private static Dictionary<string, SkillDef> _skills;

        private static BattleDataReader Reader =>
            _reader ?? (_reader = new BattleDataReader(Bytes("skills.json"), Bytes("statuses.json"), Bytes("battle-config.json")));

        public static IReadOnlyDictionary<string, StatusDef> Statuses => Reader.Statuses;

        /// <summary>파일에 적힌 스킬. 정의는 바뀌지 않으므로 한 번만 만든다.</summary>
        public static IReadOnlyDictionary<string, SkillDef> Skills => _skills ?? (_skills = Reader.Skills.ToDictionary(skill => skill.Id));

        /// <summary>characters.json 과 pets.json. 스킬은 skills.json 의 정의다.</summary>
        public static IReadOnlyDictionary<string, DungeonGO2.Hero.CharacterDef> Characters => Reader.Characters(Bytes("characters.json")).ToDictionary(character => character.Id);

        public static IReadOnlyDictionary<string, DungeonGO2.Hero.PetDef> Pets => Reader.Pets(Bytes("pets.json")).ToDictionary(pet => pet.Id);

        /// <summary>기준 로그와 같은 시드의 자동전투.</summary>
        public static BattleSetup Battle(string name) => Reader.Battle(Bytes(name), GoldenSeed);

        public static BattleConfig Config() => Reader.Config();

        public static StatRange Limit(StatType stat) => Reader.Limit(stat);

        public static byte[] Bytes(string name) => File.ReadAllBytes(BattleGoldenLogTests.FindAsset("Data", "Battle", name));
    }
}
