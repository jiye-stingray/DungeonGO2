using System;
using System.Collections.Generic;
using System.Linq;
using System.Xml.Linq;
using DungeonGO2.Battle.Monsters;
using DungeonGO2.Battle.Relics;

namespace DungeonGO2.Battle.Data
{
    /// <summary>
    /// 몬스터·패턴·구성·엘리트 특성(기획서 12)과 유물(12-1) 파일 읽기. 스킬과 상태는 이 읽기가 가진 정의에서 찾는다.
    /// 모르는 칸, 겹친 칸, 없는 스킬·패턴·몬스터를 가리키는 값은 거절한다.
    /// </summary>
    public sealed partial class BattleDataReader
    {
        private static readonly string[] MonsterKeys = { "id", "name", "unitType", "baseStats", "initialEnergy", "skillIds", "patternId", "immuneCategories", "spriteKey" };
        private static readonly string[] PatternKeys = { "id", "phases" };
        private static readonly string[] PhaseKeys = { "hpBelowPercent", "actions" };
        private static readonly string[] EncounterFileKeys = { "scaling", "tables", "encounters" };
        private static readonly string[] ScalingKeys = { "depthHpPercent", "depthAtkPercent", "chapterPercent" };
        private static readonly string[] TableKeys = { "id", "depths" };
        private static readonly string[] DepthKeys = { "minDepth", "maxDepth" };
        private static readonly string[] EncounterKeys = { "id", "tableId", "nodeType", "monsterIds", "minDepth", "maxDepth", "weight" };
        private static readonly string[] TraitFileKeys = { "firstStageChallenge", "traits" };
        private static readonly string[] TraitKeys = { "id", "name", "statChanges", "passiveId" };
        private static readonly string[] RelicFileKeys = { "offerCount", "relics" };
        private static readonly string[] RelicKeys = { "id", "name", "description", "passiveIds", "modifiers", "unlockedByDefault", "iconKey" };

        /// <summary>monsters.json, patterns.json, encounters.json, elite-traits.json 을 한 묶음으로. 구성의 마릿수 상한은 설정의 maxEnemies 다.</summary>
        public MonsterBook Monsters(byte[] monstersJson, byte[] patternsJson, byte[] encountersJson, byte[] traitsJson)
        {
            var patterns = Unique(ParseList(patternsJson, "patterns").Select(ToPattern).ToList(), pattern => pattern.Id, "pattern").ToDictionary(pattern => pattern.Id);
            var monsters = ParseList(monstersJson, "monsters").Select(monster => ToMonster(monster, patterns)).ToList();
            // 패턴의 스킬 참조는 그 패턴을 쓰는 몬스터가 검사한다. 쓰는 몬스터가 없는 패턴은 검사할 수 없어 두지 않는다.
            var unused = patterns.Keys.FirstOrDefault(id => monsters.All(monster => monster.Pattern?.Id != id));
            if (unused != null) throw new ArgumentException("pattern " + unused + " is not used by any monster");

            var encounters = Parse(encountersJson);
            CheckObject(encounters, "encounters.json", EncounterFileKeys);
            var scaling = Value(encounters, "scaling");
            CheckObject(scaling, "scaling", ScalingKeys);
            var traits = Parse(traitsJson);
            CheckObject(traits, "elite-traits.json", TraitFileKeys);

            return new MonsterBook(
                new MonsterScaling(Whole(scaling, "depthHpPercent"), Whole(scaling, "depthAtkPercent"), Whole(scaling, "chapterPercent")),
                monsters,
                List(encounters, "tables").Select(ToTable),
                List(encounters, "encounters").Select(ToEncounter),
                new EliteTraits(List(traits, "traits").Select(ToTrait), Whole(traits, "firstStageChallenge")),
                Config().MaxEnemies,
                Config().StatLimits);
        }

        /// <summary>relics.json.</summary>
        public RelicBook Relics(byte[] relicsJson)
        {
            var relics = Parse(relicsJson);
            CheckObject(relics, "relics.json", RelicFileKeys);
            return new RelicBook(List(relics, "relics").Select(ToRelic), Whole(relics, "offerCount"));
        }

