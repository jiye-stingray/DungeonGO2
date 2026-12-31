using System;
using System.Collections.Generic;
using System.Linq;
using DungeonGO2.Battle;
using NUnit.Framework;
using static DungeonGO2.Tests.EditMode.Battle.BattleTestKit;

namespace DungeonGO2.Tests.EditMode.Battle
{
    /// <summary>스킬의 효과. 플레이어는 유닛 0 이고 첫 턴에 0 번 스킬을 쓴다.</summary>
    public class BattleSkillEffectTests
    {
        private static UnitSetup Hero(SkillDef skill, int hp = 1000, int atk = 100, params (StatType Stat, StatNumber Value)[] changes)
        {
            var player = Player(hp, atk, 10, new EnergySetup(3, 3, 0, 0), skill);
            player.BaseStats = Changed(player.BaseStats, changes);
            return player;
        }

        private static BattleTestKit Use(SkillDef skill, params UnitSetup[] enemies) => UseFirstSkill(Setup(Hero(skill), enemies.Length == 0 ? new[] { Enemy(0) } : enemies));

        // 회복: 내림(기준 × (1 + HealPower/100))
        [TestCase(100, "100", null, "20", 500, "amount=120 applied=120 hp=620")]
        [TestCase(33, "33.3", null, "15.5", 500, "amount=12 applied=12 hp=512")]
        [TestCase(100, null, "12.5", "0", 500, "amount=125 applied=125 hp=625")]
        [TestCase(100, "100", null, "20", 950, "amount=120 applied=50 hp=1000")]
        [TestCase(100, "100", null, "20", 1000, "amount=120 applied=0 hp=1000")]
        [TestCase(1, "50", null, "0", 500, "amount=0 applied=0 hp=500")]
        public void Heal_FollowsTheFormula(int atk, string coef, string maxHp, string power, int hp, string expected)
        {
            var effect = new HealEffect(coef == null ? (StatNumber?)null : Number(coef), maxHp == null ? (StatNumber?)null : Number(maxHp));
            var setup = Setup(Hero(Active(1, TargetType.Self, "heal", effect), 1000, atk, (StatType.HealPower, Number(power)), (StatType.ShieldPower, 300)), Enemy(0));

            var kit = UseFirstSkill(setup, k => k.On(TriggerType.BeforeAction, 0, () => { if (hp < 1000) k.DealPiercing(0, 1000 - hp, 1); }));

            CollectionAssert.AreEqual(new[] { "Healed actor=0 target=0 skill=0:heal " + expected }, kit.Lines(EventType.Healed));
            StringAssert.EndsWith("hp=" + kit.Unit(0).CurrentHp, expected);
        }

        [Test]
        public void Heal_UsesTheHealPowerOfTheMoment()
        {
            var kit = Use(Active(1, TargetType.Self, "s", new StatModEffect(StatType.HealPower, ModifierKind.Flat, 20), new HealEffect(100)));

            StringAssert.Contains("amount=120 ", kit.Lines(EventType.Healed).Single());
        }

        // 쉴드: 내림(기준 × (1 + ShieldPower/100)). 상한은 최대 HP
        [TestCase("60", null, 0, "amount=75 applied=75 shield=75")]
        [TestCase("60", null, 60, "amount=75 applied=75 shield=135")]
        [TestCase("60", null, 990, "amount=75 applied=10 shield=1000")]
        [TestCase(null, "13.4", 0, "amount=167 applied=167 shield=167")]
        public void Shield_FollowsTheFormula(string coef, string maxHp, int before, string expected)
        {
            // 시작 쉴드에도 ShieldPower 25 가 곱해진다.
            var effect = new ShieldEffect(coef == null ? (StatNumber?)null : Number(coef), maxHp == null ? (StatNumber?)null : Number(maxHp));
            var opening = before == 0 ? null : new SkillSetup(Passive(SkillTrigger.OnBattleStart, TargetType.Self, new ShieldEffect(maxHpPercent: Tenths(before * 8 / 10))), SkillSource.Run);
            var player = Hero(Active(1, TargetType.Self, "guard", effect), 1000, 100, (StatType.ShieldPower, 25), (StatType.HealPower, 300));
            if (opening != null) player.Skills.Add(opening);

            var kit = UseFirstSkill(Setup(player, Enemy(0)));

            Assert.AreEqual("ShieldChanged actor=0 target=0 skill=0:guard " + expected, kit.Lines(EventType.ShieldChanged).Last());
            StringAssert.EndsWith("shield=" + kit.Unit(0).Shield, expected);
        }

