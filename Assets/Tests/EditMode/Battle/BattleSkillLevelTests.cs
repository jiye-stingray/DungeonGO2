using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using DungeonGO2.Battle;
using DungeonGO2.Battle.Data;
using NUnit.Framework;
using static DungeonGO2.Tests.EditMode.Battle.BattleTestKit;

namespace DungeonGO2.Tests.EditMode.Battle
{
    /// <summary>레벨표와 그 레벨로 싸우기, 효과마다 적는 레벨 값, 전투 시작 HP.</summary>
    public class BattleSkillLevelTests
    {
        private static Dictionary<int, SkillLevel> Table(params (int Level, SkillLevel Row)[] rows) => rows.ToDictionary(row => row.Level, row => row.Row);

        private static Dictionary<int, EffectLevel> At(int index, EffectLevel level) => new Dictionary<int, EffectLevel> { { index, level } };

        /// <summary>피해 100 과 독 1스택 30%.</summary>
        private static SkillDef Sting(Dictionary<int, SkillLevel> levels) =>
            new SkillDef("sting", SkillTrigger.OnSelect, TargetType.SingleEnemy, new EffectDef[] { new DamageEffect(100), new ApplyStatusEffect(Poison, 30) }, 1, levels: levels);

        /// <summary>효과를 "종류 값" 으로.</summary>
        internal static string Values(SkillDef def)
        {
            return string.Join(" | ", def.Effects.Select(effect =>
            {
                switch (effect)
                {
                    case DamageEffect damage: return "Damage " + damage.CoefPercent + "x" + damage.Hits;
                    case ApplyStatusEffect status: return "Status " + status.Chance + "%" + status.Grant.Stacks;
                    case HealEffect heal: return "Heal " + (heal.CoefPercent?.ToString() ?? heal.MaxHpPercent + "hp");
                    case ShieldEffect shield: return "Shield " + (shield.CoefPercent?.ToString() ?? shield.MaxHpPercent + "hp");
                    case EnergyEffect energy: return "Energy " + energy.Amount;
                    default: return effect.Type.ToString();
                }
            })) + " chance " + def.Chance;
        }

        [Test]
        public void Levels_StackUpFromOne()
        {
            var sting = Sting(Table(
                (2, new SkillLevel(coefPercent: 120, effects: At(1, new EffectLevel(chance: 40)))),
                (3, new SkillLevel(effects: At(1, new EffectLevel(stacks: 2)))),
                (4, new SkillLevel(coefPercent: 150))));

            Assert.AreEqual("Damage 100x1 | Status 30%1 chance 100", Values(sting.AtLevel(1)));
            Assert.AreEqual("Damage 120x1 | Status 40%1 chance 100", Values(sting.AtLevel(2)));
            Assert.AreEqual("Damage 120x1 | Status 40%2 chance 100", Values(sting.AtLevel(3)));
            Assert.AreEqual("Damage 150x1 | Status 40%2 chance 100", Values(sting.AtLevel(4)));
            Assert.AreEqual("1 2 3 4", string.Join(" ", new[] { 1, 2, 3, 4 }.Select(level => sting.AtLevel(level).Level)));
            Assert.AreSame(sting, sting.AtLevel(1));
            Assert.AreSame(sting.AtLevel(3), sting.AtLevel(2).AtLevel(3));
        }

        [Test]
        public void Leveled_KeepsEverythingElse()
        {
            var sting = Sting(Table((2, new SkillLevel(coefPercent: 120))));
            var two = sting.AtLevel(2);

            Assert.AreEqual("sting OnSelect SingleEnemy 1", string.Join(" ", two.Id, two.Trigger, two.TargetType, two.Cost));
            Assert.AreSame(sting.Effects[1], two.Effects[1]);
            Assert.AreSame(sting.Levels, two.Levels);
        }