        private MonsterDef ToMonster(XElement monster, IReadOnlyDictionary<string, PatternDef> patterns)
        {
            CheckObject(monster, "monsters", MonsterKeys);
            NotNull(monster, "skillIds", "immuneCategories");
            var id = Text(monster, "id");
            var stats = Value(monster, "baseStats");
            CheckObject(stats, "baseStats", StatKeys);
            var patternId = OptionalText(monster, "patternId");
            PatternDef pattern = null;
            if (patternId != null && !patterns.TryGetValue(patternId, out pattern)) throw new ArgumentException("monster " + id + ": unknown pattern: " + patternId);
            return new MonsterDef(id, Text(monster, "name"), Named<UnitType>(monster, "unitType"), new StatBlock(stat => Number(stats, Key(stat))),
                OptionalWhole(monster, "initialEnergy"), List(monster, "skillIds").Select(skill => SkillOf(ItemText(skill, "skillIds"), "monster " + id)),
                pattern, List(monster, "immuneCategories").Select(name => Parse<StatusCategory>("immuneCategories", ItemText(name, "immuneCategories"))),
                Text(monster, "spriteKey"));
        }

        private static PatternDef ToPattern(XElement pattern)
        {
            CheckObject(pattern, "patterns", PatternKeys);
            return new PatternDef(Text(pattern, "id"), List(pattern, "phases").Select(phase =>
            {
                CheckObject(phase, "phases", PhaseKeys);
                return new PatternPhase(Whole(phase, "hpBelowPercent"), List(phase, "actions").Select(action => ItemText(action, "actions")));
            }));
        }

        private static EncounterTable ToTable(XElement table)
        {
            CheckObject(table, "tables", TableKeys);
            var depths = Map(table, "depths").ToDictionary(range => Parse<EncounterNode>("depths", KeyOf(range)), range => Range(range, "depths"));
            return new EncounterTable(Text(table, "id"), depths);
        }

        private static EncounterDef ToEncounter(XElement encounter)
        {
            CheckObject(encounter, "encounters", EncounterKeys);
            return new EncounterDef(Text(encounter, "id"), Text(encounter, "tableId"), Named<EncounterNode>(encounter, "nodeType"),
                List(encounter, "monsterIds").Select(id => ItemText(id, "monsterIds")), Range(encounter, null), Whole(encounter, "weight"));
        }

        /// <summary>minDepth, maxDepth 두 칸. name 을 주면 그 두 칸만 있는 객체다.</summary>
        private static DepthRange Range(XElement element, string name)
        {
            if (name != null) CheckObject(element, name, DepthKeys);
            return new DepthRange(Whole(element, "minDepth"), Whole(element, "maxDepth"));
        }

        private EliteTraitDef ToTrait(XElement trait)
        {
            CheckObject(trait, "traits", TraitKeys);
            var id = Text(trait, "id");
            var changes = Map(trait, "statChanges").ToDictionary(value => StatOf(KeyOf(value), "statChanges"), value => Number(value.Parent, value.Name.LocalName));
            var passiveId = OptionalText(trait, "passiveId");
            return new EliteTraitDef(id, Text(trait, "name"), changes, passiveId == null ? null : SkillOf(passiveId, "elite trait " + id));
        }

        private RelicDef ToRelic(XElement relic)
        {
            CheckObject(relic, "relics", RelicKeys);
            NotNull(relic, "passiveIds", "modifiers");
            var id = Text(relic, "id");
            var modifiers = List(relic, "modifiers").Select(modifier => ToChange(modifier, "modifiers"));
            return new RelicDef(id, Text(relic, "name"), Text(relic, "description"), List(relic, "passiveIds").Select(skill => SkillOf(ItemText(skill, "passiveIds"), "relic " + id)),
                modifiers, Flag(relic, "unlockedByDefault"), Text(relic, "iconKey"));
        }
    }
}