        [Test]
        public void ShieldOverTheCap_IsKeptAndNotAdded()
        {
            var player = Hero(Active(1, TargetType.Self, "guard", new StatModEffect(StatType.Hp, ModifierKind.Percent, -50), new ShieldEffect(75)));
            player.Skills.Add(new SkillSetup(Passive(SkillTrigger.OnBattleStart, TargetType.Self, new ShieldEffect(maxHpPercent: 100)), SkillSource.Run));

            var kit = UseFirstSkill(Setup(player, Enemy(0)));

            Assert.AreEqual(500, kit.Unit(0).MaxHp);
            Assert.AreEqual("ShieldChanged actor=0 target=0 skill=0:guard amount=75 applied=0 shield=1000", kit.Lines(EventType.ShieldChanged).Last());
        }

        [Test]
        public void HugeAmounts_StopAtTheLargestInt()
        {
            var skill = Active(1, TargetType.Self, "s", new ShieldEffect(maxHpPercent: 100), new ShieldEffect(maxHpPercent: 100), new HealEffect(10000));
            var setup = Setup(Hero(skill, int.MaxValue, int.MaxValue, (StatType.ShieldPower, 100)), Enemy(0));

            var kit = UseFirstSkill(setup, k => k.On(TriggerType.BeforeAction, 0, () => k.DealPiercing(0, 7, 1)));

            CollectionAssert.AreEqual(
                new[]
                {
                    "ShieldChanged actor=0 target=0 skill=0:s amount=2147483647 applied=2147483647 shield=2147483647",
                    "ShieldChanged actor=0 target=0 skill=0:s amount=2147483647 applied=0 shield=2147483647",
                    "Healed actor=0 target=0 skill=0:s amount=2147483647 applied=7 hp=2147483647"
                },
                kit.Lines(EventType.ShieldChanged, EventType.Healed));
        }

        [Test]
        public void Shield_TakesDamageBeforeHp()
        {
            var kit = UseFirstSkill(Setup(Hero(Active(1, TargetType.Self, "guard", new ShieldEffect(75))), Enemy(0, atk: 30), Enemy(1, atk: 60)));
            kit.Step(2);

            Assert.AreEqual(985, kit.Unit(0).CurrentHp);
            Assert.AreEqual(0, kit.Unit(0).Shield);
            CollectionAssert.AreEqual(new[] { EventType.Damaged, EventType.ShieldBroken, EventType.Damaged },
                kit.EventTypes().Where(type => type == EventType.Damaged || type == EventType.ShieldBroken));
        }

        /// <summary>앞 효과가 올린 스탯은 같은 스킬의 뒤 효과부터 든다.</summary>
        [Test]
        public void Effects_RunInOrder_AndUseTheLatestStats()
        {
            var kit = Use(Active(1, TargetType.SingleEnemy, "s",
                new DamageEffect(100),
                new StatModEffect(StatType.Atk, ModifierKind.Percent, 50, targetType: TargetType.Self),
                new StatModEffect(StatType.HealPower, ModifierKind.Flat, 20, targetType: TargetType.Self),
                new DamageEffect(100),
                new ShieldEffect(10, targetType: TargetType.Self),
                new EnergyEffect(1, TargetType.Self)));

            CollectionAssert.AreEqual(new[] { 900, 750 }, Damages(kit).Select(hit => hit.TargetHpAfter));
            CollectionAssert.AreEqual(
                new[]
                {
                    EventType.ActionChosen, EventType.TargetsResolved, EventType.Damaged, EventType.TargetsResolved, EventType.StatChanged, EventType.TargetsResolved,
                    EventType.StatChanged, EventType.Damaged, EventType.TargetsResolved, EventType.ShieldChanged, EventType.TargetsResolved, EventType.EnergyChanged
                },
                kit.EventTypes().Skip(3));
            Assert.AreEqual(15, kit.Unit(0).Shield);
            Assert.AreEqual(3, kit.Unit(0).Energy);
        }

        private static DamageResult[] Damages(BattleTestKit kit) => kit.Battle.State.Events.Select(e => e.Payload).OfType<DamageResult>().ToArray();

        private static int?[] Targets(BattleTestKit kit, EventType type) => kit.Battle.State.Events.Where(e => e.Type == type).Select(e => e.TargetId).ToArray();