        /// <summary>StatMod 는 레벨로 바꿀 값이 없어 빠진다.</summary>
        [Test]
        public void EveryEffectKindWithALevelValue_CanBeLeveled()
        {
            var passive = new SkillDef("p", SkillTrigger.OnKill, TargetType.Self,
                new EffectDef[] { new HealEffect(maxHpPercent: 5), new ShieldEffect(coefPercent: 50), new EnergyEffect(1), new StatModEffect(new StatChange(StatType.Atk, ModifierKind.Flat, 1)) },
                chance: 30, levels: Table((2, new SkillLevel(chance: 60, effects: new Dictionary<int, EffectLevel>
                {
                    { 0, new EffectLevel(maxHpPercent: 8) }, { 1, new EffectLevel(coefPercent: 70) }, { 2, new EffectLevel(energyAmount: 2) }
                }))));

            Assert.AreEqual("Heal 8hp | Shield 70 | Energy 2 | StatMod chance 60", Values(passive.AtLevel(2)));
            var hits = new SkillDef("h", SkillTrigger.OnSelect, TargetType.SingleEnemy, new[] { new DamageEffect(50, 2) }, 1,
                levels: Table((2, new SkillLevel(effects: At(0, new EffectLevel(hits: 3))))));
            Assert.AreEqual("Damage 50x3 chance 100", Values(hits.AtLevel(2)));
        }

        private static TestCaseData Wrong(string word, Func<SkillDef> create) => new TestCaseData(word, create).SetName("WrongLevel_Throws(" + word + ")");

        private static IEnumerable<TestCaseData> WrongLevels()
        {
            var twoHits = new EffectDef[] { new DamageEffect(100), new DamageEffect(50) };
            yield return Wrong("levelTable 2: 2 effects have coefPercent, write it in effects",
                () => new SkillDef("s", SkillTrigger.OnSelect, TargetType.SingleEnemy, twoHits, 1, levels: Table((2, new SkillLevel(coefPercent: 120)))));
            yield return Wrong("levelTable 2: no effect has coefPercent",
                () => new SkillDef("s", SkillTrigger.OnKill, TargetType.Self, new[] { new EnergyEffect(1) }, levels: Table((2, new SkillLevel(coefPercent: 120)))));
            yield return Wrong("levelTable 2: effects[1] is ApplyStatus and has no coefPercent",
                () => Sting(Table((2, new SkillLevel(effects: At(1, new EffectLevel(coefPercent: 5)))))));
            yield return Wrong("levelTable 2: effects[0] is Damage and has no stacks",
                () => Sting(Table((2, new SkillLevel(effects: At(0, new EffectLevel(stacks: 2)))))));
            yield return Wrong("levelTable 3: the skill has no effects[2]",
                () => Sting(Table((3, new SkillLevel(effects: At(2, new EffectLevel(chance: 5)))))));
            yield return Wrong("levelTable 2: effects[1] is null", () => Sting(Table((2, new SkillLevel(effects: At(1, null))))));
            yield return Wrong("levelTable 2: coefPercent of effects[0] is written twice",
                () => Sting(Table((2, new SkillLevel(coefPercent: 120, effects: At(0, new EffectLevel(coefPercent: 130)))))));
            yield return Wrong("levelTable 2: stacks of status_poison must be between 1 and 5",
                () => Sting(Table((2, new SkillLevel(effects: At(1, new EffectLevel(stacks: 6)))))));
            yield return Wrong("levelTable 2: chance must be between 0 and 100",
                () => Sting(Table((2, new SkillLevel(effects: At(1, new EffectLevel(chance: 101)))))));
            yield return Wrong("levelTable 2: chance of an active skill must be 100", () => Sting(Table((2, new SkillLevel(chance: 50)))));
            yield return Wrong("levelTable 2: hits must be 1 or more", () => Sting(Table((2, new SkillLevel(effects: At(0, new EffectLevel(hits: 0)))))));
            yield return Wrong("levelTable 2: energyAmount cannot be 0",
                () => new SkillDef("s", SkillTrigger.OnKill, TargetType.Self, new[] { new EnergyEffect(1) }, levels: Table((2, new SkillLevel(effects: At(0, new EffectLevel(energyAmount: 0)))))));
            yield return Wrong("levelTable 1 has another chance than effects[1]", () => Sting(Table((1, new SkillLevel(effects: At(1, new EffectLevel(chance: 40)))))));
            yield return Wrong("levelTable 1 has another coefPercent than effects[0]", () => Sting(Table((1, new SkillLevel(coefPercent: 120)))));
            yield return Wrong("levelTable 2: bonusPercent needs conditionalDamage", () => Sting(Table((2, new SkillLevel(bonusPercent: 60)))));
            yield return Wrong("levelTable 1 has another bonusPercent than conditionalDamage", () => new SkillDef("s", SkillTrigger.Always, TargetType.Self, new EffectDef[0],
                conditionalDamage: new ConditionalDamage(Poison, 1, DamageKind.Skill, 50), levels: Table((1, new SkillLevel(bonusPercent: 60)))));
            yield return Wrong("skill sting has no level 3", () => Sting(Table((2, new SkillLevel(coefPercent: 120)))).AtLevel(3));
            yield return Wrong("skill sting has no level 0", () => Sting(null).AtLevel(0));
        }

