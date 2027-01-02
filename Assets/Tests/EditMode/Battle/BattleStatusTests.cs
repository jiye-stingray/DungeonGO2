using System;
using System.Collections.Generic;
using System.Linq;
using DungeonGO2.Battle;
using NUnit.Framework;
using static DungeonGO2.Tests.EditMode.Battle.BattleTestKit;

namespace DungeonGO2.Tests.EditMode.Battle
{
    /// <summary>유닛에 붙는 상태. 플레이어는 유닛 0 이고 적은 1 부터다. 플레이어가 먼저 움직인다.</summary>
    public class BattleStatusTests
    {
        /// <summary>스킬을 스스로 쓰지 않는 플레이어. 직접 0 번 스킬부터 쓴다.</summary>
        private static UnitSetup Hero(params SkillDef[] skills) => Player(1000, 100, 10, new EnergySetup(9, 9, 0, 0), skills);

        private static StatusDef Dot(string id, int coef = 10, RefreshMode mode = RefreshMode.Refresh, int maxStacks = 1, int? turns = null)
        {
            return new StatusDef(id, StatusCategory.Dot, true, mode, maxStacks, turns, coef);
        }

        private static StatusDef Control(string id, int? turns = 1) => new StatusDef(id, StatusCategory.Control, true, RefreshMode.Ignore, 1, turns, controlType: ControlType.Skip);

        private static StatusDef StatMod(string id, StatType stat, ModifierKind kind, int value, RefreshMode mode = RefreshMode.Refresh, int maxStacks = 1, int? turns = null)
        {
            return new StatusDef(id, StatusCategory.StatMod, value < 0, mode, maxStacks, turns, statModifier: new StatChange(stat, kind, value));
        }

        private static SkillDef Give(string id, TargetType target, StatusDef status, int? stacks = null, int? turns = null)
        {
            return Active(1, target, id, new ApplyStatusEffect(status, 100, stacks, turns));
        }

        /// <summary>전투가 시작될 때 자신에게 건다.</summary>
        private static SkillDef Opening(string id, params EffectDef[] effects) => Passive(id, SkillTrigger.OnBattleStart, TargetType.Self, effects);

        /// <summary>플레이어 턴마다 그 스킬을 쓴다. null 은 일반 공격이다. 마지막 행동 뒤 다음 입력을 기다리거나 끝날 때까지 간다.</summary>
        private static BattleTestKit Use(BattleSetup setup, params int?[] skills)
        {
            var kit = Waiting(setup);
            foreach (var skill in skills) UseNext(kit, skill);
            return kit;
        }

        private static void UseNext(BattleTestKit kit, int? skill = null)
        {
            Assert.IsTrue(kit.Battle.SubmitAction(skill == null ? ActionType.BasicAttack : ActionType.Skill, skill));
            while (kit.Step() == StepResult.Advanced) { }
        }

        /// <summary>붙은 상태를 "번호:이름 스택 남은턴 부여한유닛" 으로.</summary>
        private static string Attached(BattleTestKit kit, int unitId)
        {
            return string.Join(", ", kit.Unit(unitId).Statuses.Select(status =>
                status.InstanceId + ":" + status.Def.Id + " " + status.Stacks + " " + (status.RemainingTurns?.ToString() ?? "-") + " " + status.SourceUnitId));
        }

        private static StatusTickedPayload[] Ticks(BattleTestKit kit) => kit.Battle.State.Events.Select(e => e.Payload).OfType<StatusTickedPayload>().ToArray();

        // 정의

        private static IEnumerable<TestCaseData> WrongDefinitions()
        {
            var number = 0;
            TestCaseData Wrong(string message, Action create) => new TestCaseData(message, create).SetName("WrongDefinition_Throws(" + ++number + ": " + message + ")");
            var atk = new StatChange(StatType.Atk, ModifierKind.Percent, 20);

            yield return Wrong("id is reserved: status_shield", () => Dot("status_shield"));
            yield return Wrong("id is reserved: status_stat_mod", () => Dot("status_stat_mod"));
            yield return Wrong("category cannot be Shield", () => new StatusDef("s", StatusCategory.Shield, false, RefreshMode.Refresh));
            yield return Wrong("category cannot be Special", () => new StatusDef("s", StatusCategory.Special, false, RefreshMode.Refresh));
            yield return Wrong("category cannot be 99", () => new StatusDef("s", (StatusCategory)99, false, RefreshMode.Refresh));
            yield return Wrong("refreshMode is unknown", () => Dot("s", mode: (RefreshMode)99));
            yield return Wrong("refreshMode of Control must be Ignore", () => new StatusDef("s", StatusCategory.Control, true, RefreshMode.Stack, 2, controlType: ControlType.Skip));
            yield return Wrong("maxStacks must be 1 or more", () => Dot("s", mode: RefreshMode.Stack, maxStacks: 0));
            yield return Wrong("maxStacks of Refresh must be 1", () => Dot("s", maxStacks: 2));
            yield return Wrong("maxStacks of Ignore must be 1", () => Dot("s", mode: RefreshMode.Ignore, maxStacks: 2));
            yield return Wrong("defaultDurationTurns must be 1 or more", () => Dot("s", turns: 0));
            yield return Wrong("tickCoefPercent is required for Dot", () => new StatusDef("s", StatusCategory.Dot, true, RefreshMode.Refresh));
            yield return Wrong("tickCoefPercent is not allowed for StatMod", () => new StatusDef("s", StatusCategory.StatMod, true, RefreshMode.Refresh, tickCoefPercent: 10, statModifier: atk));
            yield return Wrong("coefPercent must be", () => Dot("s", 0));
            yield return Wrong("coefPercent must be", () => Dot("s", 5001, RefreshMode.Stack, 2));
            yield return Wrong("coefPercent must be", () => Dot("s", 10, RefreshMode.Stack, int.MaxValue));
            yield return Wrong("controlType is required for Control", () => new StatusDef("s", StatusCategory.Control, true, RefreshMode.Ignore));
            yield return Wrong("controlType is not allowed for Dot", () => new StatusDef("s", StatusCategory.Dot, true, RefreshMode.Refresh, tickCoefPercent: 10, controlType: ControlType.Skip));
            yield return Wrong("controlType Freeze is not supported yet", () => new StatusDef("s", StatusCategory.Control, true, RefreshMode.Ignore, controlType: ControlType.Freeze));
            yield return Wrong("controlType FailChance is not supported yet", () => new StatusDef("s", StatusCategory.Control, true, RefreshMode.Ignore, controlType: ControlType.FailChance));
            yield return Wrong("statModifier is required for StatMod", () => new StatusDef("s", StatusCategory.StatMod, true, RefreshMode.Refresh));
            yield return Wrong("statModifier is not allowed for Dot", () => new StatusDef("s", StatusCategory.Dot, true, RefreshMode.Refresh, tickCoefPercent: 10, statModifier: atk));
            yield return Wrong("value of statModifier times maxStacks is too large", () => StatMod("s", StatType.Atk, ModifierKind.Flat, int.MaxValue / 2 + 1, RefreshMode.Stack, 2));
            yield return Wrong("value of statModifier times maxStacks is too large", () => new StatModEffect(new StatChange(StatType.Atk, ModifierKind.Flat, 20), int.MaxValue));
            yield return Wrong("statModifier is null", () => new StatModEffect(null));
            yield return Wrong("durationTurns must be 1 or more", () => new StatModEffect(atk, durationTurns: 0));
            yield return Wrong("durationTurns must be 1 or more", () => new ShieldEffect(100, durationTurns: 0));
            yield return Wrong("status_stat_mod is made only by its own effect", () => new ApplyStatusEffect(new StatModEffect(atk).Grant.Status));
            yield return Wrong("status_shield is made only by its own effect", () => new ApplyStatusEffect(Use(Setup(Hero(Active(1, TargetType.Self, "guard", new ShieldEffect(50, durationTurns: 9))), Enemy(0)), 0).Unit(0).Statuses.Single().Def));
            yield return Wrong("stacks of status_poison must be between 1 and 5", () => new ApplyStatusEffect(Poison, stacks: 6));
            yield return Wrong("tickStepPercent is only for Dot", () => new StatusDef("s", StatusCategory.StatMod, true, RefreshMode.Stack, 2, statModifier: atk, tickStepPercent: 5));
            yield return Wrong("tickStepPercent must be 0 or more", () => new StatusDef("s", StatusCategory.Dot, true, RefreshMode.Stack, 2, tickCoefPercent: 10, tickStepPercent: -1));
            yield return Wrong("tickStepPercent is only for Stack", () => new StatusDef("s", StatusCategory.Dot, true, RefreshMode.Refresh, tickCoefPercent: 10, tickStepPercent: 5));
            yield return Wrong("coefPercent must be", () => new StatusDef("s", StatusCategory.Dot, true, RefreshMode.Stack, 10, tickCoefPercent: 10, tickStepPercent: 1200));
            yield return Wrong("coefPercent must be", () => new StatusDef("s", StatusCategory.Dot, true, RefreshMode.Stack, 480191427, tickCoefPercent: StatNumber.FromTenths(8244), tickStepPercent: StatNumber.FromTenths(80)));
            yield return Wrong("coefPercent must be", () => new StatusDef("s", StatusCategory.Dot, true, RefreshMode.Stack, int.MaxValue, tickCoefPercent: StatNumber.FromTenths(1), tickStepPercent: StatNumber.FromTenths(1000000)));
            yield return Wrong("stacks of s must be between 1 and 2", () => new StatusDef("s", StatusCategory.Dot, true, RefreshMode.Stack, 2, tickCoefPercent: 10).TickCoef(3));
        }

