using System;
using System.Collections.Generic;
using System.Linq;
using DungeonGO2.Battle;
using NUnit.Framework;
using static DungeonGO2.Tests.EditMode.Battle.BattleTestKit;

namespace DungeonGO2.Tests.EditMode.Battle
{
    public class BattleSkillDefTests
    {
        private static readonly EffectDef Hit = new DamageEffect(100);
        private static readonly EffectDef HealSelf = new HealEffect(100, targetType: TargetType.Self);

        private static SkillDef Def(SkillTrigger trigger = SkillTrigger.OnSelect, TargetType target = TargetType.SingleEnemy, EffectDef effect = null, int? cost = null,
            int? param = null, int chance = 100, int max = 1, string id = "s", IReadOnlyDictionary<int, SkillLevel> levels = null)
        {
            return new SkillDef(id, trigger, target, new[] { effect ?? Hit }, cost ?? (trigger == SkillTrigger.OnSelect ? 1 : 0), param, chance, max, levels: levels);
        }

        private static IReadOnlyDictionary<int, SkillLevel> Levels(int level, SkillLevel values) => new Dictionary<int, SkillLevel> { { level, values } };

        private static TestCaseData Wrong(string word, Action create) => new TestCaseData(word, create).SetName("WrongDefinition_Throws(" + word + ")");