        [TestCaseSource(nameof(WrongLevels))]
        public void WrongLevel_Throws(string word, Func<SkillDef> create)
        {
            StringAssert.Contains(word, Assert.Throws<ArgumentException>(() => create()).Message);
        }

        [Test]
        public void LevelOne_MayRepeatTheBaseValuesPerEffect()
        {
            var sting = Sting(Table((1, new SkillLevel(effects: new Dictionary<int, EffectLevel> { { 0, new EffectLevel(coefPercent: 100, hits: 1) }, { 1, new EffectLevel(chance: 30, stacks: 1) } }))));

            Assert.AreEqual("Damage 100x1 | Status 30%1 chance 100", Values(sting));
        }

        // 전투에서

        [Test]
        public void Battle_UsesTheGivenLevel()
        {
            var hit = new SkillDef("hit", SkillTrigger.OnSelect, TargetType.SingleEnemy, new[] { new DamageEffect(100) }, 1,
                levels: Table((2, new SkillLevel(coefPercent: 300))));
            var player = Player(atk: 100, energy: new EnergySetup(3, 1, 0, 0));
            player.Skills = new List<SkillSetup> { new SkillSetup(hit, SkillSource.Run, 2) };
            var kit = UseFirstSkill(Setup(player, Enemy(0)));

            var skill = kit.Unit(0).Skills[0];
            Assert.AreEqual("2 300", skill.Level + " " + ((DamageEffect)skill.Def.Effects[0]).CoefPercent);
            Assert.AreEqual(700, kit.Unit(1).CurrentHp);
        }

        [Test]
        public void PetSkill_KeepsTheLevelOfItsDefinition()
        {
            var bite = new SkillDef("bite", SkillTrigger.OnEveryNRounds, TargetType.SingleEnemy, new[] { new DamageEffect(100) }, triggerParam: 1,
                levels: Table((2, new SkillLevel(coefPercent: 300))));
            var setup = Setup(Player(atk: 100), Enemy(0, hp: 100000));
            setup.Companions.Add(new CompanionSetup { Slot = 0, PetId = "pet", Skills = { bite.AtLevel(2) } });
            var battle = new BattleSimulation(setup, new TemporaryBattleRules());

            Assert.AreEqual(2, battle.State.Units[0].Skills.Single().Level);
        }

        [Test]
        public void Data_ReadsALevelPerUnitSkill_AndLevelRowsPerEffect()
        {
            var bash = BattleDataFile.Skills["skill_shield_bash"];
            Assert.AreEqual("Damage 144x1 | Status 60%1 chance 100", Values(bash.AtLevel(2)));
            Assert.AreEqual("Energy 2 chance 100", Values(BattleDataFile.Skills["passive_kill_energy"].AtLevel(2)));

            var json = Encoding.UTF8.GetString(BattleDataFile.Bytes("skill-battle.json")).Replace("\"id\": \"skill_cleave\", \"source\": \"Run\"", "\"id\": \"skill_cleave\", \"source\": \"Run\", \"level\": 2");
            Assert.AreNotEqual(Encoding.UTF8.GetString(BattleDataFile.Bytes("skill-battle.json")), json, "the battle file changed, fix this test");
            var reader = new BattleDataReader(BattleDataFile.Bytes("skills.json"), BattleDataFile.Bytes("statuses.json"), BattleDataFile.Bytes("battle-config.json"));
            var cleave = reader.Battle(Encoding.UTF8.GetBytes(json), 1).Player.Skills.Single(skill => skill.Def.Id == "skill_cleave").Def;
            Assert.AreEqual("2 Damage 120x1 chance 100", cleave.Level + " " + Values(cleave));
        }

