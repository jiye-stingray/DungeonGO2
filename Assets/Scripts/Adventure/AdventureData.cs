using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Xml;
using System.Xml.Linq;
using DungeonGO2.Battle;
using DungeonGO2.Battle.Data;
using DungeonGO2.Battle.Monsters;
using DungeonGO2.Battle.Relics;
using DungeonGO2.Hero;
using DungeonGO2.Run;

namespace DungeonGO2.Adventure
{
    /// <summary>모험 데이터 파일의 내용. 읽는 쪽(유니티, 도구, 테스트)이 바이트로 채운다.</summary>
    public sealed class AdventureFiles
    {
        /// <summary>battle-config.json.</summary>
        public byte[] Config { get; set; }
        /// <summary>statuses.json.</summary>
        public byte[] Statuses { get; set; }
        /// <summary>characters.json.</summary>
        public byte[] Characters { get; set; }
        /// <summary>pets.json.</summary>
        public byte[] Pets { get; set; }
        /// <summary>스킬 파일들. 캐릭터·펫·카드·몬스터·유물의 스킬이 모두 여기 있어야 한다.</summary>
        public IReadOnlyList<byte[]> Skills { get; set; }
        /// <summary>augments.json.</summary>
        public byte[] Augments { get; set; }
        /// <summary>monsters.json.</summary>
        public byte[] Monsters { get; set; }
        /// <summary>patterns.json.</summary>
        public byte[] Patterns { get; set; }
        /// <summary>encounters.json.</summary>
        public byte[] Encounters { get; set; }
        /// <summary>elite-traits.json.</summary>
        public byte[] Traits { get; set; }
        /// <summary>relics.json.</summary>
        public byte[] Relics { get; set; }
        /// <summary>챕터 파일(chapter-1.json).</summary>
        public byte[] Chapter { get; set; }
        /// <summary>events.json.</summary>
        public byte[] Events { get; set; }
        /// <summary>판의 틀(adventure-battle.json). 판 이름과 배속만 있고 적·플레이어·펫이 없다.</summary>
        public byte[] Battle { get; set; }
        /// <summary>도전 단계(challenges.json).</summary>
        public byte[] Challenges { get; set; }
    }

    /// <summary>
    /// 모험 하나에 필요한 정적 데이터를 한 번에 읽어 둔 것. 만든 뒤 바뀌지 않아 여러 모험이 함께 써도 된다.
    /// 읽을 때 챕터의 모든 depth 에 나올 수 있는 노드의 구성이 있는지와, 챕터의 이벤트가 모두 있는지 본다.
    /// </summary>
    public sealed class AdventureData
    {
        private readonly BattleDataReader _battles;
        private readonly byte[] _frame;
        private readonly IReadOnlyDictionary<string, SkillDef> _skills;
        private readonly IReadOnlyDictionary<string, CharacterDef> _characters;
        private readonly IReadOnlyDictionary<string, PetDef> _pets;

        private AdventureData(BattleDataReader battles, byte[] frame, IReadOnlyDictionary<string, CharacterDef> characters, IReadOnlyDictionary<string, PetDef> pets,
            AugmentCatalog catalog, MonsterBook monsters, RelicBook relics, ChapterDef chapter, IEnumerable<EventDef> events, ChallengeBook challenges)
        {
            _battles = battles;
            _frame = frame;
            _skills = battles.Skills.ToDictionary(skill => skill.Id);
            _characters = characters;
            _pets = pets;
            Catalog = catalog;
            Monsters = monsters;
            Relics = relics;
            Chapter = chapter;
            Challenges = challenges;
            Events = new ReadOnlyDictionary<string, EventDef>(events.ToDictionary(def => def.Id));
            StatLimits = battles.Config().StatLimits;
        }

        public AugmentCatalog Catalog { get; }
        public MonsterBook Monsters { get; }
        public RelicBook Relics { get; }
        public ChapterDef Chapter { get; }
        /// <summary>도전 단계(11 규칙 9).</summary>
        public ChallengeBook Challenges { get; }
        public IReadOnlyDictionary<string, EventDef> Events { get; }
        /// <summary>전투 밖에서 최대 HP 를 구할 때 쓰는 스탯 범위. 전투와 같은 설정 파일의 것이다.</summary>
        public StatLimits StatLimits { get; }