        private static IEnumerable<TestCaseData> WrongDefinitions()
        {
            yield return Wrong("id is empty", () => Def(id: ""));
            yield return Wrong("id is empty or has a space", () => Def(id: "a b"));
            yield return Wrong("id is empty or has a space or a control", () => Def(id: "a\u0001"));
            yield return Wrong("id is empty or has", () => Def(id: "a\u3000b"));
            yield return Wrong("trigger is unknown", () => Def((SkillTrigger)99));
            yield return Wrong("targetType is unknown", () => Def(target: (TargetType)99));
            yield return Wrong("effect targetType is unknown", () => new DamageEffect(100, targetType: (TargetType)99));
            yield return Wrong("cost of an active skill", () => Def(cost: 0));
            yield return Wrong("cost of a passive", () => Def(SkillTrigger.OnKill, cost: 1));
            yield return Wrong("cost of a passive must be 0", () => Def(SkillTrigger.OnKill, cost: -1));
            yield return Wrong("chance of an active skill", () => Def(chance: 99));
            yield return Wrong("maxTriggersPerTurn of an active skill", () => Def(max: 2));
            yield return Wrong("maxTriggersPerTurn of OnHpBelow must be 1", () => Def(SkillTrigger.OnHpBelow, param: 30, max: 2));
            yield return Wrong("maxTriggersPerTurn of OnEveryNRounds must be 1", () => Def(SkillTrigger.OnEveryNRounds, param: 2, max: 2));
            yield return Wrong("maxTriggersPerTurn must be 1", () => Def(SkillTrigger.OnKill, max: 0));
            yield return Wrong("chance must be between 0 and 100", () => Def(SkillTrigger.OnKill, chance: 101));
            yield return Wrong("chance must be between", () => Def(SkillTrigger.OnKill, chance: -1));
            yield return Wrong("triggerParam is required for OnHpBelow", () => Def(SkillTrigger.OnHpBelow));
            yield return Wrong("triggerParam is required for OnEveryNRounds", () => Def(SkillTrigger.OnEveryNRounds));
            yield return Wrong("triggerParam is not allowed for OnKill", () => Def(SkillTrigger.OnKill, param: 1));
            yield return Wrong("triggerParam is not allowed for OnSelect", () => Def(param: 1));
            yield return Wrong("triggerParam must be 1 or more", () => Def(SkillTrigger.OnEveryNRounds, param: 0));
            yield return Wrong("triggerParam must be 1", () => Def(SkillTrigger.OnHpBelow, param: 0));
            yield return Wrong("triggerParam of OnHpBelow must be at most 100", () => Def(SkillTrigger.OnHpBelow, param: 101));
            yield return Wrong("effects is empty", () => new SkillDef("s", SkillTrigger.OnSelect, TargetType.SingleEnemy, new EffectDef[0], 1));
            yield return Wrong("effects is empty or", () => new SkillDef("s", SkillTrigger.OnSelect, TargetType.SingleEnemy, null, 1));
            yield return Wrong("effects is empty or has a null", () => new SkillDef("s", SkillTrigger.OnSelect, TargetType.SingleEnemy, new EffectDef[] { null }, 1));

            yield return Wrong("targetType of Damage cannot be Self", () => Def(target: TargetType.Self));
            yield return Wrong("effects[0]: targetType of Damage cannot be", () => Def(effect: new DamageEffect(100, targetType: TargetType.Self)));
            yield return Wrong("targetType of Heal cannot be SingleEnemy", () => Def(effect: new HealEffect(100)));
            yield return Wrong("targetType of Shield cannot be AllEnemies", () => Def(target: TargetType.AllEnemies, effect: new ShieldEffect(100)));
            yield return Wrong("targetType of Heal cannot be Attacker", () => Def(SkillTrigger.OnHitTaken, TargetType.Attacker, new HealEffect(100)));
            yield return Wrong("targetType Attacker is only for", () => Def(target: TargetType.Attacker, effect: HealSelf));
            yield return Wrong("targetType Attacker is only for OnHitTaken", () => Def(target: TargetType.Attacker));
            yield return Wrong("targetType Attacker is only", () => Def(SkillTrigger.OnKill, effect: new DamageEffect(100, targetType: TargetType.Attacker)));
            yield return Wrong("targetType ActionTarget is only for OnAttack and OnAfterAction", () => Def(SkillTrigger.OnHitTaken, TargetType.ActionTarget));
            yield return Wrong("targetType ActionTarget is only for", () => Def(SkillTrigger.OnKill, TargetType.ActionTarget));
            yield return Wrong("ActionTarget is only", () => Def(target: TargetType.ActionTarget));

            yield return Wrong("levelTable 1 has another coefPercent", () => Def(levels: Levels(1, new SkillLevel(coefPercent: 101))));
            yield return Wrong("levelTable 1: no effect has maxHpPercent", () => Def(levels: Levels(1, new SkillLevel(maxHpPercent: 10))));
            yield return Wrong("levelTable 1 has another chance", () => Def(SkillTrigger.OnKill, chance: 30, levels: Levels(1, new SkillLevel(chance: 31))));
            yield return Wrong("levelTable 1 has another chance than", () => Def(SkillTrigger.OnKill, chance: 30, levels: Levels(1, new SkillLevel(chance: 29))));
            yield return Wrong("levelTable 1 has another maxHpPercent than", () => Def(SkillTrigger.OnKill, TargetType.Self, new HealEffect(maxHpPercent: 1), levels: Levels(1, new SkillLevel(maxHpPercent: Tenths(15)))));
            yield return Wrong("coefPercent must be", () => Def(levels: Levels(2, new SkillLevel(coefPercent: -5))));
            yield return Wrong("maxHpPercent must be greater", () => Def(levels: Levels(2, new SkillLevel(maxHpPercent: 101))));
            yield return Wrong("chance must be between 0", () => Def(levels: Levels(2, new SkillLevel(chance: 900))));
            yield return Wrong("levelTable has a level below 1", () => Def(levels: Levels(0, new SkillLevel())));
            yield return Wrong("levelTable has a level below 1 or a null", () => Def(levels: Levels(2, null)));

            yield return Wrong("coefPercent", () => new DamageEffect(0));
            yield return Wrong("coefPercent ", () => new HealEffect(coefPercent: 10001));
            yield return Wrong("hits must be 1 or more", () => new DamageEffect(100, hits: 0));
            yield return Wrong("damageKind of an effect must be Skill or True", () => new DamageEffect(100, kind: DamageKind.Basic));
            yield return Wrong("damageKind of an effect", () => new DamageEffect(100, kind: DamageKind.Dot));
            yield return Wrong("ignoreDefensePercent", () => new DamageEffect(100, ignoreDefensePercent: 101));
            yield return Wrong("one of coefPercent and maxHpPercent", () => new HealEffect());
            yield return Wrong("one of coefPercent and", () => new ShieldEffect(100, 10));
            yield return Wrong("maxHpPercent must be greater than 0", () => new HealEffect(maxHpPercent: 0));
            yield return Wrong("maxHpPercent must be", () => new ShieldEffect(maxHpPercent: Tenths(1001)));
            yield return Wrong("status is null", () => new ApplyStatusEffect(null));
            yield return Wrong("chance must be", () => new ApplyStatusEffect(Burn, 101));
            yield return Wrong("stacks of status_burn must be between 1 and 1", () => new ApplyStatusEffect(Burn, stacks: 0));
            yield return Wrong("durationTurns must be 1", () => new ApplyStatusEffect(Burn, durationTurns: 0));
            yield return Wrong("maxStacks must be 1", () => new StatModEffect(new StatChange(StatType.Atk, ModifierKind.Flat, 1), 0));
            yield return Wrong("modifier kind of CritRate must be Flat", () => new StatModEffect(new StatChange(StatType.CritRate, ModifierKind.Percent, 1)));
            yield return Wrong("value of statModifier cannot be 0", () => new StatModEffect(new StatChange(StatType.Atk, ModifierKind.Flat, 0)));
            yield return Wrong("skill source is unknown", () => new SkillSetup(Def(), (SkillSource)99));
            yield return Wrong("skills has a null value", () => new SkillSetup(null, SkillSource.Run));
            yield return Wrong("energyAmount cannot be 0", () => new EnergyEffect(0));
        }