        [Test]
        public void Setup_WithoutALevel_KeepsTheLevelOfTheGivenDefinition()
        {
            var cleave = BattleDataFile.Skills["skill_cleave"];
            Assert.AreEqual(2, new SkillSetup(cleave.AtLevel(2), SkillSource.Run).Def.Level);
            Assert.AreEqual(1, new SkillSetup(cleave, SkillSource.Run).Def.Level);
            Assert.AreEqual(1, new SkillSetup(cleave.AtLevel(2), SkillSource.Run, 1).Def.Level);
        }

        [TestCase("\"startHp\": 400, \"startHp\": 500, ", "player has startHp twice")]
        [TestCase("\"startHP\": 400, ", "player has an unknown field: startHP")]
        [TestCase("\"immuneCategories\": \"Dot\", ", "immuneCategories must be a list")]
        [TestCase("\"immuneCategories\": [ { \"foo\": \"Dot\" } ], ", "immuneCategories must have texts")]

        public void Reader_RejectsWhatTheToolRejectsInTheBattleFile(string field, string word)
        {
            var battle = Encoding.UTF8.GetString(BattleDataFile.Bytes("skill-battle.json"));
            var changed = battle.Replace("\"sourceId\": \"player\",", "\"sourceId\": \"player\", " + field);
            Assert.AreNotEqual(battle, changed, "the battle file changed, fix this test");
            var reader = new BattleDataReader(BattleDataFile.Bytes("skills.json"), BattleDataFile.Bytes("statuses.json"), BattleDataFile.Bytes("battle-config.json"));
            StringAssert.Contains(word, Assert.Catch<ArgumentException>(() => reader.Battle(Encoding.UTF8.GetBytes(changed), 1)).Message);
        }

        [Test]
        public void Reader_ReadsEscapedFieldNamesLikeTheCli()
        {
            var battle = Encoding.UTF8.GetString(BattleDataFile.Bytes("skill-battle.json"));
            var changed = battle.Replace("\"sourceId\": \"player\",", "\"sourceId\": \"player\", \"start\\u0048p\": 123,")
                .Replace("\"id\": \"skill_cleave\", \"source\": \"Run\"", "\"id\": \"skill_cleave\", \"source\": \"Run\", \"l\\u0065vel\": 2");
            var reader = new BattleDataReader(BattleDataFile.Bytes("skills.json"), BattleDataFile.Bytes("statuses.json"), BattleDataFile.Bytes("battle-config.json"));

            var player = reader.Battle(Encoding.UTF8.GetBytes(changed), 1).Player;

            Assert.AreEqual(123, player.StartHp);
            Assert.AreEqual(2, player.Skills.Single(skill => skill.Def.Id == "skill_cleave").Def.Level);
        }

        [Test]
        public void Reader_RejectsModifiersThatAreNotAList()
        {
            var battle = Encoding.UTF8.GetString(BattleDataFile.Bytes("skill-battle.json"));
            var changed = new System.Text.RegularExpressions.Regex("\"modifiers\": \\[[^\\]]*\\]").Replace(battle, "\"modifiers\": 3", 1);
            Assert.AreNotEqual(battle, changed, "the battle file changed, fix this test");
            var reader = new BattleDataReader(BattleDataFile.Bytes("skills.json"), BattleDataFile.Bytes("statuses.json"), BattleDataFile.Bytes("battle-config.json"));
            StringAssert.Contains("modifiers must be a list", Assert.Catch<ArgumentException>(() => reader.Battle(Encoding.UTF8.GetBytes(changed), 1)).Message);
        }

        [Test]
        public void Reader_RejectsANullSkillList()
        {
            var battle = Encoding.UTF8.GetString(BattleDataFile.Bytes("skill-battle.json"));
            var changed = new System.Text.RegularExpressions.Regex("\"skills\": \\[[^\\]]*\\]").Replace(battle, "\"skills\": null", 1);
            Assert.AreNotEqual(battle, changed, "the battle file changed, fix this test");
            var reader = new BattleDataReader(BattleDataFile.Bytes("skills.json"), BattleDataFile.Bytes("statuses.json"), BattleDataFile.Bytes("battle-config.json"));
            StringAssert.Contains("skills cannot be null", Assert.Catch<ArgumentException>(() => reader.Battle(Encoding.UTF8.GetBytes(changed), 1)).Message);
        }