        [TestCaseSource(nameof(WrongDefinitions))]
        public void WrongDefinition_Throws(string message, Action create) => StringAssert.Contains(message, Assert.Throws<ArgumentException>(() => create()).Message);

        [Test]
        public void LargestValues_AreAccepted()
        {
            Assert.AreEqual(2, Dot("s", 5000, RefreshMode.Stack, 2).MaxStacks);
            Assert.AreEqual(2, StatMod("s", StatType.Atk, ModifierKind.Flat, int.MaxValue / 2, RefreshMode.Stack, 2).MaxStacks);
        }

        [Test]
        public void OmittedValues_GetDefaults()
        {
            var def = new StatusDef("s", StatusCategory.Dot, true, RefreshMode.Stack, tickCoefPercent: 10);
            Assert.AreEqual(1, def.MaxStacks);
            Assert.IsTrue(def.Dispellable);
            Assert.IsNull(def.DefaultDurationTurns);
            Assert.IsFalse(new StatusDef("s", StatusCategory.Dot, true, RefreshMode.Refresh, tickCoefPercent: 10, dispellable: false).Dispellable);
        }

        /// <summary>기획서의 상태 목록. 값은 기획서에서 옮겨 적었다.</summary>
        [TestCase("status_burn", "화상 Dot True Refresh 1 2 30  True icon_burn")]
        [TestCase("status_poison", "독 Dot True Stack 5 3 10  True icon_poison")]
        [TestCase("status_stun", "기절 Control True Ignore 1 1  Skip True icon_stun")]
        public void Statuses_AreReadAsWritten(string id, string expected)
        {
            var def = BattleDataFile.Statuses[id];
            Assert.AreEqual(expected, string.Join(" ", def.Name, def.Category, def.IsDebuff, def.RefreshMode, def.MaxStacks, def.DefaultDurationTurns, def.TickCoefPercent, def.ControlType, def.Dispellable, def.IconKey));
            Assert.IsNull(def.StatModifier);
        }

        [TestCase("status_atk_mod", false, 20)]
        [TestCase("status_atk_down", true, -20)]
        public void AttackStatuses_AreReadAsWritten(string id, bool isDebuff, int value)
        {
            var def = BattleDataFile.Statuses[id];
            Assert.AreEqual("StatMod Refresh 1 2 " + isDebuff + " Atk Percent " + value,
                string.Join(" ", def.Category, def.RefreshMode, def.MaxStacks, def.DefaultDurationTurns, def.IsDebuff, def.StatModifier.Stat, def.StatModifier.Kind, def.StatModifier.Value));
        }

        [TestCase(StatusCategory.Shield, "immuneCategories can only have")]
        [TestCase(StatusCategory.Special, "immuneCategories can only have")]
        [TestCase((StatusCategory)(-1), "immuneCategories can only have")]
        public void Immunity_IsOnlyForThreeCategories(StatusCategory category, string message)
        {
            var enemy = Enemy(0);
            enemy.ImmuneCategories.Add(category);
            AssertRejected(Setup(Player(), enemy), message);
        }

        [Test]
        public void Immunity_NullOrTwice_IsRejected()
        {
            var twice = Player();
            twice.ImmuneCategories.AddRange(new[] { StatusCategory.Dot, StatusCategory.Dot });
            AssertRejected(Setup(twice, Enemy(0)), "immuneCategories has a duplicate");
            var none = Player();
            none.ImmuneCategories = null;
            AssertRejected(Setup(none, Enemy(0)), "immuneCategories is null");
        }

        [TestCase(StatType.Atk, 1, false)]
        [TestCase(StatType.Atk, -1, true)]
        [TestCase(StatType.DmgTaken, 1, true)]
        [TestCase(StatType.DmgTaken, -1, false)]
        public void StatModOfASkill_IsADebuffWhenItHurts(StatType stat, int value, bool isDebuff)
        {
            Assert.AreEqual(isDebuff, new StatModEffect(new StatChange(stat, ModifierKind.Flat, value)).Grant.Status.IsDebuff);
        }

        // 부여

        /// <summary>면역은 확률을 굴린 뒤에 보고, 막히면 아무것도 남지 않는다.</summary>
        [TestCase(false)]
        [TestCase(true)]
        public void Immunity_IsSeenAfterTheRoll(bool immune)
        {
            var enemy = Enemy(0);
            if (immune) enemy.ImmuneCategories.Add(StatusCategory.Dot);
            var next = 0;
            var kit = UseFirstSkill(Setup(Hero(Give("s", TargetType.SingleEnemy, Burn)), enemy), k => k.On(TriggerType.AfterAction, 0, () => next = k.Battle.Roll(0, 1000000)));

            Assert.AreEqual(RollAfter(1, 1), next);
            Assert.AreEqual(immune ? 0 : 1, kit.Lines(EventType.StatusApplied).Length);
            Assert.AreEqual(immune ? 0 : 1, kit.Unit(1).Statuses.Count);
        }

        /// <summary>면역은 자기 종류만 막는다. 효과가 직접 거는 보정도 StatMod 다. 쉴드의 만료는 막지 않는다.</summary>
        [TestCase(StatusCategory.Dot, "Control StatMod StatMod Shield")]
        [TestCase(StatusCategory.Control, "Dot StatMod StatMod Shield")]
        [TestCase(StatusCategory.StatMod, "Dot Control Shield")]
        public void Immunity_BlocksOnlyItsCategory(StatusCategory category, string attached)
        {
            var enemy = Enemy(0, skills: Opening("s", new ApplyStatusEffect(Poison), new ApplyStatusEffect(Stun), new ApplyStatusEffect(BattleDataFile.Statuses["status_atk_mod"]),
                new StatModEffect(new StatChange(StatType.Def, ModifierKind.Flat, 5)), new ShieldEffect(maxHpPercent: 10, durationTurns: 1)));
            enemy.ImmuneCategories.Add(category);

            var kit = Waiting(Setup(Hero(), enemy));

            Assert.AreEqual(attached, string.Join(" ", kit.Unit(1).Statuses.Select(status => status.Def.Category)));
        }

        /// <summary>효과가 직접 거는 보정과 시한 쉴드는 확률이 없어 난수를 쓰지 않는다.</summary>
        [Test]
        public void StatModAndShield_DoNotRoll()
        {
            var next = 0;
            var skill = Active(1, TargetType.Self, "s", new StatModEffect(new StatChange(StatType.Atk, ModifierKind.Flat, 5), durationTurns: 2), new ShieldEffect(100, durationTurns: 2));
            UseFirstSkill(Setup(Hero(skill), Enemy(0)), k => k.On(TriggerType.AfterAction, 0, () => next = k.Battle.Roll(0, 1000000)));

            Assert.AreEqual(RollAfter(1, 0), next);
        }

        [Test]
        public void MissedSkill_StillGivesTheStatus()
        {
            var skill = Active(1, TargetType.SingleEnemy, "s", new DamageEffect(100), new ApplyStatusEffect(Burn));
            var kit = UseFirstSkill(WithZeroAccuracy(Setup(Hero(skill), Enemy(0))));

            Assert.AreEqual(1, kit.EventTypes().Count(type => type == EventType.Miss));
            Assert.AreEqual("0:status_burn 1 2 0", Attached(kit, 1));
        }

        [Test]
        public void UnitKilledByAnEarlierEffect_GetsNoStatusAndNoRoll()
        {
            var next = 0;
            var skill = Active(1, TargetType.AllEnemies, "s", new DamageEffect(100, kind: DamageKind.True), new ApplyStatusEffect(Burn));
            var kit = UseFirstSkill(Setup(Hero(skill), Enemy(0, hp: 100), Enemy(1)), k => k.On(TriggerType.AfterAction, 0, () => next = k.Battle.Roll(0, 1000000)));

            Assert.AreEqual("", Attached(kit, 1));
            Assert.AreEqual("0:status_burn 1 2 0", Attached(kit, 2));
            Assert.AreEqual(RollAfter(1, 1), next);
        }