        [TestCaseSource(nameof(WrongDefinitions))]
        public void WrongDefinition_Throws(string word, Action create)
        {
            StringAssert.Contains(word.Trim(), Assert.Throws<ArgumentException>(() => create()).Message);
        }

        [Test]
        public void EdgeValues_AreAccepted()
        {
            Assert.AreEqual(1, Def(SkillTrigger.OnHpBelow, param: 1).TriggerParam);
            Assert.AreEqual(100, Def(SkillTrigger.OnHpBelow, param: 100).TriggerParam);
            Assert.AreEqual(1, Def(SkillTrigger.OnEveryNRounds, param: 1).TriggerParam);
            Assert.AreEqual(101, Def(SkillTrigger.OnEveryNRounds, param: 101).TriggerParam);
            Assert.AreEqual(0, Def(SkillTrigger.OnKill, chance: 0).Chance);
            Assert.AreEqual("100", new ShieldEffect(maxHpPercent: 100).MaxHpPercent.ToString());
            Assert.AreEqual(1, Def(SkillTrigger.OnHitTaken, TargetType.Attacker).Effects.Count);
            Assert.AreEqual(1, Def(SkillTrigger.OnAttack, TargetType.ActionTarget).Effects.Count);
            Assert.AreEqual(1, Def(SkillTrigger.OnAfterAction, TargetType.ActionTarget).Effects.Count);
        }

        [Test]
        public void ValuesNotGiven_HaveDefaults()
        {
            var def = new SkillDef("s", SkillTrigger.OnKill, TargetType.SingleEnemy, new[] { Hit });
            var hit = (DamageEffect)Hit;
            var status = new ApplyStatusEffect(Burn);

            Assert.AreEqual("100 1", def.Chance + " " + def.MaxTriggersPerTurn);
            Assert.AreEqual("1 Skill", hit.Hits + " " + hit.Kind);
            Assert.AreEqual("100 1", status.Chance + " " + status.Grant.Stacks);
            Assert.AreEqual(1, new StatModEffect(new StatChange(StatType.Atk, ModifierKind.Flat, 1)).Grant.Status.MaxStacks);
        }

        [Test]
        public void WrongTarget_NamesTheEffect()
        {
            var error = Assert.Throws<ArgumentException>(() => new SkillDef("s", SkillTrigger.OnSelect, TargetType.SingleEnemy, new[] { Hit, new HealEffect(100) }, 1));
            StringAssert.StartsWith("effects[1]: ", error.Message);
        }