        [TestCase("\"level\": 2, \"level\": 1", "skills has level twice")]
        [TestCase("\"lvl\": 2", "skills has an unknown field: lvl")]
        public void Reader_RejectsWhatTheToolRejectsInOwnedSkills(string field, string word)
        {
            var battle = Encoding.UTF8.GetString(BattleDataFile.Bytes("skill-battle.json"));
            var changed = battle.Replace("\"id\": \"skill_cleave\", \"source\": \"Run\"", "\"id\": \"skill_cleave\", \"source\": \"Run\", " + field);
            Assert.AreNotEqual(battle, changed, "the battle file changed, fix this test");
            var reader = new BattleDataReader(BattleDataFile.Bytes("skills.json"), BattleDataFile.Bytes("statuses.json"), BattleDataFile.Bytes("battle-config.json"));
            StringAssert.Contains(word, Assert.Catch<ArgumentException>(() => reader.Battle(Encoding.UTF8.GetBytes(changed), 1)).Message);
        }

        [Test]
        public void ExistingSkills_AreUnchangedAtLevelOne()
        {
            foreach (var skill in BattleDataFile.Skills.Values)
            {
                Assert.AreSame(skill, skill.AtLevel(1), skill.Id);
                Assert.AreEqual(1, skill.Level, skill.Id);
            }
        }

        private static SkillDef ReadSkill(string skillJson)
        {
            var reader = new BattleDataReader(Encoding.UTF8.GetBytes("[" + skillJson + "]"), BattleDataFile.Bytes("statuses.json"), BattleDataFile.Bytes("battle-config.json"));
            return reader.Skills.Single();
        }

        private const string Hit = "\"id\": \"hit\", \"name\": \"h\", \"trigger\": \"OnSelect\", \"cost\": 1, \"targetType\": \"SingleEnemy\", \"effects\": [ { \"type\": \"Damage\", \"coefPercent\": 100 } ]";