        /// <summary>펫이 건 상태는 플레이어가 부여했고 연출은 펫이다.</summary>
        [Test]
        public void StatusOfAPet_BelongsToThePlayerAndShowsThePet()
        {
            var setup = Setup(Player(atk: 50), Enemy(0));
            setup.Companions.Add(new CompanionSetup { Slot = 0, PetId = "pet", Skills = { Passive("bite", SkillTrigger.OnEveryNRounds, TargetType.SingleEnemy, new ApplyStatusEffect(Poison)) } });
            var kit = new BattleTestKit(setup);
            kit.Step(4);

            var status = kit.Unit(1).Statuses.Single();
            Assert.AreEqual(0, status.SourceUnitId);
            Assert.AreEqual(SourceKind.Companion, status.SourceRef.Kind);
            StringAssert.StartsWith("StatusApplied actor=0 target=1 source=Companion:0 ", kit.Lines(EventType.StatusApplied).Single());
            StringAssert.StartsWith("StatusTicked actor=0 target=1 source=Companion:0 ", kit.Lines(EventType.StatusTicked).Single());
        }

        // 중첩

        /// <summary>다른 유닛이 다시 걸어도 상태는 하나고, 부여자와 공격력과 남은 턴이 새 부여의 것이 된다.</summary>
        [Test]
        public void Refresh_TakesEverythingFromTheNewGiver()
        {
            var bite = Passive("bite", SkillTrigger.OnAfterAction, TargetType.ActionTarget, new ApplyStatusEffect(Burn, durationTurns: 5));
            var graze = Passive("graze", SkillTrigger.OnAfterAction, TargetType.ActionTarget, new ApplyStatusEffect(Burn));
            var kit = Waiting(Setup(Hero(), Enemy(0, atk: 100, skills: bite), Enemy(1, atk: 200, skills: graze)));
            UseNext(kit);

            // 부여한 유닛이 다르고 새 지속(2)이 남은 턴(5)보다 짧아도 새것을 쓴다. 플레이어의 턴 시작에 한 번 탔다.
            CollectionAssert.AreEqual(new[]
            {
                "StatusApplied actor=1 target=0 status=0:status_burn stacks=1 turns=5",
                "StatusApplied actor=2 target=0 status=0:status_burn stacks=1 turns=2 refreshed=True"
            }, kit.Lines(EventType.StatusApplied));
            Assert.AreEqual("0:status_burn 1 2 2", Attached(kit, 0));
            Assert.AreEqual(60, Ticks(kit).Single().Damage.FinalDamage);
        }

        /// <summary>공격력이 낮은 쪽이 갱신하면 틱도 낮아진다.</summary>
        [Test]
        public void Refresh_ByAWeakerGiver_LowersTheTick()
        {
            var bite = Passive("bite", SkillTrigger.OnAfterAction, TargetType.ActionTarget, new ApplyStatusEffect(Burn));
            var kit = Waiting(Setup(Hero(), Enemy(0, atk: 200, skills: bite), Enemy(1, atk: 100, skills: bite)));
            UseNext(kit);

            Assert.AreEqual(30, Ticks(kit).Single().Damage.FinalDamage);
        }

        /// <summary>한 스킬이 건 보정이어도 스탯, 종류, 상한, 상태 정의 가운데 하나라도 다르면 따로 붙는다.</summary>
        [Test]
        public void DifferentModifiersOfOneSkill_StaySeparate()
        {
            StatModEffect Mod(StatType stat, ModifierKind kind, int maxStacks) => new StatModEffect(new StatChange(stat, kind, 10), maxStacks);
            var skill = Active(1, TargetType.Self, "s",
                Mod(StatType.Atk, ModifierKind.Percent, 1), Mod(StatType.Def, ModifierKind.Percent, 1), Mod(StatType.Atk, ModifierKind.Flat, 1), Mod(StatType.Atk, ModifierKind.Percent, 3),
                new ApplyStatusEffect(StatMod("x", StatType.Atk, ModifierKind.Percent, 10)), new ApplyStatusEffect(StatMod("y", StatType.Atk, ModifierKind.Percent, 10)));
            var kit = Use(Setup(Hero(skill), Enemy(0)), 0);

            CollectionAssert.AreEqual(new[] { "status_stat_mod", "status_stat_mod", "status_stat_mod", "status_stat_mod", "x", "y" }, kit.Unit(0).Statuses.Select(status => status.Def.Id));
        }

        /// <summary>스택은 부여한 만큼 더하고 상한에서 멈춘다. 상한에 닿은 뒤에도 남은 턴은 새로 한다. 틱은 독이 쌓인 만큼 빨라진 값이다(공격력 100).</summary>
        [Test]
        public void Stack_AddsUpToTheCapAndRenewsTheTurns()
        {
            var kit = Use(Setup(Hero(Give("s", TargetType.SingleEnemy, Poison, 2)), Enemy(0, hp: 100000)), 0, 0, 0, null, 0);

            CollectionAssert.AreEqual(new[] { "stacks=2 turns=3", "stacks=4 turns=3 refreshed=True", "stacks=5 turns=3 refreshed=True", "stacks=5 turns=3 refreshed=True" },
                kit.Lines(EventType.StatusApplied).Select(line => line.Substring(line.IndexOf("stacks="))));
            CollectionAssert.AreEqual(new[] { 65, 310, 500, 500, 500 }, Ticks(kit).Select(tick => tick.Damage.FinalDamage));
            Assert.AreEqual("0:status_poison 5 2 0", Attached(kit, 1));
        }

        /// <summary>
        /// 독(07 규칙 8-2): 스택마다 10% 에 스택이 하나 늘 때마다 22.5%p 를 더한다. 1~5스택의 한 턴 합은 공격력의 10, 65, 165, 310, 500% 다.
        /// 계수는 0.1% 단위로 끝수 없이 맞고, 피해는 마지막에 한 번 버린다(공격력 33 이면 3.3, 21.45, 54.45, 102.3, 165 → 3, 21, 54, 102, 165).
        /// </summary>
        [TestCase(1, 10, 10, 3)]
        [TestCase(2, 65, 65, 21)]
        [TestCase(3, 165, 165, 54)]
        [TestCase(4, 310, 310, 102)]
        [TestCase(5, 500, 500, 165)]
        public void Poison_RampsUpWithItsStacks(int stacks, int percent, int tickAt100, int tickAt33)
        {
            Assert.AreEqual(percent * 10, Poison.TickCoef(stacks).Tenths);
            Assert.AreEqual(tickAt100, PoisonTick(stacks, 100));
            Assert.AreEqual(tickAt33, PoisonTick(stacks, 33));
        }

        /// <summary>atk 인 플레이어가 적에게 독을 stacks 만큼 걸고 나서 적 턴 시작에 받은 첫 틱.</summary>
        private static int PoisonTick(int stacks, int atk)
        {
            var hero = Player(1000, atk, 10, new EnergySetup(9, 9, 0, 0), Give("s", TargetType.SingleEnemy, Poison, stacks));
            var kit = Use(Setup(hero, Enemy(0, hp: 100000)), 0);
            return Ticks(kit).First().Damage.FinalDamage;
        }

        /// <summary>화상처럼 tickStepPercent 가 없는 지속 피해는 스택마다 같은 값이다.</summary>
        [Test]
        public void TickWithoutAStep_IsTheSameForEachStack()
        {
            var flat = new StatusDef("flat", StatusCategory.Dot, true, RefreshMode.Stack, 5, 3, 10);
            CollectionAssert.AreEqual(new[] { 100, 200, 300, 400, 500 }, Enumerable.Range(1, 5).Select(stacks => (int)flat.TickCoef(stacks).Tenths));
            Assert.AreEqual(0, BattleDataFile.Statuses["status_burn"].TickStepPercent.Tenths);
        }

        [Test]
        public void Stack_StopsAtTheLargestCap()
        {
            const int half = int.MaxValue / 2 + 1;
            var up = StatMod("up", StatType.Atk, ModifierKind.Flat, 1, RefreshMode.Stack, half);

            var kit = Use(Setup(Hero(Give("s", TargetType.Self, up, half)), Enemy(0)), 0, 0);
            Assert.AreEqual(half, kit.Unit(0).Statuses.Single().Stacks);
        }

        /// <summary>이름이 같은 상태는 정의도 하나다. 어디서 걸든 유닛과 펫의 스킬을 모두 본다.</summary>
        [TestCase(false)]
        [TestCase(true)]
        public void TwoDefinitionsOfOneId_AreRejected(bool byThePet)
        {
            var ache = Dot("ache", 10);
            var setup = Setup(Hero(Give("s", TargetType.SingleEnemy, ache)), Enemy(0));
            var skill = Passive("p", SkillTrigger.OnEveryNRounds, TargetType.SingleEnemy, new ApplyStatusEffect(ache), new ApplyStatusEffect(Dot("ache", 20)));
            if (byThePet) setup.Companions.Add(new CompanionSetup { PetId = "p", Skills = { skill } });
            else setup.Enemies[0].Skills.Add(new SkillSetup(skill, SkillSource.Monster));

            AssertRejected(setup, "status ache has two definitions");
        }

