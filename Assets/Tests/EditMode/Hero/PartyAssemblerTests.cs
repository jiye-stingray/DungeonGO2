using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using DungeonGO2.Battle;
using DungeonGO2.Battle.Data;
using DungeonGO2.Hero;
using DungeonGO2.Tests.EditMode.Battle;
using NUnit.Framework;

namespace DungeonGO2.Tests.EditMode.Hero
{
    /// <summary>캐릭터와 펫 데이터로 전투의 플레이어 쪽을 만드는 규칙(기획서 08, 09).</summary>
    public class PartyAssemblerTests
    {
        private static CharacterDef Knight => BattleDataFile.Characters["char_knight"];
        private static SkillDef Skill(string id) => BattleDataFile.Skills[id];
        private static PetInstance Pet(string id, int level = 1, int evolution = 0) => new PetInstance(BattleDataFile.Pets[id], level, evolution);

        private static PlayerLoadout KnightLoadout(params PetInstance[] pets)
        {
            var slots = new PetInstance[BattleSetup.MaxCompanions];
            for (var i = 0; i < pets.Length; i++) slots[i] = pets[i];
            return new PlayerLoadout
            {
                Character = Knight,
                WeaponSkill = Skill("skill_fireball"),
                Pets = slots,
                RunSkills = { new SkillSetup(Skill("skill_cleave"), SkillSource.Run) }
            };
        }

        private static string Describe(UnitSetup unit)
        {
            return string.Join(" | ",
                string.Join(",", StatTypes.All.Select(stat => unit.BaseStats[stat].Tenths)),
                string.Join(",", unit.Modifiers.Select(m => m.Stat + ":" + m.Kind + ":" + m.Value.Tenths + ":" + m.Source.Kind + ":" + m.Source.Id)),
                unit.InitialEnergy, unit.StartHp,
                string.Join(",", unit.Skills.Select(skill => skill.Def.Id + ":" + skill.Source + ":" + skill.Def.Level)),
                string.Join(",", unit.ImmuneCategories));
        }

        [Test]
        public void Knight_IsThePlayerOfTheCurrentBattles()
        {
            var party = PartyAssembler.Assemble(KnightLoadout());

            foreach (var battle in new[] { "sample-battle.json", "boss-battle.json", "stat-battle.json" })
            {
                var player = BattleDataFile.Battle(battle).Player;
                if (player.Modifiers.Count > 0) continue;
                Assert.AreEqual(Describe(player), Describe(party.Player), battle);
            }

            Assert.AreEqual("char_knight", party.Player.SourceId);
            CollectionAssert.IsEmpty(party.Companions);
        }

        /// <summary>
        /// 지금 판(기본 판, 보스 판)의 플레이어가 기사다. 나머지 판(damage, stat, status, target, skill)은 규칙 하나를 보려고 스탯·스킬·보정을 일부러 바꾼 시험용 플레이어라 견주지 않는다.
        /// </summary>
        [TestCase("sample-battle.json")]
        [TestCase("boss-battle.json")]
        public void Knight_GivesTheSameBattleAsTheFile_ButForTheSourceId(string battle)
        {
            var file = BattleDataFile.Battle(battle);
            var assembled = PartyAssembler.Assemble(KnightLoadout()).ApplyTo(BattleDataFile.Battle(battle));
            assembled.Player.SourceId = file.Player.SourceId;

            Assert.AreEqual(BattleLogText.Write(BattleRun(file)), BattleLogText.Write(BattleRun(assembled)));
        }

        private static BattleState BattleRun(BattleSetup setup)
        {
            var battle = new BattleSimulation(setup, new TemporaryBattleRules());
            while (battle.Step() != StepResult.Ended) { }
            return battle.State;
        }

        [TestCase(1, 1000, 100, 50)]
        [TestCase(10, 1900, 190, 95)]
        public void CharacterLevel_GrowsHpAtkDefOnly(int level, int hp, int atk, int def)
        {
            var stats = Knight.StatsAt(level);
            Assert.AreEqual(new[] { hp, atk, def, 10, 5 }, new[] { stats[StatType.Hp].Whole, stats[StatType.Atk].Whole, stats[StatType.Def].Whole, stats[StatType.Spd].Whole, stats[StatType.CritRate].Whole });
        }