        [TestCase("{" + Hit + ", \"levelTable\": { \"2\": null } }", "levelTable has a level below 1 or a null value")]
        [TestCase("{" + Hit + ", \"levelTable\": { \"2\": { \"effects\": { \"0\": null } } } }", "levelTable 2: effects[0] is null")]
        [TestCase("{ \"id\": \"p\", \"name\": \"p\", \"trigger\": \"OnAttack\", \"triggerAction\": \"BasicAttack,Skill\", \"cost\": 0, \"targetType\": \"ActionTarget\", \"effects\": [ { \"type\": \"Damage\", \"coefPercent\": 100 } ] }",
            "triggerAction is not a ActionType: BasicAttack,Skill")]
        [TestCase("{ \"id\": \"p\", \"name\": \"p\", \"trigger\": \"Always\", \"cost\": 0, \"targetType\": \"Self\", \"effects\": [], \"conditionalDamage\": { \"statusId\": \"status_poison\", \"minStacks\": 1, \"damageKind\": \"0\", \"bonusPercent\": 10 } }",
            "damageKind is not a DamageKind: 0")]
        [TestCase("{" + Hit + ", \"levelTable\": { \"2\": 42 } }", "levelTable must have objects")]
        [TestCase("{" + Hit + ", \"levelTable\": { \"2\": { \"effects\": { \"0\": 145 } } } }", "levelTable effects must have objects")]
        [TestCase("{" + Hit + ", \"levelTable\": { \"2\": { \"coefPercent\": \"120\" } } }", "coefPercent must be a number")]
        [TestCase("{" + Hit + ", \"levelTable\": { \"2\": { \"effects\": 42 } } }", "effects must be an object")]
        [TestCase("{" + Hit + ", \"levelTable\": { \"2\": { \"coefPercnet\": 120 } } }", "levelTable has an unknown field: coefPercnet")]
        [TestCase("{" + Hit + ", \"levelTable\": { \"2\": { \"effects\": { \"0\": { \"stack\": 2 } } } } }", "levelTable effects has an unknown field: stack")]
        [TestCase("{" + Hit + ", \"levelTable\": { \"2\": { \"effects\": { \"bad\": { \"coefPercent\": 120 } } } } }", "levelTable effects key must be a number: bad")]
        [TestCase("{" + Hit + ", \"levelTable\": { \"two\": { \"coefPercent\": 120 } } }", "levelTable key must be a number: two")]
        [TestCase("{" + Hit + ", \"levelTable\": [ { \"coefPercent\": 120 } ] }", "levelTable must be an object")]
        [TestCase("{" + Hit + ", \"levelTable\": { \"1\": { \"coefPercent\": 100, \"coefPercent\": 100 } } }", "levelTable has coefPercent twice")]
        [TestCase("{" + Hit + ", \"cooldown\": 1 }", "skills has an unknown field: cooldown")]
        [TestCase("{ \"id\": \"hit\", \"name\": \"h\", \"trigger\": \"OnSelect\", \"cost\": 1, \"targetType\": \"SingleEnemy\", \"effects\": { \"type\": \"Damage\", \"coefPercent\": 100 } }",
            "effects must be a list")]
        [TestCase("{ \"id\": \"hit\", \"name\": \"h\", \"trigger\": \"OnSelect\", \"cost\": 1, \"targetType\": \"SingleEnemy\", \"effects\": [ { \"type\": \"Damage\", \"coef\": 100 } ] }",
            "effects has an unknown field: coef")]
        [TestCase("{ \"id\": \"p\", \"name\": \"p\", \"trigger\": \"OnAttack\", \"triggerAction\": [ \"BasicAttack\" ], \"cost\": 0, \"targetType\": \"ActionTarget\", \"effects\": [ { \"type\": \"Damage\", \"coefPercent\": 100 } ] }",
            "triggerAction must be a text")]
        [TestCase("{ \"id\": 5, \"name\": \"h\", \"trigger\": \"OnSelect\", \"cost\": 1, \"targetType\": \"SingleEnemy\", \"effects\": [ { \"type\": \"Damage\", \"coefPercent\": 100 } ] }",
            "id must be a text")]
        [TestCase("{ \"id\": \"p\", \"name\": \"p\", \"trigger\": \"Always\", \"cost\": 0, \"targetType\": \"Self\", \"effects\": [], \"conditionalDamage\": { \"statusId\": \"status_poison\", \"minStack\": 1, \"damageKind\": \"Skill\", \"bonusPercent\": 10 } }",
            "conditionalDamage has an unknown field: minStack")]
        [TestCase("{ \"id\": \"hit\", \"name\": \"h\", \"kind\": \"Active\", \"trigger\": \"OnSelect\", \"cost\": 1, \"targetType\": \"SingleEnemy\", \"effects\": [ { \"type\": \"Damage\", \"coefPercent\": 100 } ], \"cooldownTurns\": 1 }", "cooldownTurns is not supported")]
        [TestCase("{ \"id\": \"hit\", \"name\": \"h\", \"kind\": \"Active\", \"trigger\": \"OnSelect\", \"cost\": 1, \"targetType\": \"SingleEnemy\", \"effects\": [ { \"type\": \"Heal\", \"coefPercent\": 100, \"hits\": 2 } ] }", "Heal does not use hits")]
        [TestCase("{ \"id\": \"hit\", \"name\": \"h\", \"kind\": \"Active\", \"trigger\": \"OnSelect\", \"cost\": 1, \"targetType\": \"SingleEnemy\", \"effects\": [ { \"type\": \"Damage\", \"coefPercent\": 100, \"damageOptions\": { \"unavoidable\": \"true\" } } ] }", "unavoidable must be true or false")]
        [TestCase("{ \"id\": \"hit\", \"name\": \"h\", \"kind\": \"Active\", \"trigger\": \"OnSelect\", \"cost\": 1, \"targetType\": \"SingleEnemy\", \"effects\": [ { \"type\": \"Damage\", \"coefPercent\": 100, \"damageOptions\": { \"unavoidable\": true, \"pierce\": true } } ] }", "damageOptions has an unknown field: pierce")]
        [TestCase("{ \"id\": \"hit\", \"name\": \"h\", \"kind\": \"Active\", \"trigger\": \"OnSelect\", \"cost\": 1, \"targetType\": \"SingleEnemy\", \"effects\": null }", "effects is null")]
        [TestCase("{ \"id\": \"hit\", \"name\": \"h\", \"kind\": \"Passive\", \"trigger\": \"OnSelect\", \"cost\": 1, \"targetType\": \"SingleEnemy\", \"effects\": [ { \"type\": \"Damage\", \"coefPercent\": 100 } ] }",
            "kind of OnSelect must be Active")]
        [TestCase("{ \"id\": \"p\", \"name\": \"p\", \"kind\": \"Passive\", \"trigger\": \"Always\", \"cost\": 0, \"targetType\": \"Self\", \"conditionalDamage\": { \"statusId\": \"status_poison\", \"minStacks\": 1, \"damageKind\": \"Skill\", \"bonusPercent\": 10 } }",
            "effects is null")]
        [TestCase("{ \"id\": \"hit\", \"name\": \"h\", \"kind\": \"Active\", \"trigger\": \"OnSelect\", \"cost\": 1, \"targetType\": \"SingleEnemy\", \"effects\": [ { \"type\": \"Damage\", \"coefPercent\": 100 } ], \"cooldownTurns\": null }", "cooldownTurns cannot be null")]
        [TestCase("{ \"id\": \"hit\", \"name\": \"h\", \"kind\": \"Active\", \"trigger\": \"OnSelect\", \"cost\": 1, \"targetType\": \"SingleEnemy\", \"effects\": [ { \"type\": \"Damage\", \"coefPercent\": 100, \"damageOptions\": { \"unavoidable\": null } } ] }", "unavoidable cannot be null")]
        [TestCase("{ \"id\": \"hit\", \"name\": \"h\", \"kind\": \"Active\", \"trigger\": \"OnSelect\", \"cost\": 1, \"targetType\": \"SingleEnemy\", \"effects\": [ { \"type\": \"Damage\", \"coefPercent\": 100 } ], \"levelTable\": { \"2\": { \"co\\u0065fPercent\": -2 } } }", "coefPercent")]
        [TestCase("{ \"id\": \"hit\", \"name\": \"h\", \"kind\": \"Active\", \"trigger\": \"OnSelect\", \"cost\": 1, \"targetType\": \"SingleEnemy\", \"effects\": [ { \"type\": \"StatMod\" } ] }", "statModifier is missing")]
        [TestCase("{ \"id\": \"hit\", \"name\": \"h\", \"kind\": \"Active\", \"trigger\": \"OnSelect\", \"cost\": 1, \"targetType\": \"SingleEnemy\", \"effects\": [ { \"type\": \"ApplyStatus\", \"statusId\": \"status_nope\" } ] }", "statusId is unknown: status_nope")]
        [TestCase("{ \"id\": \"hit\", \"name\": \"h\", \"kind\": \"Active\", \"trigger\": \"OnSelect\", \"cost\": 1, \"targetType\": \"SingleEnemy\", \"effects\": [ { \"type\": \"Damage\", \"coefPercent\": 100 } ], \"levelTable\": { \"2\": { \"__type\": \"bad\", \"coefPercent\": 120 } } }", "levelTable has an unknown field: __type")]
        [TestCase("{ \"__type\": \"bad\", \"id\": \"hit\", \"name\": \"h\", \"kind\": \"Active\", \"trigger\": \"OnSelect\", \"cost\": 1, \"targetType\": \"SingleEnemy\", \"effects\": [ { \"type\": \"Damage\", \"coefPercent\": 100 } ] }",
            "skills has an unknown field: __type")]
        [TestCase("{ \"id\": \"hit\", \"name\": \"h\", \"kind\": \"Active\", \"trigger\": \"OnSelect\", \"cost\": 1, \"targetType\": \"SingleEnemy\", \"effects\": [ { \"type\": \"Damage\", \"coefPercent\": 100 } ], \"levelTable\": { \"__type\": \"bad\", \"2\": { \"coefPercent\": 120 } } }", "levelTable has an unknown field: __type")]
        [TestCase("{ \"id\": \"hit\", \"name\": \"h\", \"kind\": \"Active\", \"trigger\": \"OnSelect\", \"cost\": 1, \"targetType\": \"SingleEnemy\", \"effects\": [ { \"type\": \"Damage\", \"coefPercent\": 100 } ], \"levelTable\": { \"2\": { \"effects\": { \"__type\": \"bad\", \"0\": { \"coefPercent\": 120 } } } } }", "effects has an unknown field: __type")]
        public void Reader_RejectsWhatTheToolRejects(string json, string word)
        {
            StringAssert.Contains(word, Assert.Throws<ArgumentException>(() => ReadSkill(json)).Message);
        }