        /// <summary>시작 구성의 로드아웃. 런 스킬·런 보정·시작 HP 는 비어 있어 부르는 쪽이 채운다. 맞지 않는 구성은 ArgumentException 이다.</summary>
        public PlayerLoadout Loadout(AdventureStart start)
        {
            if (start == null) throw new ArgumentException("start is null");
            if (!_characters.TryGetValue(start.CharacterId, out var character)) throw new ArgumentException("start: unknown character " + start.CharacterId);
            SkillDef weapon = null;
            if (start.WeaponSkillId != null && !_skills.TryGetValue(start.WeaponSkillId, out weapon)) throw new ArgumentException("start: unknown weapon skill " + start.WeaponSkillId);
            var loadout = new PlayerLoadout { Character = character, Level = start.Level, WeaponSkill = weapon };
            for (var slot = 0; slot < start.Pets.Count; slot++)
            {
                var pet = start.Pets[slot];
                if (pet == null) continue;
                if (!_pets.TryGetValue(pet.PetId, out var def)) throw new ArgumentException("start: unknown pet " + pet.PetId);
                loadout.Pets[slot] = new PetInstance(def, pet.Level);
            }

            return loadout;
        }

        /// <summary>시작 구성의 카드 규칙. 캐릭터와 무기가 이미 가진 스킬을 주는 카드는 나오지 않고, 런 칸 수는 캐릭터와 무기로 정해진다.</summary>
        public AugmentRules Rules(AdventureStart start)
        {
            var loadout = Loadout(start);
            return AugmentRules.For(Catalog, loadout.Character, loadout.WeaponSkill);
        }

        /// <summary>시작 구성이 조립되는지 본다. 안 되면 ArgumentException 이다.</summary>
        public void CheckStart(AdventureStart start)
        {
            try
            {
                PartyAssembler.Assemble(Loadout(start));
            }
            catch (ArgumentException e) when (!e.Message.StartsWith("start:", StringComparison.Ordinal))
            {
                throw new ArgumentException("start: " + e.Message);
            }
        }

        /// <summary>판의 틀을 그 시드로 새로 만든다. 적·플레이어·펫이 비어 있다.</summary>
        public BattleSetup Frame(int seed) => _battles.Battle(_frame, seed);

        public EventDef Event(string id) => id != null && Events.TryGetValue(id, out var def) ? def : throw new ArgumentException("unknown event: " + id);

        /// <summary>
        /// 파일 내용을 읽어 확인한다. 잘못된 내용은 ArgumentException 이다. 받은 바이트는 복사해 두므로, 부른 쪽이 나중에 배열을 바꿔도 읽은 데이터는 그대로다.
        /// </summary>
        public static AdventureData Read(AdventureFiles files)
        {
            if (files == null) throw new ArgumentException("files is null");
            try
            {
                if (files.Skills == null || files.Skills.Count == 0) throw new ArgumentException("skills is null or empty");
                var battles = new BattleDataReader(files.Skills, new[] { Need(files.Statuses, "statuses") }, Need(files.Config, "config"));
                var skills = battles.Skills.ToDictionary(skill => skill.Id);
                var characters = battles.Characters(Need(files.Characters, "characters")).ToDictionary(character => character.Id);
                var pets = battles.Pets(Need(files.Pets, "pets")).ToDictionary(pet => pet.Id);
                var catalog = AugmentCatalog.Read(Need(files.Augments, "augments"), skills);
                var monsters = battles.Monsters(Need(files.Monsters, "monsters"), Need(files.Patterns, "patterns"), Need(files.Encounters, "encounters"), Need(files.Traits, "traits"));
                var relics = battles.Relics(Need(files.Relics, "relics"));
                var chapter = AdventureJson.Chapter(Need(files.Chapter, "chapter"));
                var events = AdventureJson.Events(Need(files.Events, "events"));
                var challenges = ChallengeBook.Read(Need(files.Challenges, "challenges"));
                var frame = (byte[])Need(files.Battle, "battle").Clone();
                AdventureJson.CheckFrame(frame);
                battles.Battle(frame, 0);

                CheckEvents(chapter, events);
                CheckEncounters(chapter, monsters);

                return new AdventureData(battles, frame, characters, pets, catalog, monsters, relics, chapter, events, challenges);
            }
            catch (Exception e) when (e is KeyNotFoundException || e is FormatException || e is OverflowException || e is InvalidCastException ||
                                      e is NullReferenceException || e is XmlException)
            {
                // 전투 데이터 읽기(BattleDataReader)는 잘못된 내용을 이 예외들로 알린다. 부르는 쪽은 ArgumentException 하나만 받는다.
                throw new ArgumentException(e.GetType().Name + ": " + e.Message);
            }
        }