        [Test]
        public void EveryHit_IsJudgedAlone()
        {
            var next = 0;
            var setup = Setup(Hero(Skill(1, hits: 3)), Enemy(0));
            setup.Player.BaseStats = Changed(setup.Player.BaseStats, (StatType.CritRate, 50), (StatType.Accuracy, 50));
            setup.Config.Damage = Damage(5);
            var kit = UseFirstSkill(setup, k => k.On(TriggerType.AfterAction, 0, () => next = k.Battle.Roll(0, 1000000)));

            var hits = Damages(kit);
            Assert.AreEqual(3, hits.Length);
            // 빗나간 히트는 난수를 하나, 맞은 히트는 셋 쓴다.
            Assert.AreEqual(RollAfter(1, hits.Sum(hit => hit.IsMiss ? 1 : 3)), next);
            Assert.Greater(hits.Select(hit => hit.IsMiss + " " + hit.FinalDamage).Distinct().Count(), 1);
        }

        [Test]
        public void TargetThatDiesEarly_EndsItsHitsAndSkipsOnlyItsEffects()
        {
            var skill = Active(1, TargetType.SingleEnemy, "s", new DamageEffect(100, 3), new StatModEffect(StatType.Def, ModifierKind.Flat, 5),
                new ApplyStatusEffect("status_burn"), new ShieldEffect(10, targetType: TargetType.Self));
            var kit = Use(skill, Enemy(0, hp: 200), Enemy(1));

            CollectionAssert.AreEqual(new int?[] { 1, 1 }, Targets(kit, EventType.Damaged));
            Assert.IsEmpty(kit.Lines(EventType.StatChanged));
            Assert.AreEqual(0, kit.Log.Count(line => line.StartsWith("ApplyStatus")));
            Assert.AreEqual(10, kit.Unit(0).Shield);
            Assert.AreEqual(1000, kit.Unit(2).CurrentHp);
        }

        [Test]
        public void EffectWithItsOwnTarget_PicksInItsTurn()
        {
            // 첫 효과가 1 번을 죽인 뒤에 두 번째 효과가 다시 고른다.
            var skill = Active(1, TargetType.SingleEnemy, "s", new DamageEffect(100), new DamageEffect(50, targetType: TargetType.SingleEnemy),
                new DamageEffect(10, targetType: TargetType.AllEnemies));
            var kit = Use(skill, Enemy(0, hp: 100), Enemy(1), Enemy(2));

            CollectionAssert.AreEqual(new int?[] { 1, 2, 2, 3 }, Targets(kit, EventType.Damaged));
            CollectionAssert.AreEqual(new[] { "1", "2", "2,3" }, kit.Resolved().Select(resolved => string.Join(",", resolved.ResolvedIds)));
        }

        [Test]
        public void LowestHp_MovesOnBetweenHits()
        {
            var kit = Use(Skill(1, TargetType.LowestHpEnemy, hits: 3), Enemy(0, hp: 250), Enemy(1, hp: 90), Enemy(2, hp: 100));

            CollectionAssert.AreEqual(new int?[] { 2, 3, 1 }, Targets(kit, EventType.Damaged));
        }

        /// <summary>무작위 여러 번 뒤의 부여는 마지막으로 때린 적에게 간다. 피해 효과가 또 오면 다음 히트로 이어 센다.</summary>
        [Test]
        public void RandomHits_PassTheLastTargetOn()
        {
            var moved = 0;
            for (var seed = 1; seed <= 30; seed++)
            {
                var skill = Active(1, TargetType.RandomEnemy, "s", new DamageEffect(10, 2), new ApplyStatusEffect("status_burn"), new DamageEffect(10));
                var setup = Setup(Hero(skill), Enemy(0), Enemy(1), Enemy(2));
                setup.Seed = seed;
                var picked = 0;
                var kit = UseFirstSkill(setup, k => k.Rules.OnFilterTargets = (battle, actor) => picked += actor.UnitId == 0 ? 1 : 0);

                var hit = Targets(kit, EventType.Damaged);
                CollectionAssert.Contains(kit.Log, "ApplyStatus " + hit[1]);
                Assert.AreEqual(3, hit.Length);
                Assert.AreEqual(3, picked);
                if (hit[0] != hit[1]) moved++;
            }

            Assert.Greater(moved, 0);
        }