        [Test]
        public void TextLog_ShowsLevelAndStartHpOnlyWhenNotTheDefault()
        {
            var hit = new SkillDef("hit", SkillTrigger.OnSelect, TargetType.SingleEnemy, new[] { new DamageEffect(100) }, 1, levels: Table((2, new SkillLevel(coefPercent: 300))));
            var player = Player(hp: 1000, energy: new EnergySetup(3, 1, 0, 0));
            player.Skills = new List<SkillSetup> { new SkillSetup(hit, SkillSource.Run, 2), new SkillSetup(hit, SkillSource.Run) };
            player.StartHp = 400;
            var lines = BattleLogText.Write(new BattleSimulation(Setup(player, Enemy(0)), new TemporaryBattleRules()).State).Split('\n');

            StringAssert.EndsWith(" startHp=400", lines.Single(line => line.StartsWith("unit 0 ")));
            Assert.AreEqual(new[] { "skill 0 0:hit source=Run slot=0 level=2", "skill 0 1:hit source=Run slot=1" }, lines.Where(line => line.StartsWith("skill 0 ")).ToArray());
            Assert.IsFalse(lines.Single(line => line.StartsWith("unit 1 ")).Contains("startHp"));
        }

        // 시작 HP

        [Test]
        public void StartHp_IsTheHpAtTheStart()
        {
            var player = Player(hp: 1000);
            player.StartHp = 350;
            var battle = new BattleSimulation(Setup(player, Enemy(0)), new TemporaryBattleRules());

            Assert.AreEqual("350 1000", battle.State.Units[0].CurrentHp + " " + battle.State.Units[0].MaxHp);
        }