        [TestCase(CharacterGrade.Normal, true, 3)]
        [TestCase(CharacterGrade.Normal, false, 4)]
        [TestCase(CharacterGrade.Rare, true, 2)]
        [TestCase(CharacterGrade.Rare, false, 3)]
        [TestCase(CharacterGrade.Epic, true, 1)]
        [TestCase(CharacterGrade.Epic, false, 2)]
        public void Grade_LeavesTheRunItsSlots(CharacterGrade grade, bool weapon, int runSlots)
        {
            var character = TestCharacter(grade);
            Assert.AreEqual(runSlots, PartyAssembler.RunSkillSlots(character, weapon));

            var run = new[] { "skill_heal", "skill_venom", "skill_war_cry", "skill_shield_bash" }.Take(runSlots).Select(id => new SkillSetup(Skill(id), SkillSource.Run));
            var loadout = new PlayerLoadout { Character = character, WeaponSkill = weapon ? Skill("skill_fireball") : null, RunSkills = run.ToList() };
            var setup = PartyAssembler.Assemble(loadout).ApplyTo(BattleDataFile.Battle("sample-battle.json"));
            var state = new BattleSimulation(setup, new TemporaryBattleRules()).State;

            var slots = state.Slots.InstanceIds.Select(id => id.HasValue ? state.Units[0].Skills.Single(skill => skill.InstanceId == id).Def.Id : "-");
            var expected = character.Skills.Select(skill => skill.Id).Concat(weapon ? new[] { "skill_fireball" } : new string[0]).Concat(run.Select(skill => skill.Def.Id));
            CollectionAssert.AreEqual(expected, slots);
            Assert.AreEqual((int)grade + (weapon ? 1 : 0), state.Slots.LockedCount);

            loadout.RunSkills.Add(new SkillSetup(Skill("skill_arrow"), SkillSource.Run));
            StringAssert.Contains("the run fills " + runSlots + " skill slots", Assert.Catch<ArgumentException>(() => PartyAssembler.Assemble(loadout)).Message);
        }

        /// <summary>등급마다 고유 스킬 수가 다른 시험용 캐릭터. 스탯은 기사와 같다.</summary>
        private static CharacterDef TestCharacter(CharacterGrade grade)
        {
            var skills = new[] { "skill_smash", "skill_cleave" }.Take((int)grade).Select(Skill);
            return new CharacterDef("char_test_" + grade, grade.ToString(), grade, skills, Knight.BaseStats, Knight.GrowthPerLevel, 2, "knight_m");
        }

        [TestCase(CharacterGrade.Rare, 0, "a Rare character has 1 skills, not 0")]
        [TestCase(CharacterGrade.Epic, 1, "a Epic character has 2 skills, not 1")]
        [TestCase(CharacterGrade.Normal, 1, "a Normal character has 0 skills, not 1")]
        public void Grade_MustMatchTheSkillCount(CharacterGrade grade, int count, string word)
        {
            var skills = new[] { "skill_smash", "skill_cleave" }.Take(count).Select(Skill);
            var exception = Assert.Catch<ArgumentException>(() => new CharacterDef("c", "c", grade, skills, Knight.BaseStats, Knight.GrowthPerLevel, 2, null));
            StringAssert.Contains(word, exception.Message);
        }

        [Test]
        public void Character_RejectsPassiveSkillsAndGrowthOfOtherStats()
        {
            StringAssert.Contains("passive_counter is not an active skill", Assert.Catch<ArgumentException>(() =>
                new CharacterDef("c", "c", CharacterGrade.Rare, new[] { Skill("passive_counter") }, Knight.BaseStats, Knight.GrowthPerLevel, 2, null)).Message);
            StringAssert.Contains("Spd does not grow with the level", Assert.Catch<ArgumentException>(() =>
                new CharacterDef("c", "c", CharacterGrade.Rare, new[] { Skill("skill_smash") }, Knight.BaseStats,
                    new Dictionary<StatType, StatNumber> { { StatType.Spd, 1 } }, 2, null)).Message);
        }