        [Test]
        public void Kind_FollowsTheTrigger()
        {
            foreach (SkillTrigger trigger in Enum.GetValues(typeof(SkillTrigger)))
            {
                var needsParam = trigger == SkillTrigger.OnHpBelow || trigger == SkillTrigger.OnEveryNRounds;
                var def = trigger == SkillTrigger.Always
                    ? new SkillDef("s", trigger, TargetType.Self, new EffectDef[0], conditionalDamage: new ConditionalDamage(Burn, 1, DamageKind.Skill, 50))
                    : Def(trigger, param: needsParam ? 2 : (int?)null);

                Assert.AreEqual(trigger == SkillTrigger.OnSelect ? SkillKind.Active : SkillKind.Passive, def.Kind);
            }
        }

        [Test]
        public void LevelOne_UsesTheBaseValues()
        {
            var levels = new Dictionary<int, SkillLevel> { { 1, new SkillLevel(coefPercent: 100) }, { 2, new SkillLevel(coefPercent: 300) } };
            var kit = UseFirstSkill(Setup(Player(atk: 100, energy: new EnergySetup(3, 1, 0, 0), skills: Def(levels: levels)), Enemy(0)));
            levels.Clear();

            var skill = kit.Unit(0).Skills[0];
            Assert.AreEqual(1, skill.Level);
            Assert.AreEqual("300", skill.Def.Levels[2].CoefPercent.ToString());
            Assert.AreEqual(900, kit.Unit(1).CurrentHp);
        }

        [Test]
        public void EffectTypes_IncludeTheOnesThatCannotRunYet()
        {
            CollectionAssert.AreEqual(new[] { "Damage", "Heal", "Shield", "ApplyStatus", "StatMod", "EnergyMod", "ExtraBasicAttack", "Dispel", "Summon" },
                Enum.GetNames(typeof(EffectType)));
        }

        [Test]
        public void Definition_DoesNotFollowTheGivenList()
        {
            var effects = new List<EffectDef> { Hit };
            var def = new SkillDef("s", SkillTrigger.OnSelect, TargetType.SingleEnemy, effects, 1);
            effects.Add(HealSelf);

            Assert.AreEqual(1, def.Effects.Count);
            Assert.IsTrue(def.DealsDamage);
            Assert.IsFalse(def.Heals);
        }

        /// <summary>기획서의 예시 셋. 값은 기획서에서 옮겨 적었다.</summary>
        [Test]
        public void ExampleSkills_AreReadAsWritten()
        {
            var fireball = BattleDataFile.Skills["skill_fireball"];
            Assert.AreEqual("화염구 OnSelect 2 SingleEnemy vfx_fireball", string.Join(" ", fireball.Name, fireball.Trigger, fireball.Cost, fireball.TargetType, fireball.VfxKey));
            var hit = (DamageEffect)fireball.Effects[0];
            Assert.AreEqual("150 1 Skill", string.Join(" ", hit.CoefPercent, hit.Hits, hit.Kind));
            var burn = (ApplyStatusEffect)fireball.Effects[1];
            Assert.AreEqual("status_burn 30 1 2", string.Join(" ", burn.Grant.Status.Id, burn.Chance, burn.Grant.Stacks, burn.Grant.DurationTurns));

            var counter = BattleDataFile.Skills["passive_counter"];
            Assert.AreEqual("반격 OnHitTaken 0 Attacker 30 1", string.Join(" ", counter.Name, counter.Trigger, counter.Cost, counter.TargetType, counter.Chance, counter.MaxTriggersPerTurn));
            Assert.AreEqual("80", ((DamageEffect)counter.Effects.Single()).CoefPercent.ToString());

            var freya = BattleDataFile.Skills["pet_freya_battle"];
            Assert.AreEqual("OnEveryNRounds 2 SingleEnemy 100", string.Join(" ", freya.Trigger, freya.TriggerParam, freya.TargetType, freya.Chance));
            Assert.AreEqual("200", ((DamageEffect)freya.Effects[0]).CoefPercent.ToString());
            var buff = (StatModEffect)freya.Effects[1];
            Assert.AreEqual("SkillDmg Flat 15 3 Self", string.Join(" ", buff.Grant.Status.StatModifier.Stat, buff.Grant.Status.StatModifier.Kind, buff.Grant.Status.StatModifier.Value, buff.Grant.Status.MaxStacks, buff.TargetType));
        }
    }
}