        [Test]
        public void StartHp_MayReachTheMaxHpWithModifiers()
        {
            var player = Player(hp: 1000);
            player.Modifiers.Add(new StatModifier(StatType.Hp, ModifierKind.Flat, 200, new StatSource(StatSourceKind.Pet, 0)));
            player.StartHp = 1200;

            Assert.AreEqual(1200, new BattleSimulation(Setup(player, Enemy(0)), new TemporaryBattleRules()).State.Units[0].CurrentHp);
        }

        [TestCase(0, "startHp must be between 1 and the max HP 1000")]
        [TestCase(1001, "startHp must be between 1 and the max HP 1000")]
        public void StartHp_OutOfRange_Throws(int hp, string word)
        {
            var player = Player(hp: 1000);
            player.StartHp = hp;
            StringAssert.Contains(word, Assert.Throws<ArgumentException>(() => new BattleSimulation(Setup(player, Enemy(0)), new TemporaryBattleRules())).Message);
        }

        [Test]
        public void StartHp_IsOnlyForThePlayer()
        {
            var enemy = Enemy(0);
            enemy.StartHp = 10;
            StringAssert.Contains("startHp is only for the player", Assert.Throws<ArgumentException>(() => new BattleSimulation(Setup(Player(), enemy), new TemporaryBattleRules())).Message);
        }

        [Test]
        public void StartHp_IsRead()
        {
            var json = Encoding.UTF8.GetString(BattleDataFile.Bytes("sample-battle.json"));
            var changed = json.Replace("\"sourceId\": \"player\",", "\"sourceId\": \"player\", \"startHp\": 123,");
            Assert.AreNotEqual(json, changed, "the battle file changed, fix this test");
            var reader = new BattleDataReader(BattleDataFile.Bytes("skills.json"), BattleDataFile.Bytes("statuses.json"), BattleDataFile.Bytes("battle-config.json"));

            Assert.AreEqual(123, reader.Battle(Encoding.UTF8.GetBytes(changed), 1).Player.StartHp);
            var text = json.Replace("\"sourceId\": \"player\",", "\"sourceId\": \"player\", \"startHp\": \"123\",");
            StringAssert.Contains("startHp must be a number", Assert.Throws<ArgumentException>(() => reader.Battle(Encoding.UTF8.GetBytes(text), 1)).Message);
            Assert.IsNull(BattleDataFile.Battle("sample-battle.json").Player.StartHp);
        }
    }
}