        [Test]
        public void PetModifiers_GrowWithTheLevel_ForEveryStat()
        {
            // 캐릭터와 달리 펫 보정의 성장(09 규칙 4-3)은 Hp·Atk·Def 에 한정하지 않는다.
            var speed = new PetModifier(StatType.Spd, ModifierKind.Flat, 2, 1);
            Assert.AreEqual(40, speed.ValueAt(3).Tenths);
            var modifier = speed.At(3, 2);
            Assert.AreEqual(StatType.Spd, modifier.Stat);
            Assert.AreEqual(40, modifier.Value.Tenths);
            Assert.AreEqual(StatSourceKind.Pet, modifier.Source.Kind);
            Assert.AreEqual(2, modifier.Source.Id);
        }

        [Test]
        public void Pets_GiveModifiersFromTheirSlot_AndStandInSlotOrder()
        {
            var loadout = KnightLoadout();
            loadout.Pets = new[] { Pet("pet_moss"), null, Pet("pet_freya", level: 3) };
            var party = PartyAssembler.Assemble(loadout);

            CollectionAssert.AreEqual(new[] { "Hp:Flat:1000:Pet:0", "Atk:Flat:240:Pet:2" },
                party.Player.Modifiers.Select(m => m.Stat + ":" + m.Kind + ":" + m.Value.Tenths + ":" + m.Source.Kind + ":" + m.Source.Id));
            CollectionAssert.AreEqual(new[] { "0 pet_moss pet_moss_battle", "2 pet_freya pet_freya_battle" },
                party.Companions.Select(c => c.Slot + " " + c.PetId + " " + string.Join(",", c.Skills.Select(skill => skill.Id))));

            var state = new BattleSimulation(party.ApplyTo(BattleDataFile.Battle("sample-battle.json")), new TemporaryBattleRules()).State;
            Assert.AreEqual(1100, state.Units[0].MaxHp);
            Assert.AreEqual(124, state.Units[0].Stats[StatType.Atk].Whole);
        }

        [Test]
        public void ThreePets_FireInSlotOrderInTheSameRound()
        {
            var party = PartyAssembler.Assemble(KnightLoadout(Pet("pet_pebble"), Pet("pet_moss"), Pet("pet_freya")));
            var setup = party.ApplyTo(BattleDataFile.Battle("boss-battle.json"));
            setup.Enemies.ForEach(enemy => enemy.BaseStats = new StatBlock(stat => stat == StatType.Hp ? 100000 : enemy.BaseStats[stat]));
            var battle = new BattleSimulation(setup, new TemporaryBattleRules());
            while (battle.Step() != StepResult.Ended) { }

            var skills = battle.State.Units[0].Skills;
            var round = 0;
            var fired = new List<(int Round, BattleEvent Event)>();
            foreach (var e in battle.State.Events)
            {
                if (e.Payload is RoundStartedPayload started) round = started.Round;
                if (e.Type == EventType.PassiveTriggered && e.SourceRef?.Kind == SourceKind.Companion) fired.Add((round, e));
            }

            var round6 = fired.GroupBy(pair => pair.Round, pair => pair.Event).First(group => group.Count() == 3);
            CollectionAssert.AreEqual(new[] { "pet_pebble_battle", "pet_moss_battle", "pet_freya_battle" },
                round6.Select(e => skills.Single(skill => skill.InstanceId == e.Origin.SkillInstanceId).Def.Id));
            Assert.AreEqual(6, round6.Key);
        }

        [Test]
        public void Evolution_RaisesTheBattleSkillLevel()
        {
            var party = PartyAssembler.Assemble(KnightLoadout(Pet("pet_freya"), Pet("pet_moss", evolution: 0)));
            Assert.AreEqual(1, party.Companions[0].Skills.Single().Level);
            // 펫 배틀 스킬의 레벨 2 는 아직 없다. 진화를 쓰려면 레벨표 줄을 먼저 더한다.
            StringAssert.Contains("skill pet_freya_battle has no level 2", Assert.Catch<ArgumentException>(() =>
                PartyAssembler.Assemble(KnightLoadout(Pet("pet_freya", evolution: 1)))).Message);
            Assert.Catch<ArgumentException>(() => Pet("pet_freya", evolution: 3));
        }

        [Test]
        public void ThePetCannotBeInTwoSlots()
        {
            var loadout = KnightLoadout(Pet("pet_moss"), Pet("pet_moss"));
            StringAssert.Contains("pet pet_moss is in two slots", Assert.Catch<ArgumentException>(() => PartyAssembler.Assemble(loadout)).Message);
            loadout.Pets = new PetInstance[2];
            StringAssert.Contains("pets must have 3 slots", Assert.Catch<ArgumentException>(() => PartyAssembler.Assemble(loadout)).Message);
        }