        [Test]
        public void AttackerThatDies_StopsItsHitsAndEffects()
        {
            var slam = Active(1, TargetType.SingleEnemy, "slam", new DamageEffect(100, 3), new ShieldEffect(100, targetType: TargetType.Self));
            var counter = new SkillDef("counter", SkillTrigger.OnHitTaken, TargetType.Attacker, new[] { new DamageEffect(100) }, maxTriggersPerTurn: 9);
            var kit = new BattleTestKit(Setup(Player(atk: 100, spd: 1, skills: counter),
                Enemy(0, hp: 200, atk: 10, unitType: UnitType.Boss, energy: new EnergySetup(3, 1, 0, 0), skills: slam), Enemy(1)));

            kit.Step();

            CollectionAssert.AreEqual(new int?[] { 0, 1, 0, 1 }, Targets(kit, EventType.Damaged));
            Assert.IsFalse(kit.Unit(1).IsAlive);
            Assert.AreEqual(980, kit.Unit(0).CurrentHp);
            Assert.IsEmpty(kit.Lines(EventType.ShieldChanged));
        }

        /// <summary>반격에 죽은 유닛은 다음 히트의 대상도, 다음 효과의 대상도 고르지 않는다.</summary>
        [Test]
        public void AttackerThatDies_PicksNoMoreTargets()
        {
            var next = 0;
            var slam = Active(1, TargetType.RandomEnemy, "slam", new DamageEffect(100, 3), new ShieldEffect(100, targetType: TargetType.Self));
            var counter = new SkillDef("counter", SkillTrigger.OnHitTaken, TargetType.Attacker, new[] { new DamageEffect(100) });
            var kit = new BattleTestKit(Setup(Player(atk: 100, spd: 1, skills: counter),
                Enemy(0, hp: 50, unitType: UnitType.Boss, energy: new EnergySetup(3, 1, 0, 0), skills: slam), Enemy(1)));
            kit.On(TriggerType.AfterAction, 1, () => next = kit.Battle.Roll(0, 1000000));
            kit.Step();

            CollectionAssert.AreEqual(new[] { TargetType.RandomEnemy, TargetType.Attacker }, kit.Resolved().Select(resolved => resolved.TargetType));
            // 대상 하나, 판정 셋, 반격의 확률 하나와 판정 셋
            Assert.AreEqual(RollAfter(1, 8), next);
        }

        [Test]
        public void EffectOfAPassive_MayNameTheAttacker()
        {
            var back = new SkillDef("back", SkillTrigger.OnHitTaken, TargetType.Self, new EffectDef[] { new ShieldEffect(10), new DamageEffect(10, targetType: TargetType.Attacker) });
            var kit = new BattleTestKit(Setup(Player(atk: 100, spd: 1, skills: back), Enemy(0)));
            kit.Step();

            Assert.AreEqual(990, kit.Unit(1).CurrentHp);
        }

        [Test]
        public void EffectsOfAPassive_ShareItsTarget()
        {
            var passive = Passive(SkillTrigger.OnTurnStart, TargetType.RandomEnemy, new DamageEffect(10), new StatModEffect(StatType.Spd, ModifierKind.Flat, -1));
            var kit = new BattleTestKit(Setup(Player(atk: 100, skills: passive), Enemy(0), Enemy(1), Enemy(2)));
            kit.Step();

            Assert.AreEqual(1, kit.Resolved().Count(resolved => resolved.TargetType == TargetType.RandomEnemy));
            Assert.AreEqual(Targets(kit, EventType.Damaged)[0], Targets(kit, EventType.StatChanged)[0]);
        }

        [Test]
        public void DamageOptions_ReachTheCalculation()
        {
            var skill = Active(1, TargetType.SingleEnemy, "s", new DamageEffect(100, unavoidable: true, ignoreDefensePercent: 50, piercesShield: true), new DamageEffect(20, kind: DamageKind.True));
            var setup = Setup(Hero(skill), Enemy(0));
            setup.Player.BaseStats = Changed(setup.Player.BaseStats, (StatType.Accuracy, 0), (StatType.DmgDealt, 0));
            setup.Enemies[0].BaseStats = Changed(setup.Enemies[0].BaseStats, (StatType.Def, 100));
            GiveShield(setup.Enemies[0], 100);

            var kit = UseFirstSkill(setup);

            // 방어 100 의 절반만 막는다: 100 × 100/150. 고정 피해는 쉴드가 막는다.
            CollectionAssert.AreEqual(new[] { "Skill 66 0 934", "True 20 20 934" },
                Damages(kit).Select(hit => string.Join(" ", hit.Kind, hit.FinalDamage, hit.ShieldAbsorbed, hit.TargetHpAfter)));
        }