        [Test]
        public void Ignore_KeepsTheFirstOne()
        {
            var sting = Dot("sting", 10, RefreshMode.Ignore, turns: 3);
            var kit = Use(Setup(Hero(Give("s", TargetType.SingleEnemy, sting), Give("long", TargetType.SingleEnemy, sting, turns: 9)), Enemy(0)), 0, 1);

            Assert.AreEqual(1, kit.Lines(EventType.StatusApplied).Length);
            Assert.AreEqual("0:sting 1 1 0", Attached(kit, 1));
        }

        /// <summary>제어는 정의가 달라도 하나만 붙는다. 앞의 것이 풀리면 새로 붙고 번호도 새것이다.</summary>
        [Test]
        public void Control_IsExclusive()
        {
            var kit = Use(Setup(Hero(Give("a", TargetType.SingleEnemy, Control("nap", 2)), Give("b", TargetType.SingleEnemy, Control("daze", 9))), Enemy(0)), 0, 1);
            Assert.AreEqual("", Attached(kit, 1));
            UseNext(kit, 1);

            CollectionAssert.AreEqual(new[] { "status=0:nap", "status=1:daze" }, kit.Lines(EventType.StatusApplied).Select(line => line.Split(' ')[3]));
            Assert.AreEqual(3, kit.Lines(EventType.ActionSkipped).Length);
        }

        /// <summary>같은 스킬이 다시 걸면 하나, 다른 스킬이 걸면 따로다.</summary>
        [Test]
        public void StatMod_MergesOnlyForTheSameSkill()
        {
            var up = StatMod("up", StatType.Atk, ModifierKind.Percent, 20, turns: 5);
            var kit = Use(Setup(Hero(Give("a", TargetType.Self, up), Give("b", TargetType.Self, up)), Enemy(0)), 0, 0, 1);

            Assert.AreEqual("0:up 1 4 0, 1:up 1 5 0", Attached(kit, 0));
            Assert.AreEqual(140, kit.Unit(0).Stats[StatType.Atk].Whole);
        }

        /// <summary>같은 정의라도 부여한 유닛이 다르면 보정은 따로다. 지속 피해는 하나로 합친다.</summary>
        [Test]
        public void TwoGivers_ShareADotButNotAStatMod()
        {
            var weaken = Passive("weaken", SkillTrigger.OnAfterAction, TargetType.ActionTarget, new ApplyStatusEffect(BattleDataFile.Statuses["status_atk_down"]), new ApplyStatusEffect(Poison));
            var kit = Waiting(Setup(Hero(), Enemy(0, skills: weaken), Enemy(1, skills: weaken)));
            UseNext(kit);

            Assert.AreEqual("0:status_atk_down 1 2 1, 1:status_poison 2 3 2, 2:status_atk_down 1 2 2", Attached(kit, 0));
            Assert.AreEqual(60, kit.Unit(0).Stats[StatType.Atk].Whole);
        }

        // 지속

        /// <summary>자기 턴에 건 2턴 버프는 그 턴 끝에 줄지 않는다. 그래서 다음 두 턴 동안 온전히 남는다.</summary>
        [Test]
        public void SelfBuff_IsNotCountedOnTheTurnItIsGiven()
        {
            var kit = Waiting(Setup(Hero(Give("s", TargetType.Self, BattleDataFile.Statuses["status_atk_mod"])), Enemy(0)));
            var left = new List<string>();
            foreach (var skill in new int?[] { 0, null, null })
            {
                UseNext(kit, skill);
                left.Add(kit.Unit(0).Stats[StatType.Atk].Whole + " " + (kit.Unit(0).Statuses.SingleOrDefault()?.RemainingTurns ?? 0));
            }

            CollectionAssert.AreEqual(new[] { "120 2", "120 1", "100 0" }, left);
            CollectionAssert.AreEqual(new[] { 120, 120 }, kit.Battle.State.Events.Where(e => e.Type == EventType.Damaged && e.ActorId == 0).Select(e => ((DamageResult)e.Payload).FinalDamage));
        }

        [Test]
        public void StatusFromAnEnemyTurn_LastsTheTargetsOwnTurns()
        {
            var kit = Use(Setup(Hero(Give("s", TargetType.SingleEnemy, Burn)), Enemy(0), Enemy(1)), 0, null, null);

            Assert.AreEqual(2, Ticks(kit).Length);
            var log = kit.Lines();
            var expired = Array.FindIndex(log, line => line.StartsWith("StatusExpired"));
            // 두 번째 틱이 있던 그 유닛의 턴이 끝날 때다.
            Assert.AreEqual("TurnStarted actor=1", log.Take(expired).Last(line => line.StartsWith("TurnStarted")));
            Assert.AreEqual(2, log.Take(expired).Count(line => line == "TurnStarted actor=1"));
        }

        /// <summary>턴 밖(전투 시작, 라운드 끝)에서 걸린 것은 자기 다음 턴 끝부터 센다.</summary>
        [TestCase(SkillTrigger.OnBattleStart)]
        [TestCase(SkillTrigger.OnRoundStart)]
        [TestCase(SkillTrigger.OnEveryNRounds)]
        public void StatusGivenOutsideATurn_CountsFromTheNextTurn(SkillTrigger trigger)
        {
            var kit = new BattleTestKit(Setup(Player(skills: Passive("s", trigger, TargetType.Self, new ApplyStatusEffect(Burn, durationTurns: 1))), Enemy(0)));
            while (kit.Lines(EventType.StatusExpired).Length == 0) kit.Step();

            var log = kit.Lines();
            var applied = Array.FindIndex(log, line => line.StartsWith("StatusApplied"));
            var expired = Array.FindIndex(log, line => line.StartsWith("StatusExpired"));
            Assert.AreEqual(1, log.Skip(applied).Take(expired - applied).Count(line => line == "TurnStarted actor=0"));
            Assert.AreEqual(1, Ticks(kit).Length);
        }

        [Test]
        public void NoDuration_LastsUntilTheBattleEnds()
        {
            var setup = Setup(Player(skills: Opening("s", new ApplyStatusEffect(Dot("ache", 1)))), Enemy(0));
            setup.Config.MaxRounds = 6;
            var kit = new BattleTestKit(setup);
            while (kit.Step() != StepResult.Ended) { }

            Assert.AreEqual(6, Ticks(kit).Length);
            CollectionAssert.AreEqual(new[] { "StatusRemoved actor=0 target=0 status=0:ache reason=BattleEnd" }, kit.Lines(EventType.StatusRemoved));
            Assert.AreEqual(EventType.BattleEnded, kit.EventTypes().Last());
        }

        [TestCase(null, 3)]
        [TestCase(1, 1)]
        [TestCase(7, 7)]
        public void EffectDuration_ReplacesTheDefault(int? turns, int expected)
        {
            var kit = UseFirstSkill(Setup(Hero(Give("s", TargetType.SingleEnemy, Poison, turns: turns)), Enemy(0)));

            Assert.AreEqual(expected, kit.Unit(1).Statuses.Single().RemainingTurns);
        }

        [Test]
        public void RenewedOnItsOwnTurn_IsNotCountedThatTurn()
        {
            var kit = Use(Setup(Hero(Give("s", TargetType.Self, BattleDataFile.Statuses["status_atk_mod"])), Enemy(0)), 0, null, 0);

            Assert.AreEqual("0:status_atk_mod 1 2 0", Attached(kit, 0));
        }

        /// <summary>턴 끝 패시브는 아직 줄지 않은 상태를 보고, 거기서 건 것은 그 턴에 줄지 않는다. 구독은 줄인 뒤다.</summary>
        [Test]
        public void TurnEnd_PassivesComeBeforeTheCount()
        {
            var up = StatMod("up", StatType.Atk, ModifierKind.Flat, 50, turns: 1);
            var last = Passive("last", SkillTrigger.OnTurnEnd, TargetType.SingleEnemy, new DamageEffect(100, kind: DamageKind.True), new ApplyStatusEffect(Dot("ache"), durationTurns: 1, targetType: TargetType.Self));
            var player = Hero(last);
            player.Skills.Add(new SkillSetup(Opening("up", new ApplyStatusEffect(up)), SkillSource.Run));
            var kit = Waiting(Setup(player, Enemy(0)));
            kit.Battle.SubmitAction(ActionType.BasicAttack);
            kit.Step();

            CollectionAssert.AreEqual(new[] { "Damaged", "PassiveTriggered", "Damaged", "StatusApplied", "StatusExpired" },
                kit.Lines(EventType.PassiveTriggered, EventType.Damaged, EventType.StatusApplied, EventType.StatusExpired).Skip(2).Select(line => line.Split(' ')[0]));
            Assert.AreEqual(700, kit.Unit(1).CurrentHp);
            Assert.AreEqual("1:ache 1 1 0", Attached(kit, 0));
        }