        [Test]
        public void TheRunAddsSkillsModifiersAndStartHp()
        {
            var loadout = KnightLoadout(Pet("pet_freya"));
            loadout.RunSkills.Add(new SkillSetup(Skill("passive_counter"), SkillSource.Run, 2));
            loadout.RunModifiers.Add(new StatModifier(StatType.Atk, ModifierKind.Percent, 10, new StatSource(StatSourceKind.Run, 7)));
            loadout.StartHp = 321;
            var player = PartyAssembler.Assemble(loadout).Player;

            StringAssert.EndsWith("skill_cleave:Run:1,passive_counter:Run:2", string.Join(",", player.Skills.Select(s => s.Def.Id + ":" + s.Source + ":" + s.Def.Level)));
            CollectionAssert.AreEqual(new[] { "Pet:0", "Run:7" }, player.Modifiers.Select(m => m.Source.Kind + ":" + m.Source.Id));
            Assert.AreEqual(321, player.StartHp);

            loadout.RunSkills.Add(new SkillSetup(Skill("passive_last_stand"), SkillSource.Talent));
            StringAssert.Contains("must come from Run, not Talent", Assert.Catch<ArgumentException>(() => PartyAssembler.Assemble(loadout)).Message);
        }

        /// <summary>BattleLab 으로 펫 조합을 비교하는 판(Tools/BattleCli/CheckData/pet-compare, make.py 가 만든다)이 조립 결과와 같다.</summary>
        [TestCase("boss-battle", "none")]
        [TestCase("boss-battle", "freya", "pet_freya")]
        [TestCase("boss-battle", "moss", "pet_moss")]
        [TestCase("boss-battle", "pebble", "pet_pebble")]
        [TestCase("boss-battle", "all", "pet_freya", "pet_moss", "pet_pebble")]
        [TestCase("sample-battle", "none")]
        [TestCase("sample-battle", "freya", "pet_freya")]
        [TestCase("sample-battle", "moss", "pet_moss")]
        [TestCase("sample-battle", "pebble", "pet_pebble")]
        [TestCase("sample-battle", "all", "pet_freya", "pet_moss", "pet_pebble")]
        public void PetCompareBattles_AreTheAssembledParty(string battle, string name, params string[] pets)
        {
            var root = System.IO.Path.GetFullPath(System.IO.Path.Combine(System.IO.Path.GetDirectoryName(BattleGoldenLogTests.FindAsset("Data", "Battle", "characters.json")), "..", "..", ".."));
            var file = System.IO.File.ReadAllBytes(System.IO.Path.Combine(root, "Tools", "BattleCli", "CheckData", "pet-compare", battle + "-" + name + ".json"));
            var read = Reader().Battle(file, 1);
            var party = PartyAssembler.Assemble(KnightLoadout(pets.Select(id => Pet(id)).ToArray()));

            Assert.AreEqual(Describe(party.Player), Describe(read.Player));
            Assert.AreEqual(party.Player.SourceId, read.Player.SourceId);
            CollectionAssert.AreEqual(party.Companions.Select(c => c.Slot + " " + c.PetId + " " + string.Join(",", c.Skills.Select(skill => skill.Id))),
                read.Companions.Select(c => c.Slot + " " + c.PetId + " " + string.Join(",", c.Skills.Select(skill => skill.Id))));
            var original = BattleDataFile.Battle(battle + ".json");
            Assert.AreEqual(string.Join(",", original.Enemies.Select(e => e.SourceId + e.SlotIndex)), string.Join(",", read.Enemies.Select(e => e.SourceId + e.SlotIndex)));
        }