        private static void CheckEvents(ChapterDef chapter, IReadOnlyList<EventDef> events)
        {
            var twice = events.GroupBy(def => def.Id).FirstOrDefault(group => group.Count() > 1);
            if (twice != null) throw new ArgumentException("event " + twice.Key + " is defined twice");
            var missing = chapter.EventIds.FirstOrDefault(id => events.All(def => def.Id != id));
            if (missing != null) throw new ArgumentException("chapter " + chapter.Id + ": unknown event " + missing);
        }

        /// <summary>
        /// 모든 depth 에 그 자리에 나올 수 있는 노드의 구성이 있는지 본다(12 규칙 2-5). 전투는 모든 depth(문과 스테이지 첫 방, 이벤트 전투),
        /// 엘리트는 스테이지 마지막 방과 둘째 스테이지부터의 갈림길, 보스는 마지막 방이다.
        /// </summary>
        private static void CheckEncounters(ChapterDef chapter, MonsterBook monsters)
        {
            monsters.Table(chapter.EncounterTableId);
            for (var depth = 0; depth <= chapter.LastDepth; depth++)
            {
                var slot = chapter.SlotAt(depth);
                var nodes = new List<EncounterNode>();
                if (slot == RoomSlot.ChapterEnd) nodes.Add(EncounterNode.Boss);
                else nodes.Add(EncounterNode.Battle);
                if (slot == RoomSlot.StageEnd || (slot == RoomSlot.Crossroad && chapter.StageOf(depth) > 0 && chapter.RoomWeights[RoomKind.Elite] > 0)) nodes.Add(EncounterNode.Elite);
                foreach (var node in nodes)
                {
                    if (monsters.Candidates(chapter.EncounterTableId, node, depth).Count == 0)
                    {
                        throw new ArgumentException("encounter table " + chapter.EncounterTableId + " has no " + node + " encounter at depth " + depth);
                    }
                }
            }
        }

        private static byte[] Need(byte[] bytes, string name) => bytes ?? throw new ArgumentException(name + " is null");
    }

    /// <summary>모험 데이터의 JSON 형식을 읽는다. 모르는 키와 빠진 키를 거절한다.</summary>
    internal static class AdventureJson
    {
        public static ChapterDef Chapter(byte[] json)
        {
            var root = RunJson.Parse(json);
            RunJson.Keys(root, "chapter", "chapterId", "name", "number", "stageCount", "roomsPerStage", "doorCounts", "roomWeights", "encounterTableId", "eventIds", "heal", "coins");
            var doors = RunJson.Need(root, "doorCounts");
            RunJson.Keys(doors, "doorCounts", "min", "max");
            var weights = RunJson.Need(root, "roomWeights");
            var kinds = weights.Elements().ToDictionary(element => RunJson.Named<RoomKind>("roomWeights", RunJson.Name(element)), element => RunJson.Whole(RunJson.NumberOf(element, "roomWeights." + RunJson.Name(element))));
            var heal = RunJson.Need(root, "heal");
            RunJson.Keys(heal, "heal", "winPercent", "stageEndPercent", "restPercent", "treasurePercent");
            var coins = RunJson.Need(root, "coins");
            RunJson.Keys(coins, "coins", "battle", "elite", "boss", "relicFallback", "treasure");
            return new ChapterDef(RunJson.Text(root, "chapterId"), RunJson.Text(root, "name"), RunJson.Whole(root, "number"), RunJson.Whole(root, "stageCount"),
                RunJson.Whole(root, "roomsPerStage"), RunJson.Whole(doors, "min"), RunJson.Whole(doors, "max"), kinds, RunJson.Text(root, "encounterTableId"),
                RunJson.Items(root, "eventIds").Select(Texts("eventIds")),
                new ChapterHeal(RunJson.Whole(heal, "winPercent"), RunJson.Whole(heal, "stageEndPercent"), RunJson.Whole(heal, "restPercent"), RunJson.Whole(heal, "treasurePercent")),
                new ChapterCoins(RunJson.Whole(coins, "battle"), RunJson.Whole(coins, "elite"), RunJson.Whole(coins, "boss"), RunJson.Whole(coins, "relicFallback"),
                    RunJson.Whole(coins, "treasure")));
        }

