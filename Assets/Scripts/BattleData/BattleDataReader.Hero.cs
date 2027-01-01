using System;
using System.Collections.Generic;
using System.Linq;
using System.Xml.Linq;
using DungeonGO2.Hero;

namespace DungeonGO2.Battle.Data
{
    /// <summary>characters.json 과 pets.json 읽기(기획서 08, 09). 스킬은 이 읽기가 가진 스킬 정의에서 찾는다.</summary>
    public sealed partial class BattleDataReader
    {
        private static readonly string[] CharacterKeys = { "id", "name", "grade", "skillIds", "baseStats", "growthPerLevel", "initialEnergy", "spriteKey" };
        private static readonly string[] PetKeys = { "id", "name", "modifiers", "battleSkillId", "spriteKey" };
        private static readonly string[] PetModifierKeys = { "stat", "kind", "baseValue", "growthPerLevel" };
        private static readonly string[] StatKeys = Enum.GetValues(typeof(StatType)).Cast<StatType>().Select(Key).ToArray();

        /// <summary>characters.json 의 캐릭터. 파일 순서다. id 가 겹치면 거절한다.</summary>
        public IReadOnlyList<CharacterDef> Characters(byte[] json)
        {
            return Unique(ParseList(json, "characters").Select(ToCharacter).ToList(), character => character.Id, "character");
        }

        /// <summary>pets.json 의 펫. 파일 순서다. id 가 겹치면 거절한다.</summary>
        public IReadOnlyList<PetDef> Pets(byte[] json)
        {
            return Unique(ParseList(json, "pets").Select(ToPet).ToList(), pet => pet.Id, "pet");
        }

        private static IReadOnlyList<T> Unique<T>(List<T> items, Func<T, string> id, string what)
        {
            var twice = items.GroupBy(id).FirstOrDefault(group => group.Count() > 1);
            if (twice != null) throw new ArgumentException(what + " " + twice.Key + " is defined twice");
            return items.AsReadOnly();
        }

        private CharacterDef ToCharacter(XElement character)
        {
            CheckObject(character, "characters", CharacterKeys);
            var id = Text(character, "id");
            var stats = Value(character, "baseStats");
            CheckObject(stats, "baseStats", StatKeys);
            var growth = Map(character, "growthPerLevel").ToDictionary(value => StatOf(KeyOf(value), "growthPerLevel"), value => Number(value.Parent, value.Name.LocalName));
            return new CharacterDef(id, Text(character, "name"), Named<CharacterGrade>(character, "grade"),
                List(character, "skillIds").Select(skill => SkillOf(ItemText(skill, "skillIds"), "character " + id)),
                new StatBlock(stat => Number(stats, Key(stat))), growth, Whole(character, "initialEnergy"), OptionalText(character, "spriteKey"));
        }

        private PetDef ToPet(XElement pet)
        {
            CheckObject(pet, "pets", PetKeys);
            var id = Text(pet, "id");
            return new PetDef(id, Text(pet, "name"), List(pet, "modifiers").Select(ToPetModifier),
                SkillOf(Text(pet, "battleSkillId"), "pet " + id), OptionalText(pet, "spriteKey"));
        }

        private static PetModifier ToPetModifier(XElement modifier)
        {
            CheckObject(modifier, "modifiers", PetModifierKeys);
            return new PetModifier(Named<StatType>(modifier, "stat"), Named<ModifierKind>(modifier, "kind"), Number(modifier, "baseValue"), Number(modifier, "growthPerLevel"));
        }

        private SkillDef SkillOf(string id, string owner)
        {
            if (!_skills.TryGetValue(id, out var skill)) throw new ArgumentException(owner + ": unknown skill: " + id);
            return skill;
        }

        private static StatType StatOf(string key, string name)
        {
            var stat = Enum.GetValues(typeof(StatType)).Cast<StatType>().Where(value => Key(value) == key).ToArray();
            if (stat.Length == 0) throw new ArgumentException(name + " has an unknown stat: " + key);
            return stat[0];
        }
    }
}