        /// <summary>전투 화면에서 펫 셋을 보이는 판은 기사와 펫 셋을 조립한 것이고 적은 원래 판의 적이다.</summary>
        [TestCase("pet-five-battle.json", "skill-battle.json", 5)]
        [TestCase("pet-boss-battle.json", "boss-battle.json", 3)]
        public void ScreenPetBattles_AreTheAssembledPartyWithThreePets(string battle, string enemiesFrom, int enemies)
        {
            var read = BattleDataFile.Battle(battle);
            var party = PartyAssembler.Assemble(KnightLoadout(Pet("pet_freya"), Pet("pet_moss"), Pet("pet_pebble")));

            Assert.AreEqual(Describe(party.Player), Describe(read.Player));
            Assert.AreEqual(3, read.Companions.Count);
            Assert.AreEqual(enemies, read.Enemies.Count);
            Assert.AreEqual(string.Join(",", BattleDataFile.Battle(enemiesFrom).Enemies.Select(e => e.SourceId + e.SlotIndex + e.UnitType)),
                string.Join(",", read.Enemies.Select(e => e.SourceId + e.SlotIndex + e.UnitType)));
        }

        [Test]
        public void Reader_ReadsTheKnightAndThreePets()
        {
            Assert.AreEqual("기사 Rare skill_smash 2 knight_m", string.Join(" ", Knight.Name, Knight.Grade, Knight.Skills.Single().Id, Knight.InitialEnergy, Knight.SpriteKey));
            CollectionAssert.AreEqual(new[] { "pet_freya 프레이야 2 imp", "pet_moss 모스 3 angel", "pet_pebble 페블 3 tiny_slug" },
                BattleDataFile.Pets.Values.Select(pet => string.Join(" ", pet.Id, pet.Name, pet.Period, pet.SpriteKey)));
        }

        private static BattleDataReader Reader() =>
            new BattleDataReader(BattleDataFile.Bytes("skills.json"), BattleDataFile.Bytes("statuses.json"), BattleDataFile.Bytes("battle-config.json"));

        [TestCase("\"grade\": \"Rare\"", "\"grade\": \"Epic\"", "a Epic character has 2 skills, not 1")]
        [TestCase("\"skillIds\": [\"skill_smash\"]", "\"skillIds\": [\"nope\"]", "character char_knight: unknown skill: nope")]
        [TestCase("\"initialEnergy\": 2", "\"initialEnergy\": 2, \"level\": 1", "characters has an unknown field: level")]
        [TestCase("\"growthPerLevel\": { \"hp\": 100", "\"growthPerLevel\": { \"spd\": 1, \"hp\": 100", "Spd does not grow with the level")]
        [TestCase("\"growthPerLevel\": { \"hp\": 100", "\"growthPerLevel\": { \"hq\": 1, \"hp\": 100", "growthPerLevel has an unknown stat: hq")]
        [TestCase("\"hp\": 1000, ", "", "hp is missing")]
        public void Reader_RejectsBadCharacters(string from, string to, string word)
        {
            var text = Encoding.UTF8.GetString(BattleDataFile.Bytes("characters.json"));
            var changed = text.Replace(from, to);
            Assert.AreNotEqual(text, changed, "characters.json changed, fix this test");
            StringAssert.Contains(word, Assert.Catch<ArgumentException>(() => Reader().Characters(Encoding.UTF8.GetBytes(changed))).Message);
        }

        [TestCase("\"battleSkillId\": \"pet_freya_battle\"", "\"battleSkillId\": \"skill_smash\"", "the trigger of skill_smash must be OnEveryNRounds")]
        [TestCase("\"battleSkillId\": \"pet_freya_battle\"", "\"battleSkillId\": \"nope\"", "pet pet_freya: unknown skill: nope")]
        [TestCase("\"baseValue\": 20,", "\"base\": 20,", "modifiers has an unknown field: base")]
        [TestCase("\"id\": \"pet_moss\"", "\"id\": \"pet_freya\"", "pet pet_freya is defined twice")]
        [TestCase("{ \"stat\": \"Atk\", \"kind\": \"Flat\"", "{ \"stat\": \"CritRate\", \"kind\": \"Percent\"", "modifier kind of CritRate must be Flat")]
        public void Reader_RejectsBadPets(string from, string to, string word)
        {
            var text = Encoding.UTF8.GetString(BattleDataFile.Bytes("pets.json"));
            var changed = text.Replace(from, to);
            Assert.AreNotEqual(text, changed, "pets.json changed, fix this test");
            StringAssert.Contains(word, Assert.Catch<ArgumentException>(() => Reader().Pets(Encoding.UTF8.GetBytes(changed))).Message);
        }
    }
}