        public static IReadOnlyList<EventDef> Events(byte[] json)
        {
            var root = RunJson.Parse(json);
            RunJson.Keys(root, "events", "events");
            return RunJson.Items(root, "events").Select(Event).ToList().AsReadOnly();
        }

        private static EventDef Event(XElement element)
        {
            RunJson.Keys(element, "event", "id", "title", "body", "options");
            var id = RunJson.Text(element, "id");
            try
            {
                return new EventDef(id, RunJson.Text(element, "title"), RunJson.Text(element, "body"), RunJson.Items(element, "options").Select(Option));
            }
            catch (ArgumentException e) when (!e.Message.StartsWith("event ", StringComparison.Ordinal))
            {
                throw new ArgumentException("event " + id + ": " + e.Message);
            }
        }

        private static EventOption Option(XElement element)
        {
            RunJson.Keys(element, "option", "text", "branches");
            return new EventOption(RunJson.Text(element, "text"), RunJson.Items(element, "branches").Select(branch =>
            {
                RunJson.Keys(branch, "branch", "chance", "effects");
                return new EventBranch(RunJson.Whole(branch, "chance"), RunJson.Items(branch, "effects").Select(Effect));
            }));
        }

        /// <summary>결과 하나는 키가 하나인 객체다: hpPercent, coins, modifier, battle(true).</summary>
        private static EventEffect Effect(XElement element)
        {
            RunJson.Keys(element, "effect", "hpPercent", "coins", "modifier", "battle");
            var keys = element.Elements().Select(RunJson.Name).ToList();
            if (keys.Count != 1) throw new ArgumentException("an effect has exactly one of hpPercent, coins, modifier, battle");
            switch (keys[0])
            {
                case "hpPercent": return EventEffect.HpPercent(RunJson.Whole(element, "hpPercent"));
                case "coins": return EventEffect.Coins(RunJson.Whole(element, "coins"));
                case "modifier":
                    var modifier = RunJson.Need(element, "modifier");
                    RunJson.Keys(modifier, "modifier", "stat", "kind", "value");
                    return EventEffect.Modifier(new StatChange(RunJson.Named<StatType>("stat", RunJson.Text(modifier, "stat")),
                        RunJson.Named<ModifierKind>("kind", RunJson.Text(modifier, "kind")), BattleDataReader.Number(RunJson.NumberText(modifier, "value"))));
                default:
                    var battle = RunJson.Need(element, "battle");
                    if ((string)battle.Attribute("type") != "boolean" || battle.Value != "true") throw new ArgumentException("battle must be true");
                    return EventEffect.Battle();
            }
        }

        /// <summary>판의 틀에는 판 이름과 배속만 둔다. 적은 구성에서, 플레이어와 펫은 시작 구성에서 넣는다.</summary>
        public static void CheckFrame(byte[] json)
        {
            var root = RunJson.Parse(json);
            RunJson.Keys(root, "battle", "battleId", "speed", "enemies");
            if (RunJson.Items(root, "enemies").Any()) throw new ArgumentException("the adventure battle frame has enemies; encounters fill them");
        }

        private static Func<XElement, string> Texts(string key) => item =>
        {
            if ((string)item.Attribute("type") != "string" || string.IsNullOrEmpty(item.Value)) throw new ArgumentException(key + " must hold non-empty strings");
            return item.Value;
        };
    }
}