        [Test]
        public void EffectsAfterAMiss_StillRun()
        {
            var skill = Active(1, TargetType.SingleEnemy, "s", new DamageEffect(100), new ApplyStatusEffect("status_burn"), new ShieldEffect(10, targetType: TargetType.Self));
            var kit = UseFirstSkill(WithZeroAccuracy(Setup(Hero(skill), Enemy(0))));

            Assert.AreEqual(1, kit.Lines(EventType.Miss).Length);
            Assert.AreEqual(1, kit.Count("ApplyStatus 1"));
            Assert.AreEqual(10, kit.Unit(0).Shield);
        }

        [TestCase(1, 1, "amount=1 energy=2")]
        [TestCase(1, 9, "amount=2 energy=3")]
        [TestCase(1, -9, "amount=-1 energy=0")]
        public void Energy_StaysBetweenZeroAndMax(int before, int amount, string expected)
        {
            var player = Hero(Active(3, TargetType.Self, "s", new EnergyEffect(before), new EnergyEffect(amount)));

            var kit = UseFirstSkill(Setup(player, Enemy(0)));

            Assert.AreEqual("EnergyChanged actor=0 target=0 " + expected, kit.Lines(EventType.EnergyChanged).Last());
        }

        [Test]
        public void Energy_DoesNothingToAUnitWithoutEnergy()
        {
            var kit = Use(Active(1, TargetType.SingleEnemy, "s", new EnergyEffect(1)));

            Assert.IsEmpty(kit.Lines(EventType.EnergyChanged));
            Assert.IsNull(kit.Unit(1).Energy);
        }

        [Test]
        public void StatMod_StopsAtMaxStacksPerSkill()
        {
            EffectDef Buff() => new StatModEffect(StatType.SkillDmg, ModifierKind.Flat, 15, 3);
            var player = Hero(Active(1, TargetType.Self, "a", Buff(), Buff(), Buff(), Buff()));
            player.Skills.Add(new SkillSetup(Passive("b", SkillTrigger.OnAfterAction, TargetType.Self, Buff()), SkillSource.Run));

            var kit = UseFirstSkill(Setup(player, Enemy(0)));

            CollectionAssert.AreEqual(new[] { "after=15", "after=30", "after=45", "after=60" }, kit.Lines(EventType.StatChanged).Select(line => line.Split(' ').Last()));
        }

        [Test]
        public void StatModOnAnEnemy_LowersItUntilTheBattleEnds()
        {
            var kit = Use(Active(1, TargetType.AllEnemies, "s", new StatModEffect(StatType.Atk, ModifierKind.Flat, -10)), Enemy(0, atk: 30), Enemy(1, atk: 30));
            kit.Step(2);

            Assert.AreEqual(960, kit.Unit(0).CurrentHp);
        }

        [TestCase(29, 1)]
        [TestCase(30, 0)]
        public void StatusChance_SucceedsBelowThePercent(int roll, int calls)
        {
            var given = new List<string>();
            var setup = Setup(Hero(Active(1, TargetType.SingleEnemy, "s", new ApplyStatusEffect("status_burn", 30, 2, 3))), Enemy(0));
            setup.Seed = SeedRolling(roll);

            var kit = UseFirstSkill(setup, k => k.Rules.OnApplyStatus = (owner, target, skill, effect) =>
                given.Add(string.Join(" ", owner.UnitId, target.UnitId, skill.Def.Id, effect.StatusId, effect.Stacks, effect.DurationTurns)));

            CollectionAssert.AreEqual(Enumerable.Repeat("0 1 s status_burn 2 3", calls), given);
            Assert.AreEqual(1000, kit.Unit(1).CurrentHp);
        }

        [TestCase(0, 0)]
        [TestCase(100, 3)]
        public void StatusChance_IsRolledForEveryLivingTarget(int chance, int calls)
        {
            var next = 0;
            var setup = Setup(Hero(Active(1, TargetType.AllEnemies, "s", new ApplyStatusEffect("status_burn", chance))), Enemy(0), Enemy(1), Enemy(2));

            var kit = UseFirstSkill(setup, k => k.On(TriggerType.AfterAction, 0, () => next = k.Battle.Roll(0, 1000000)));

            Assert.AreEqual(calls, kit.Log.Count(line => line.StartsWith("ApplyStatus")));
            Assert.AreEqual(RollAfter(1, 3), next);
        }