        /// <summary>턴 번호는 턴 시작 구독보다 먼저 오르고, 턴 끝 구독은 남은 턴을 줄인 뒤에 불린다.</summary>
        [Test]
        public void TurnSubscribers_AreInsideTheCountedTurn()
        {
            var low = Passive("low", SkillTrigger.OnHpBelow, TargetType.Self, new ApplyStatusEffect(StatMod("up", StatType.Atk, ModifierKind.Percent, 20, turns: 2)));
            var player = Hero(low);
            player.Skills.Add(new SkillSetup(Opening("ache", new ApplyStatusEffect(Dot("ache"), durationTurns: 1)), SkillSource.Run));
            var atTheEnd = "";
            var kit = Waiting(Setup(player, Enemy(0)), k =>
            {
                k.On(TriggerType.TurnStart, 0, () => { if (k.Battle.State.Round == 1) k.DealPiercing(0, 600, 1); });
                k.On(TriggerType.TurnEnd, 0, () => atTheEnd = Attached(k, 0));
            });
            kit.Battle.SubmitAction(ActionType.BasicAttack);
            kit.Step();

            Assert.AreEqual("1:up 1 2 0", atTheEnd);
        }

        // 지속 피해

        /// <summary>부여할 때의 공격력으로 계산하고, 방어와 명중을 보지 않고 난수를 쓰지 않는다. 받는 피해만 곱한다.</summary>
        [TestCase(0, 30)]
        [TestCase(-20, 24)]
        [TestCase(50, 45)]
        public void Tick_UsesTheAttackOfTheMomentItWasGiven(int dmgTaken, int damage)
        {
            var enemy = Enemy(0);
            enemy.BaseStats = Changed(enemy.BaseStats, (StatType.DmgTaken, dmgTaken), (StatType.Def, 9999), (StatType.Dodge, 60));
            var skill = Active(1, TargetType.SingleEnemy, "s", new ApplyStatusEffect(Burn), new StatModEffect(new StatChange(StatType.Atk, ModifierKind.Percent, 300), targetType: TargetType.Self));
            var next = 0;
            var setup = Setup(Hero(skill), enemy);
            setup.Config.Damage = Damage(5);
            var kit = Waiting(setup, k => k.On(TriggerType.BeforeAction, 1, () => next = k.Battle.Roll(0, 1000000)));
            kit.Battle.SubmitAction(ActionType.Skill, 0);
            kit.Step(2);

            var tick = Ticks(kit).Single();
            Assert.AreEqual(400, kit.Unit(0).Stats[StatType.Atk].Whole);
            Assert.AreEqual(damage, tick.Damage.FinalDamage);
            Assert.AreEqual(DamageKind.Dot, tick.Damage.Kind);
            Assert.AreEqual(1000 - damage, tick.Damage.TargetHpAfter);
            Assert.AreEqual(kit.Unit(1).Statuses.Single().InstanceId, tick.InstanceId);
            Assert.AreEqual(RollAfter(1, 1), next);
            Assert.AreEqual(0, kit.Battle.State.Events.Count(e => e.Type == EventType.Damaged && e.TargetId == 1));
        }

        [Test]
        public void Tick_GoesOnAfterTheGiverDies()
        {
            var bite = Passive("bite", SkillTrigger.OnAfterAction, TargetType.ActionTarget, new ApplyStatusEffect(Burn));
            var setup = Setup(Hero(), Enemy(0, hp: 50, atk: 100, spd: 20, skills: bite), Enemy(1));
            setup.AutoBattle = false;
            var kit = new BattleTestKit(setup);
            kit.Step(2);
            UseNext(kit);

            Assert.IsFalse(kit.Unit(1).IsAlive);
            CollectionAssert.AreEqual(new[] { "actor=1", "actor=1" }, kit.Lines(EventType.StatusTicked).Select(line => line.Split(' ')[1]));
        }

        [Test]
        public void Tick_IsTakenByTheShieldFirst()
        {
            var enemy = Enemy(0);
            GiveShield(enemy, 40);
            var kit = Use(Setup(Hero(Give("s", TargetType.SingleEnemy, Burn, turns: 3)), enemy), 0, null);

            CollectionAssert.AreEqual(new[] { "30 1000", "0 880" }, Ticks(kit).Select(tick => tick.Damage.ShieldAbsorbed + " " + tick.Damage.TargetHpAfter));
        }

        /// <summary>턴 시작, 구독, 틱, 패시브, 에너지, 행동의 순서다.</summary>
        [Test]
        public void Tick_ComesBetweenTheTurnStartAndThePassives()
        {
            var player = Player(energy: new EnergySetup(3, 0, 1, 0), skills: Opening("s", new ApplyStatusEffect(Dot("ache"))));
            player.Skills.Add(new SkillSetup(Passive("wake", SkillTrigger.OnTurnStart, TargetType.Self, new HealEffect(100)), SkillSource.Run));
            var ticked = -1;
            var kit = new BattleTestKit(Setup(player, Enemy(0)));
            kit.On(TriggerType.TurnStart, 0, () => ticked = Ticks(kit).Length);
            kit.Step();

            Assert.AreEqual(0, ticked);
            CollectionAssert.AreEqual(
                new[] { EventType.TurnStarted, EventType.StatusTicked, EventType.PassiveTriggered, EventType.TargetsResolved, EventType.Healed, EventType.EnergyChanged, EventType.ActionChosen },
                kit.EventTypes().SkipWhile(type => type != EventType.TurnStarted).Take(7));
        }

        /// <summary>걸린 순서대로 틱하고, 하나로 죽으면 남은 틱과 턴의 나머지가 없다. TurnStarted 는 이미 남았다.</summary>
        [Test]
        public void TickThatKills_StopsTheRestOfTheTurn()
        {
            var many = Active(1, TargetType.SingleEnemy, "s", new ApplyStatusEffect(Dot("a", 10)), new ApplyStatusEffect(Dot("b", 20)), new ApplyStatusEffect(Dot("c", 30)));
            var enemy = Enemy(0, hp: 30, unitType: UnitType.Elite, energy: new EnergySetup(3, 0, 1, 0), skills: Skill(1));
            enemy.Skills.Add(new SkillSetup(Passive("wake", SkillTrigger.OnTurnStart, TargetType.Self, new HealEffect(100)), SkillSource.Monster));
            var kit = Waiting(Setup(Hero(many), enemy, Enemy(1)));
            kit.Battle.SubmitAction(ActionType.Skill, 0);
            kit.Step(2);

            CollectionAssert.AreEqual(
                new[]
                {
                    "TurnStarted actor=1",
                    "StatusTicked actor=0 target=1 status=0:a kind=Dot skill=0:s damage=10 hp=20",
                    "StatusTicked actor=0 target=1 status=1:b kind=Dot skill=0:s damage=20 hp=0",
                    "UnitDied actor=0 target=1",
                    "StatusRemoved actor=0 target=1 status=0:a reason=Death",
                    "StatusRemoved actor=0 target=1 status=1:b reason=Death",
                    "StatusRemoved actor=0 target=1 status=2:c reason=Death",
                    "FocusChanged from=1 to=2 reason=Default"
                },
                kit.Lines().SkipWhile(line => line != "TurnStarted actor=1").Select(line => line.Split(new[] { " steps=" }, StringSplitOptions.None)[0]));
            Assert.AreEqual(1, kit.Count("TurnStart 1"));
            Assert.AreEqual(0, kit.Count("TurnEnd 1"));
            Assert.AreEqual(1, kit.Count("UnitDied 1"));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void TickThatKillsTheLastOfASide_EndsTheBattleThere(bool playerDies)
        {
            var doom = Opening("s", new ApplyStatusEffect(Dot("doom", 1000)));
            var kit = new BattleTestKit(playerDies ? Setup(Player(hp: 10, atk: 1, skills: doom), Enemy(0)) : Setup(Player(), Enemy(0, hp: 10, spd: 20, skills: doom)));

            Assert.AreEqual(StepResult.Ended, kit.Step());
            Assert.AreEqual(playerDies ? Result.Lose : Result.Win, kit.Battle.State.Result);
            Assert.AreEqual(playerDies ? EndReason.PlayerDied : EndReason.EnemiesDefeated, kit.Battle.State.EndReason);
            Assert.AreEqual(0, kit.EventTypes().Count(type => type == EventType.ActionChosen));
        }

        /// <summary>지속 피해는 맞은 것이 아니라 반격도 HitTaken 도 없다. HP 가 줄었으니 임계치 패시브는 발동한다. OnKill 도 없다.</summary>
        [Test]
        public void Tick_IsNotAHitButLowersHp()
        {
            var counter = Passive("counter", SkillTrigger.OnHitTaken, TargetType.Attacker, new DamageEffect(100));
            var enemy = Enemy(0, hp: 50, skills: counter);
            enemy.Skills.Add(new SkillSetup(Passive("low", SkillTrigger.OnHpBelow, TargetType.Self, new HealEffect(100)), SkillSource.Monster));
            var player = Hero(Give("s", TargetType.SingleEnemy, Burn, turns: 9));
            player.Skills.Add(new SkillSetup(Passive("kill", SkillTrigger.OnKill, TargetType.Self, new EnergyEffect(-1)), SkillSource.Run));
            var hits = 0;
            var kit = Waiting(Setup(player, enemy, Enemy(1)), k => k.On(TriggerType.HitTaken, 1, () => hits++));
            UseNext(kit, 0);
            kit.Battle.SubmitAction(ActionType.Skill, 0);
            kit.Step(2);

            Assert.IsFalse(kit.Unit(1).IsAlive);
            Assert.AreEqual(0, hits);
            CollectionAssert.AreEqual(new[] { "1 low" }, kit.Fired());
        }

        /// <summary>자신이 준 피해에는 반격도 HitTaken 도 없다.</summary>
        [Test]
        public void DamageToItself_IsNotAHit()
        {
            var counter = Passive("counter", SkillTrigger.OnHitTaken, TargetType.Attacker, new DamageEffect(100));
            var hits = 0;
            var kit = Waiting(Setup(Hero(counter), Enemy(0)), k =>
            {
                k.On(TriggerType.HitTaken, 0, () => hits++);
                k.On(TriggerType.TurnStart, 0, () => k.DealPiercing(0, 10, 0));
            });

            Assert.AreEqual(990, kit.Unit(0).CurrentHp);
            Assert.AreEqual(0, hits);
            Assert.IsEmpty(kit.Fired());
        }

        /// <summary>틱이 부른 임계치 패시브가 건 지속 피해는 다음 턴부터 틱한다.</summary>
        [Test]
        public void StatusGivenDuringTheTicks_StartsNextTurn()
        {
            var low = new SkillDef("low", SkillTrigger.OnHpBelow, TargetType.Self, new[] { new ApplyStatusEffect(Dot("late")) }, triggerParam: 99);
            var kit = Waiting(Setup(Hero(Give("s", TargetType.SingleEnemy, Burn, turns: 9)), Enemy(0, skills: low)));
            UseNext(kit, 0);
            CollectionAssert.AreEqual(new[] { "status=0:status_burn" }, kit.Lines(EventType.StatusTicked).Select(line => line.Split(' ')[3]));
            Assert.AreEqual("0:status_burn 1 8 0, 1:late 1 - 1", Attached(kit, 1));

            kit.Battle.SubmitAction(ActionType.Skill, 0);
            kit.Step(2);
            Assert.AreEqual(3, kit.Lines(EventType.StatusTicked).Length);
        }

        /// <summary>턴 시작 구독이 부른 임계치 패시브가 건 지속 피해도 다음 턴부터다.</summary>
        [Test]
        public void StatusGivenByATurnStartSubscriber_StartsNextTurn()
        {
            var low = Passive("low", SkillTrigger.OnHpBelow, TargetType.Self, new ApplyStatusEffect(Burn, durationTurns: 1));
            var kit = Waiting(Setup(Hero(low), Enemy(0)), k => k.On(TriggerType.TurnStart, 0, () => { if (k.Battle.State.Round == 1) k.DealPiercing(0, 600, 1); }));
            Assert.AreEqual(400, kit.Unit(0).CurrentHp);
            Assert.IsEmpty(Ticks(kit));

            UseNext(kit);
            Assert.AreEqual(30, Ticks(kit).Single().Damage.FinalDamage);
        }

        [Test]
        public void SnapshotAtk_IsOnlyForDots()
        {
            var kit = Waiting(Setup(Hero(), Enemy(0)), k => k.On(TriggerType.TurnStart, 0, () =>
            {
                foreach (var kind in new[] { DamageKind.Basic, DamageKind.True })
                {
                    StringAssert.Contains("snapshotAtk is only for Dot",
                        Assert.Throws<ArgumentException>(() => k.Battle.DealDamage(new DamageRequest(k.Unit(0), k.Unit(1), kind) { SnapshotAtk = 10 })).Message);
                }

                StringAssert.Contains("snapshotAtk must be 1 or more",
                    Assert.Throws<ArgumentException>(() => k.Battle.DealDamage(new DamageRequest(k.Unit(0), k.Unit(1), DamageKind.Dot) { SnapshotAtk = 0 })).Message);
                k.Battle.DealDamage(new DamageRequest(k.Unit(0), k.Unit(1), DamageKind.Dot) { SnapshotAtk = 7 });
            }));

            Assert.AreEqual(993, kit.Unit(1).CurrentHp);
            // 상태가 없는 지속 피해는 보통 피해처럼 남는다.
            Assert.AreEqual(1, kit.Lines(EventType.Damaged).Length);
        }

        // 기절

        /// <summary>에너지는 받고, 행동의 시점과 패시브는 하나도 없고, 턴은 정상으로 끝난다.</summary>
        [Test]
        public void Stun_SkipsTheActionOnly()
        {
            var player = Stunned(Player(energy: new EnergySetup(3, 0, 1, 1)));
            foreach (var trigger in new[] { SkillTrigger.OnTurnStart, SkillTrigger.OnAttack, SkillTrigger.OnAfterAction, SkillTrigger.OnTurnEnd })
            {
                player.Skills.Add(new SkillSetup(Passive(trigger.ToString(), trigger, TargetType.Self, new EnergyEffect(1)), SkillSource.Run));
            }

            var kit = new BattleTestKit(Setup(player, Enemy(0)));
            kit.Step();

            CollectionAssert.AreEqual(new[] { "BattleStart", "RoundStart", "TurnStart 0", "TurnEnd 0" }, kit.Log);
            CollectionAssert.AreEqual(new[] { "0 stunned", "0 OnTurnStart", "0 OnTurnEnd" }, kit.Fired());
            Assert.AreEqual(3, kit.Unit(0).Energy);
            var skipped = kit.Battle.State.Events.Single(e => e.Type == EventType.ActionSkipped);
            Assert.AreEqual(0, skipped.ActorId);
            Assert.AreEqual("stun", ((ActionSkippedPayload)skipped.Payload).CauseDefId);
        }

        /// <summary>1턴 기절은 상대 턴에 걸리든 자기 행동 중에 되받든 다음 턴 하나만 막는다. 수동이어도 입력을 기다리지 않는다.</summary>
        [TestCase(true)]
        [TestCase(false)]
        public void OneTurnStun_CostsOneTurn(bool inTheEnemyTurn)
        {
            var enemy = inTheEnemyTurn
                ? Enemy(0, unitType: UnitType.Elite, energy: new EnergySetup(3, 1, 0, 0), skills: Give("bash", TargetType.SingleEnemy, Stun))
                : Enemy(0, hp: 200, skills: Passive("back", SkillTrigger.OnHpBelow, TargetType.SingleEnemy, new ApplyStatusEffect(Stun)));
            var kit = Waiting(Setup(Hero(), enemy));
            UseNext(kit);

            Assert.AreEqual(3, kit.Battle.State.Round);
            Assert.AreEqual(1, kit.PlayerChoices().Length);
            CollectionAssert.AreEqual(new[] { "ActionSkipped actor=0 cause=status_stun" }, kit.Lines(EventType.ActionSkipped));
            Assert.IsEmpty(kit.Unit(0).Statuses);
        }

        /// <summary>행동을 정하기 전에 자기 턴 안에서 걸리면 그 행동도 막고, 그 턴에는 줄지 않아 다음 행동까지 막는다.</summary>
        [Test]
        public void StunGivenBeforeTheActionOfItsOwnTurn_AlsoCostsTheNextTurn()
        {
            var doze = Passive("doze", SkillTrigger.OnTurnStart, TargetType.Self, new ApplyStatusEffect(Stun));
            var kit = new BattleTestKit(Setup(Player(skills: doze), Enemy(0)));
            kit.Step(3);

            CollectionAssert.AreEqual(new[] { "ActionSkipped actor=0 cause=status_stun", "ActionSkipped actor=0 cause=status_stun" }, kit.Lines(EventType.ActionSkipped));
            Assert.AreEqual(1, kit.Lines(EventType.StatusExpired).Length);
        }

        /// <summary>턴 시작 패시브의 피해가 적의 임계치 패시브를 불러 되받은 기절도 그 턴과 다음 턴을 거른다.</summary>
        [Test]
        public void StunAnsweredBeforeTheAction_AlsoCostsTheNextTurn()
        {
            var poke = Passive("poke", SkillTrigger.OnTurnStart, TargetType.SingleEnemy, new DamageEffect(100, kind: DamageKind.True));
            var back = new SkillDef("back", SkillTrigger.OnHpBelow, TargetType.SingleEnemy, new EffectDef[] { new ApplyStatusEffect(Stun) }, triggerParam: 99);
            var kit = new BattleTestKit(Setup(Player(atk: 100, skills: poke), Enemy(0, skills: back)));
            kit.Step(3);

            CollectionAssert.AreEqual(new[] { "ActionSkipped actor=0 cause=status_stun", "ActionSkipped actor=0 cause=status_stun" }, kit.Lines(EventType.ActionSkipped));
            Assert.AreEqual(1, kit.Lines(EventType.StatusApplied).Length);
        }

        // 스탯 보정

        [Test]
        public void AttackUpAndDown_AddUp()
        {
            var up = BattleDataFile.Statuses["status_atk_mod"];
            var down = BattleDataFile.Statuses["status_atk_down"];
            var skill = Active(1, TargetType.Self, "s", new ApplyStatusEffect(up), new ApplyStatusEffect(down));
            var kit = UseFirstSkill(Setup(Hero(skill), Enemy(0)));

            CollectionAssert.AreEqual(new[] { "before=100 after=120", "before=120 after=100" }, kit.Lines(EventType.StatChanged).Select(line => line.Substring(line.IndexOf("before="))));
            Assert.AreEqual("100 = 100 [] [Buff:0] False", Text(kit.Unit(0).CurrentStats.Breakdown(StatType.Atk)));
        }

        /// <summary>규칙이 붙인 보정과 상태의 보정은 함께 더하고 마지막에 한 번 자른다.</summary>
        [Test]
        public void StatusAndRuleModifiers_AreCutOnceAtTheEnd()
        {
            var skill = Active(1, TargetType.Self, "s", new StatModEffect(new StatChange(StatType.Dodge, ModifierKind.Flat, 50), 3), new StatModEffect(new StatChange(StatType.Dodge, ModifierKind.Flat, -30)));
            var kit = UseFirstSkill(Setup(Hero(skill), Enemy(0)), k => k.On(TriggerType.TurnStart, 0, () => k.Battle.AddModifier(k.Unit(0), Flat(StatType.Dodge, 25))));

            // 상한은 60 이다. 25 + 50 은 60 으로 잘리고 25 + 50 - 30 은 45 다.
            CollectionAssert.AreEqual(new[] { "after=25", "after=60", "after=45" }, kit.Lines(EventType.StatChanged).Select(line => line.Split(' ').Last()));
        }

        /// <summary>스택이 여럿 줄어도 보정은 한 번에 바뀐다. 최대 HP 와 에너지는 잘리고 죽지 않는다.</summary>
        [Test]
        public void ExpiredMaximums_CutHpAndEnergy()
        {
            var tough = StatMod("tough", StatType.Hp, ModifierKind.Percent, 50, RefreshMode.Stack, 2, 1);
            var calm = StatMod("calm", StatType.EnergyMax, ModifierKind.Flat, 2, turns: 1);
            var player = Player(hp: 100, energy: new EnergySetup(2, 2, 0, 0), skills: Opening("s", new ApplyStatusEffect(tough, stacks: 2), new ApplyStatusEffect(calm), new HealEffect(maxHpPercent: 100), new EnergyEffect(2)));
            var kit = Waiting(Setup(player, Enemy(0)));
            Assert.AreEqual("200 4", kit.Unit(0).CurrentHp + " " + kit.Unit(0).Energy);

            kit.Battle.SubmitAction(ActionType.BasicAttack);
            kit.Step();

            CollectionAssert.AreEqual(new[]
            {
                "StatusExpired actor=0 target=0 status=0:tough", "StatChanged actor=0 target=0 stat=Hp before=200 after=100 hp=100",
                "StatusExpired actor=0 target=0 status=1:calm", "StatChanged actor=0 target=0 stat=EnergyMax before=4 after=2", "EnergyChanged actor=0 target=0 amount=-2 energy=2"
            }, kit.Lines().SkipWhile(line => !line.StartsWith("StatusExpired")));
        }

        /// <summary>에너지 상한 버프가 끝나 코스트가 모자라면 스킬은 거절되고, 같은 턴에 다시 받은 행동은 한 번만 실행된다.</summary>
        [Test]
        public void SkillThatBecameTooExpensive_IsRefusedAndTheTurnWaits()
        {
            var calm = StatMod("calm", StatType.EnergyMax, ModifierKind.Flat, 2, turns: 1);
            var player = Player(energy: new EnergySetup(1, 1, 0, 0), skills: new[] { Skill(3), Opening("s", new ApplyStatusEffect(calm), new EnergyEffect(2), new ApplyStatusEffect(Dot("ache"))) });
            var kit = Waiting(Setup(player, Enemy(0)));
            Assert.AreEqual(3, kit.Unit(0).Energy);
            UseNext(kit);

            var events = kit.Battle.State.Events.Count;
            Assert.IsFalse(kit.Battle.SubmitAction(ActionType.Skill, 0));
            Assert.AreEqual(StepResult.WaitingForInput, kit.Step());
            Assert.AreEqual(events, kit.Battle.State.Events.Count);
            Assert.IsTrue(kit.Battle.SubmitAction(ActionType.BasicAttack));
            Assert.IsFalse(kit.Battle.SubmitAction(ActionType.BasicAttack));
            kit.Step();
            Assert.AreEqual(2, kit.PlayerChoices().Length);
            Assert.AreEqual(2, Ticks(kit).Length);
        }

        [Test]
        public void SpeedChange_CountsFromTheNextRound()
        {
            var slow = Active(1, TargetType.SingleEnemy, "s", new StatModEffect(new StatChange(StatType.Spd, ModifierKind.Flat, -5)));
            var kit = Use(Setup(Hero(slow), Enemy(0, spd: 8), Enemy(1, spd: 6)), 0);

            CollectionAssert.AreEqual(new[] { "queue=0,1,2", "queue=0,2,1" }, kit.Lines(EventType.RoundStarted).Select(line => line.Split(' ').Last()));
        }

        // 시한 쉴드

        private static SkillDef Guard(int coef, int? turns) => Active(1, TargetType.Self, "guard", new ShieldEffect(coef, durationTurns: turns));

        private static BattleSetup EnemiesMiss(BattleSetup setup)
        {
            foreach (var enemy in setup.Enemies) enemy.BaseStats = Changed(enemy.BaseStats, (StatType.Accuracy, 0));
            return setup;
        }

        /// <summary>만료는 부여한 양과 남은 쉴드 중 작은 만큼 뺀다.</summary>
        [TestCase(0, "amount=-50 applied=-50 shield=0")]
        [TestCase(30, "amount=-50 applied=-20 shield=0")]
        public void TimedShield_TakesWhatIsLeft(int damage, string expected)
        {
            var kit = Waiting(EnemiesMiss(Setup(Hero(Guard(50, 1)), Enemy(0))), k => k.On(TriggerType.BeforeAction, 1, () =>
            {
                if (damage > 0) k.Battle.DealDamage(new DamageRequest(k.Unit(1), k.Unit(0), DamageKind.True) { FlatDamage = damage });
            }));
            UseNext(kit, 0);
            kit.Battle.SubmitAction(ActionType.BasicAttack);
            kit.Step();

            Assert.AreEqual("ShieldChanged actor=0 target=0 skill=0:guard " + expected, kit.Lines(EventType.ShieldChanged).Last());
            Assert.AreEqual(1, kit.Lines(EventType.StatusExpired).Length);
            Assert.AreEqual(1000, kit.Unit(0).CurrentHp);
        }

        /// <summary>쉴드는 숫자 하나다. 영구 50 과 시한 50 에서 60 을 맞으면 남은 40 이 만료 때 모두 사라진다.</summary>
        [Test]
        public void TimedShield_MayTakeWhatAPermanentShieldLeft()
        {
            var both = Active(1, TargetType.Self, "guard", new ShieldEffect(50), new ShieldEffect(50, durationTurns: 1));
            var kit = Waiting(Setup(Hero(both), Enemy(0, atk: 60)));
            UseNext(kit, 0);
            Assert.AreEqual(40, kit.Unit(0).Shield);
            kit.Battle.SubmitAction(ActionType.BasicAttack);
            kit.Step();

            Assert.AreEqual("amount=-50 applied=-40 shield=0", kit.Lines(EventType.ShieldChanged).Last().Split(new[] { "guard " }, StringSplitOptions.None)[1]);
        }

        [Test]
        public void TimedShields_ExpireOneByOne()
        {
            var both = Active(1, TargetType.Self, "guard", new ShieldEffect(50, durationTurns: 1), new ShieldEffect(30, durationTurns: 2), new ShieldEffect(20));
            var kit = Waiting(EnemiesMiss(Setup(Hero(both), Enemy(0))));
            var left = new List<int>();
            foreach (var skill in new int?[] { 0, null, null, null })
            {
                UseNext(kit, skill);
                left.Add(kit.Unit(0).Shield);
            }

            CollectionAssert.AreEqual(new[] { 100, 50, 20, 20 }, left);
            Assert.AreEqual(2, kit.Lines(EventType.StatusApplied).Length);
        }

        /// <summary>쉴드가 0 이 되면 남은 시한 쉴드도 치워, 나중에 받은 쉴드를 깎지 않는다. 피해로 0 이 되든 앞 쉴드의 만료로 되든 같다.</summary>
        [TestCase(80, 0, "StatusRemoved StatusRemoved")]
        [TestCase(40, 1, "StatusExpired StatusRemoved")]
        public void EmptyShield_ClearsEveryTimedShield(int atk, int turnsBefore, string ends)
        {
            var both = Active(1, TargetType.Self, "guard", new ShieldEffect(50, durationTurns: 1), new ShieldEffect(30, durationTurns: 3));
            var kit = Waiting(Setup(Hero(both, Guard(50, null)), Enemy(0, atk: atk)));
            UseNext(kit, 0);
            for (var turn = 0; turn < turnsBefore; turn++) UseNext(kit);

            Assert.AreEqual(0, kit.Unit(0).Shield);
            Assert.IsEmpty(kit.Unit(0).Statuses);
            CollectionAssert.AreEqual(ends.Split(' '), kit.Lines(EventType.StatusExpired, EventType.StatusRemoved).Select(line => line.Split(' ')[0]));
            Assert.IsTrue(kit.Lines(EventType.StatusRemoved).All(line => line.EndsWith("reason=ShieldBroken")));

            kit.Battle.SubmitAction(ActionType.Skill, 1);
            kit.Step();
            Assert.AreEqual(50, kit.Unit(0).Shield);
        }

        /// <summary>만료로 쉴드가 0 이 되면 이번 턴에 받아 아직 줄지 않는 시한 쉴드까지 그 자리에서 치운다.</summary>
        [Test]
        public void ShieldThatExpiresToZero_ClearsTheRestAtOnce()
        {
            var first = Active(1, TargetType.Self, "a", new ShieldEffect(50, durationTurns: 1));
            var second = Active(1, TargetType.Self, "b", new ShieldEffect(30, durationTurns: 3));
            var kit = Waiting(Setup(Hero(first, second), Enemy(0, atk: 45)));
            UseNext(kit, 0);
            kit.Battle.SubmitAction(ActionType.Skill, 1);
            kit.Step();

            // 5 가 남은 첫 쉴드에 30 을 더해 35. 첫 쉴드가 끝나며 50 까지 뺀다.
            Assert.AreEqual("StatusRemoved actor=0 target=0 status=1:status_shield reason=ShieldBroken", kit.Lines().Last());
        }

        /// <summary>같은 턴에 끝날 쉴드 둘 가운데 앞의 것이 쉴드를 비우면 뒤의 것은 만료가 아니라 치워진 것이다.</summary>
        [Test]
        public void ShieldsEndingTogether_AreEachRemovedOnce()
        {
            var both = Active(1, TargetType.Self, "guard", new ShieldEffect(50, durationTurns: 1), new ShieldEffect(30, durationTurns: 1));
            var kit = Waiting(Setup(Hero(both), Enemy(0, atk: 40)));
            UseNext(kit, 0);
            kit.Battle.SubmitAction(ActionType.BasicAttack);
            kit.Step();

            CollectionAssert.AreEqual(new[]
            {
                "StatusExpired actor=0 target=0 status=0:status_shield",
                "StatusRemoved actor=0 target=0 status=1:status_shield reason=ShieldBroken"
            }, kit.Lines(EventType.StatusExpired, EventType.StatusRemoved));
            Assert.IsFalse(Use(Setup(Hero(Active(1, TargetType.Self, "s", new ShieldEffect(50, durationTurns: 9))), Enemy(0)), 0).Unit(0).Statuses.Single().Def.IsDebuff);
        }

        /// <summary>상한에서 잘린 부여는 더해진 만큼만 세고, 하나도 더하지 못하면 상태가 없다.</summary>
        [Test]
        public void TimedShield_CountsWhatWasReallyAdded()
        {
            var full = Active(1, TargetType.Self, "guard", new ShieldEffect(maxHpPercent: 98), new ShieldEffect(50, durationTurns: 1), new ShieldEffect(50, durationTurns: 1));
            var kit = Waiting(EnemiesMiss(Setup(Hero(full), Enemy(0))));
            UseNext(kit, 0);
            Assert.AreEqual("0:status_shield 1 1 0", Attached(kit, 0));
            UseNext(kit);

            Assert.AreEqual(980, kit.Unit(0).Shield);
        }

        // 정리

        /// <summary>죽으면 붙은 순서로 떼고, 스탯과 쉴드도 그 자리에서 돌아온다. 시한 쉴드도 까닭은 죽음이다.</summary>
        [Test]
        public void Death_RemovesEverythingInOrder()
        {
            var opening = Opening("s", new ApplyStatusEffect(Poison), new ShieldEffect(maxHpPercent: 10, durationTurns: 5), new ShieldEffect(maxHpPercent: 5, durationTurns: 5),
                new StatModEffect(new StatChange(StatType.Def, ModifierKind.Flat, 5)));
            var kit = Waiting(Setup(Hero(), Enemy(0, skills: opening), Enemy(1)), k => k.On(TriggerType.BeforeAction, 0, () => k.Kill(1)));
            kit.Battle.SubmitAction(ActionType.BasicAttack);
            kit.Step();

            CollectionAssert.AreEqual(new[]
            {
                "UnitDied actor=0 target=1",
                "StatusRemoved actor=1 target=1 status=0:status_poison reason=Death",
                "StatusRemoved actor=1 target=1 status=1:status_shield reason=Death",
                "ShieldChanged actor=1 target=1 skill=0:s amount=-100 applied=-100 shield=50",
                "StatusRemoved actor=1 target=1 status=2:status_shield reason=Death",
                "ShieldChanged actor=1 target=1 skill=0:s amount=-50 applied=-50 shield=0",
                "StatusRemoved actor=1 target=1 status=3:status_stat_mod reason=Death",
                "StatChanged actor=1 target=1 stat=Def before=6 after=1",
                "FocusChanged from=1 to=2 reason=Default"
            }, kit.Lines().SkipWhile(line => !line.StartsWith("UnitDied")).Take(9));
            Assert.IsEmpty(kit.Unit(1).Statuses);
        }

        /// <summary>전투가 끝나면 모든 유닛이 비고 BattleEnded 가 마지막이다. BattleEnd 구독은 정리하기 전을 본다.</summary>
        [Test]
        public void BattleEnd_RemovesEverything()
        {
            var opening = Opening("s", new StatModEffect(new StatChange(StatType.Hp, ModifierKind.Percent, 100)), new HealEffect(maxHpPercent: 100), new ShieldEffect(maxHpPercent: 1, durationTurns: 9), new ShieldEffect(maxHpPercent: 1, durationTurns: 9));
            var setup = Setup(Player(hp: 100, skills: opening), Enemy(0, skills: Opening("e", new ApplyStatusEffect(Dot("ache", 1)))));
            setup.Config.MaxRounds = 1;
            var kit = new BattleTestKit(setup);
            var before = "";
            kit.Battle.Subscribe(TriggerType.BattleEnd, (type, unit, source) => before = kit.Unit(0).CurrentHp + " " + kit.Unit(0).Statuses.Count + " " + kit.Unit(1).Statuses.Count);
            while (kit.Step() != StepResult.Ended) { }

            Assert.AreEqual(EndReason.RoundLimit, kit.Battle.State.EndReason);
            Assert.AreEqual("200 3 1", before);
            Assert.AreEqual("100 0", kit.Unit(0).CurrentHp + " " + kit.Unit(0).Shield);
            Assert.IsTrue(kit.Battle.State.Units.All(unit => unit.Statuses.Count == 0));
            CollectionAssert.AreEqual(new[] { "BattleEnd", "BattleEnd", "BattleEnd", "BattleEnd" }, kit.Lines(EventType.StatusRemoved).Select(line => line.Split('=').Last()));
            Assert.AreEqual(EventType.BattleEnded, kit.EventTypes().Last());
        }

        [Test]
        public void BattleEnd_ClearsUnitsInOrder()
        {
            var ache = Opening("s", new ApplyStatusEffect(Dot("ache")));
            var setup = Setup(Player(skills: ache), Enemy(0, skills: ache), Enemy(1, skills: ache));
            setup.Config.MaxRounds = 1;
            var kit = new BattleTestKit(setup);
            while (kit.Step() != StepResult.Ended) { }

            CollectionAssert.AreEqual(new int?[] { 0, 1, 2 }, kit.Battle.State.Events.Where(e => e.Type == EventType.StatusRemoved).Select(e => e.TargetId));
        }

        [Test]
        public void LogText_ShowsImmunity()
        {
            var enemy = Enemy(0);
            enemy.ImmuneCategories.AddRange(new[] { StatusCategory.Control, StatusCategory.Dot });
            var kit = new BattleTestKit(Setup(Player(), enemy));

            var lines = BattleLogText.Write(kit.Battle.State).Split('\n');
            StringAssert.Contains(" immune=Control,Dot", lines.Single(line => line.StartsWith("unit 1 ")));
            StringAssert.DoesNotContain("immune", lines.Single(line => line.StartsWith("unit 0 ")));
        }
    }
}