        /// <summary>때릴 대상이 없으면 남은 히트를 세지 않는다.</summary>
        [MaxTime(5000)]
        [TestCase(TargetType.SingleEnemy)]
        [TestCase(TargetType.AllEnemies)]
        [TestCase(TargetType.RandomEnemy)]
        [TestCase(TargetType.LowestHpEnemy)]
        public void Hits_StopWhenNoTargetIsLeft(TargetType type)
        {
            var kit = Use(Active(1, type, "s", new DamageEffect(10000, int.MaxValue)), Enemy(0));

            Assert.AreEqual(1, kit.EventTypes().Count(e => e == EventType.Damaged));
            Assert.AreEqual(Result.Win, kit.Battle.State.Result);
        }

        /// <summary>첫 히트의 대상이 앞 효과로 죽었어도, 다시 고르는 타입은 다음 히트에서 다른 적을 때린다.</summary>
        [TestCase(TargetType.LowestHpEnemy, 1)]
        [TestCase(TargetType.RandomEnemy, 1)]
        [TestCase(TargetType.SingleEnemy, 0)]
        public void Hits_GoOnWhenOnlyTheFirstTargetIsDead(TargetType type, int landed)
        {
            var skill = Active(1, type, "s", new ApplyStatusEffect("status_burn"), new DamageEffect(10, 2));
            var kit = UseFirstSkill(Setup(Hero(skill), Enemy(0), Enemy(1)), k => k.Rules.OnApplyStatus = (owner, target, _, effect) => k.Kill(target.UnitId));

            Assert.AreEqual(landed, kit.Battle.State.Units.Count(unit => unit.IsAlive && unit.CurrentHp < unit.MaxHp));
        }

        [Test]
        public void StatusRule_MayChangeTheBattle()
        {
            var next = 0;
            var skill = Active(1, TargetType.AllEnemies, "s", new ApplyStatusEffect("status_burn"), new ShieldEffect(10, targetType: TargetType.Self));
            var kit = UseFirstSkill(Setup(Hero(skill), Enemy(0), Enemy(1), Enemy(2)), k =>
            {
                k.Rules.OnApplyStatus = (owner, target, _, effect) =>
                {
                    if (target.UnitId == 1) k.Kill(2);
                };
                k.On(TriggerType.AfterAction, 0, () => next = k.Battle.Roll(0, 1000000));
            });

            // 앞의 부여가 죽인 유닛은 부르지도, 확률을 굴리지도 않는다. 그 뒤의 유닛은 이어진다.
            CollectionAssert.AreEqual(new[] { "ApplyStatus 1", "ApplyStatus 3" }, kit.Log.Where(line => line.StartsWith("ApplyStatus")));
            Assert.AreEqual(RollAfter(1, 2), next);
            Assert.AreEqual(10, kit.Unit(0).Shield);
        }

        [Test]
        public void StatusRuleThatThrows_StopsTheBattle()
        {
            var kit = Waiting(Setup(Hero(Active(1, TargetType.SingleEnemy, "s", new ApplyStatusEffect("status_burn"))), Enemy(0)),
                k => k.Rules.OnApplyStatus = (owner, target, skill, effect) => throw new NotSupportedException());
            kit.Battle.SubmitAction(ActionType.Skill, 0);

            Assert.Throws<NotSupportedException>(() => kit.Step());
            Assert.Throws<InvalidOperationException>(() => kit.Step());
        }

        [Test]
        public void StatusRuleThatThrows_StopsTheBattleEvenWhenSwallowed()
        {
            var passive = Passive(SkillTrigger.OnHitTaken, TargetType.Self, new ApplyStatusEffect("status_burn"));
            var kit = new BattleTestKit(Setup(Player(spd: 1, skills: passive), Enemy(0)));
            kit.Rules.OnApplyStatus = (owner, target, skill, effect) => throw new NotSupportedException();
            kit.On(TriggerType.BeforeAction, 1, () => Assert.Throws<NotSupportedException>(() => kit.DealPiercing(0, 1, 1)));

            Assert.Throws<InvalidOperationException>(() => kit.Step());
        }

        [Test]
        public void WinningHit_StillFinishesTheSkill()
        {
            var kit = Use(Active(1, TargetType.SingleEnemy, "s", new DamageEffect(100), new ShieldEffect(10, targetType: TargetType.Self)), Enemy(0, hp: 100));

            Assert.AreEqual(Result.Win, kit.Battle.State.Result);
            Assert.AreEqual(10, kit.Unit(0).Shield);
        }
    }
}
