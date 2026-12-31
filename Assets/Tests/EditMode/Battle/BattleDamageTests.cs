using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using DungeonGO2.Battle;
using NUnit.Framework;
using static DungeonGO2.Tests.EditMode.Battle.BattleTestKit;

namespace DungeonGO2.Tests.EditMode.Battle
{
    /// <summary>피해 하나의 단계, 종류, 난수, 표시, 피격 시, 거절.</summary>
    public class BattleDamageTests
    {
        /// <summary>
        /// 치명타 확정 플레이어(유닛 0)가 HP 500 인 적(유닛 1)을 전투가 시작할 때 계수 150 의 스킬 피해로 한 번 친다.
        /// 값을 바꿔 넣고 Deal() 을 부른다.
        /// </summary>
        private sealed class Example
        {
            public readonly BattleSetup Setup;
            public DamageKind Kind = DamageKind.Skill;
            public Action<DamageRequest> Options = request => request.CoefPercent = 150;
            public BattleTestKit Kit;
            /// <summary>피해 바로 뒤에 뽑은 난수.</summary>
            public int NextRoll;

            public Example()
            {
                Setup = BattleTestKit.Setup(Player(atk: 100), Enemy(0, hp: 500));
                Attacker((StatType.CritRate, 100), (StatType.DmgDealt, 10), (StatType.SkillDmg, 20));
                Target((StatType.Def, 50), (StatType.DmgTaken, -20));
            }

            public Example Attacker(params (StatType, StatNumber)[] changes)
            {
                Setup.Player.BaseStats = Changed(Setup.Player.BaseStats, changes);
                return this;
            }

            public Example Target(params (StatType, StatNumber)[] changes)
            {
                Setup.Enemies[0].BaseStats = Changed(Setup.Enemies[0].BaseStats, changes);
                return this;
            }

            public DamageResult Deal()
            {
                DamageResult result = null;
                Kit = new BattleTestKit(Setup);
                Kit.Battle.Subscribe(TriggerType.HitTaken, (trigger, unit, source) => Kit.Log.Add(trigger + " " + unit.UnitId + " by " + source.UnitId));
                Kit.Battle.Subscribe(TriggerType.BattleStart, (trigger, unit, source) =>
                {
                    var request = new DamageRequest(Kit.Unit(0), Kit.Unit(1), Kind);
                    Options(request);
                    result = Kit.Battle.DealDamage(request);
                    if (Kit.Battle.State.Result == Result.None) NextRoll = Kit.Battle.Roll(0, 1000000);
                });
                Kit.Battle.Subscribe(TriggerType.RoundStart, (trigger, unit, source) => Kit.Kill(0));
                Kit.Step();
                return result;
            }
        }

        private static string Steps(DamageResult result)
        {
            return result.BaseDamage + " " + result.AfterDefense + " " + result.AfterBonus + " " + result.AfterCrit;
        }

        private static string Layers(DamageResult result)
        {
            return string.Join(" ", result.Layers.OrderBy(layer => layer.Key).Select(layer => layer.Key + ":" + layer.Value));
        }

        /// <summary>이어서 뽑는 난수가 matches 를 채우는 첫 시드.</summary>
        private static int SeedWhere(Func<BattleRandom, bool> matches)
        {
            return Enumerable.Range(1, 1000000).First(seed => matches(new BattleRandom(seed)));
        }

        private static int RollAfter(int seed, int used)
        {
            var random = new BattleRandom(seed);
            for (var i = 0; i < used; i++) random.Next();
            return random.Range(0, 1000000);
        }

        [TestCase(30, false, "0", 156, 30, 374, "150 100 104 156")]
        [TestCase(30, true, "0", 156, 0, 344, "150 100 104 156")]
        [TestCase(156, false, "0", 156, 156, 500, "150 100 104 156")]
        [TestCase(157, false, "0", 156, 156, 500, "150 100 104 156")]
        [TestCase(0, false, "50", 187, 0, 313, "150 120 124.8 187.2")]
        [TestCase(0, false, "100", 234, 0, 266, "150 150 156 234")]
        [TestCase(0, false, "33.3", 175, 0, 325, "150 112.4 116.9 175.4")]
        public void Example_WithOptions(int shield, bool pierces, string ignoreDefense, int damage, int absorbed, int hp, string steps)
        {
            var example = new Example();
            example.Setup.Enemies[0].InitialShield = shield;
            example.Options = request =>
            {
                request.CoefPercent = 150;
                request.PiercesShield = pierces;
                request.IgnoreDefensePercent = Number(ignoreDefense);
            };

            var result = example.Deal();

            Assert.IsFalse(result.IsMiss);
            Assert.IsTrue(result.IsCrit);
            Assert.AreEqual(DamageKind.Skill, result.Kind);
            Assert.AreEqual(damage, result.FinalDamage);
            Assert.AreEqual(absorbed, result.ShieldAbsorbed);
            Assert.AreEqual(damage - absorbed, result.HpDamage);
            Assert.AreEqual(hp, result.TargetHpAfter);
            Assert.AreEqual(steps, Steps(result));

            var target = example.Kit.Unit(1);
            Assert.AreEqual(hp, target.CurrentHp);
            Assert.AreEqual(shield - absorbed, target.Shield);
            var events = example.Kit.Battle.State.Events.Where(e => e.TargetId == 1).ToArray();
            CollectionAssert.AreEqual(
                shield > 0 && shield == absorbed ? new[] { EventType.ShieldBroken, EventType.Damaged } : new[] { EventType.Damaged },
                events.Select(e => e.Type));
            Assert.AreSame(result, events.Last().Payload);
            Assert.AreEqual(1, example.Kit.Count("HitTaken 1 by 0"));
        }

        [Test]
        public void Example_LogShowsEveryStep()
        {
            var example = new Example();
            example.Setup.Player = Player(atk: 100, energy: new EnergySetup(3, 0, 0, 0), skills: Skill(2, coefPercent: 150, id: "skill_fireball"));
            example.Attacker((StatType.CritRate, 100), (StatType.DmgDealt, 10), (StatType.SkillDmg, 20));
            example.Setup.Enemies[0].InitialShield = 30;
            example.Options = request =>
            {
                request.CoefPercent = 150;
                request.Skill = request.Attacker.Skills[0];
            };

            Assert.AreEqual(0, example.Deal().SkillInstanceId);

            var log = BattleLogText.Write(example.Kit.Battle.State);
            StringAssert.Contains("\nunit 1 Enemy Normal mon_slime_01 slot=0 hp=500 atk=1 spd=5 shield=30\n", log);
            StringAssert.Contains(
                "\n2 ShieldBroken actor=0 target=1\n" +
                "3 Damaged actor=0 target=1 kind=Skill skill=0:skill_fireball damage=156 crit=True absorbed=30 hpDamage=126 hp=374 " +
                "steps=base:150,defense:100,bonus:104,crit:156 layers=Defense:66.7,Attacker:130,Target:80,Crit:150,Variance:100\n", log);
        }

        [Test]
        public void IgnoreDefenseAndPierceShield_WorkTogether()
        {
            var example = new Example();
            example.Setup.Enemies[0].InitialShield = 30;
            example.Options = request =>
            {
                request.CoefPercent = 150;
                request.IgnoreDefensePercent = 50;
                request.PiercesShield = true;
            };

            Assert.AreEqual(187, example.Deal().FinalDamage);
            Assert.AreEqual(313, example.Kit.Unit(1).CurrentHp);
            Assert.AreEqual(30, example.Kit.Unit(1).Shield);
            CollectionAssert.DoesNotContain(example.Kit.EventTypes(), EventType.ShieldBroken);
        }

        [TestCase("50", 117, "50")]
        [TestCase("100", 156, "66.7")]
        [TestCase("12.5", 46, "20")]
        public void DefenseConstant_ComesFromTheConfig(string constant, int damage, string layer)
        {
            var example = new Example();
            example.Setup.Config.Damage = new DamageConfig(Number(constant), 1, 0);

            var result = example.Deal();

            Assert.AreEqual(damage, result.FinalDamage);
            Assert.AreEqual(layer, result.Layers[DamageLayer.Defense].ToString());
        }

        [Test]
        public void CritDmg_IsTheCritLayer()
        {
            Assert.AreEqual(520, new Example().Attacker((StatType.CritDmg, 500)).Deal().FinalDamage);
        }

        [Test]
        public void NoCrit_UsesOne()
        {
            var result = new Example().Attacker((StatType.CritRate, 0)).Deal();

            Assert.IsFalse(result.IsCrit);
            Assert.AreEqual(104, result.FinalDamage);
            Assert.AreEqual("150 100 104 104", Steps(result));
            Assert.AreEqual("Defense:66.7 Attacker:130 Target:80 Crit:100 Variance:100", Layers(result));
        }

        [Test]
        public void LastStep_ShowsTheDamageItIsCutTo()
        {
            var result = new Example().Attacker((StatType.DmgDealt, 30), (StatType.SkillDmg, 0)).Target((StatType.DmgTaken, -10)).Deal();

            Assert.AreEqual("150 100 117 175.5", Steps(result));
            Assert.AreEqual(175, result.FinalDamage);
        }

        [Test]
        public void Basic_UsesTheGivenCoef()
        {
            // 100 × 1.5 × 100/150 × 1.1 × 0.8 × 1.5
            Assert.AreEqual(132, new Example { Kind = DamageKind.Basic }.Deal().FinalDamage);
        }

        [Test]
        public void Basic_AddsBasicDmgOnly()
        {
            var example = new Example { Kind = DamageKind.Basic, Options = request => { } }.Attacker((StatType.CritRate, 0));

            var plain = example.Deal();
            Assert.AreEqual(58, plain.FinalDamage);
            Assert.AreEqual("100 66.6 58.6 58.6", Steps(plain));
            Assert.AreEqual("Defense:66.7 Attacker:110 Target:80 Crit:100 Variance:100", Layers(plain));

            Assert.AreEqual("Defense:66.7 Attacker:122.5 Target:80 Crit:100 Variance:100", Layers(example.Attacker((StatType.BasicDmg, Tenths(125))).Deal()));
        }

        [TestCase(DamageKind.Dot, "30", null, 0, false, 24, 0, "30 30 24 24", "Target:80")]
        [TestCase(DamageKind.Dot, "30", null, 10, false, 24, 10, "30 30 24 24", "Target:80")]
        [TestCase(DamageKind.True, "150", null, 0, false, 150, 0, "150 150 150 150", "")]
        [TestCase(DamageKind.True, "150", 77, 30, false, 77, 30, "77 77 77 77", "")]
        [TestCase(DamageKind.True, "150", 77, 30, true, 77, 0, "77 77 77 77", "")]
        public void DotAndTrue_SkipLayersAndDraws(DamageKind kind, string coef, int? flat, int shield, bool pierces, int damage, int absorbed, string steps, string layers)
        {
            var example = new Example { Kind = kind }.Attacker((StatType.Accuracy, 0)).Target((StatType.Dodge, 60));
            example.Setup.Config.Damage = Damage(5);
            example.Setup.Enemies[0].InitialShield = shield;
            example.Options = request =>
            {
                request.CoefPercent = Number(coef);
                request.FlatDamage = flat;
                request.PiercesShield = pierces;
            };

            var result = example.Deal();

            Assert.IsFalse(result.IsMiss);
            Assert.IsFalse(result.IsCrit);
            Assert.AreEqual(damage, result.FinalDamage);
            Assert.AreEqual(absorbed, result.ShieldAbsorbed);
            Assert.AreEqual(500 - damage + absorbed, result.TargetHpAfter);
            Assert.AreEqual(steps, Steps(result));
            Assert.AreEqual(layers, Layers(result));
            Assert.AreEqual(RollAfter(1, 0), example.NextRoll);
            Assert.AreEqual(layers == "", !BattleLogText.Write(example.Kit.Battle.State).Contains("layers=Target:80\n"));
            Assert.AreEqual(1, example.Kit.Count("HitTaken 1 by 0"));
        }

        [TestCase(100, 60, 399, true)]
        [TestCase(100, 60, 400, false)]
        [TestCase(100, 0, 999, true)]
        [TestCase(0, 0, 0, false)]
        [TestCase(40, 60, 0, false)]
        public void Hit_ComparesOneRoll(int accuracy, int dodge, int roll, bool hits)
        {
            var example = new Example().Attacker((StatType.Accuracy, accuracy)).Target((StatType.Dodge, dodge));
            example.Setup.Seed = SeedWhere(random => random.Range(0, 999) == roll);

            Assert.AreEqual(hits, !example.Deal().IsMiss);
            // 빗나가면 하나, 맞으면 치명타와 편차까지 셋을 뽑는다.
            Assert.AreEqual(RollAfter(example.Setup.Seed, hits ? 3 : 1), example.NextRoll);
        }

        [TestCase("25.5", 254, true)]
        [TestCase("25.5", 255, false)]
        public void HitAndCrit_UseTenths(string chance, int roll, bool succeeds)
        {
            var hit = new Example().Attacker((StatType.Accuracy, Number(chance)));
            hit.Setup.Seed = SeedWhere(random => random.Range(0, 999) == roll);
            Assert.AreEqual(succeeds, !hit.Deal().IsMiss);

            var crit = new Example().Attacker((StatType.CritRate, Number(chance)));
            crit.Setup.Seed = SeedWhere(random => random.Next() != 0 && random.Range(0, 999) == roll);
            Assert.AreEqual(succeeds, crit.Deal().IsCrit);
        }

        [TestCase(744, true)]
        [TestCase(745, false)]
        public void Dodge_UsesTenths(int roll, bool hits)
        {
            var example = new Example().Target((StatType.Dodge, Number("25.5")));
            example.Setup.Seed = SeedWhere(random => random.Range(0, 999) == roll);

            Assert.AreEqual(hits, !example.Deal().IsMiss);
        }

        [Test]
        public void Unavoidable_DoesNotDrawForTheHit()
        {
            var example = new Example().Attacker((StatType.Accuracy, 0));
            example.Options = request =>
            {
                request.CoefPercent = 150;
                request.Unavoidable = true;
            };

            Assert.AreEqual(156, example.Deal().FinalDamage);
            Assert.AreEqual(RollAfter(1, 2), example.NextRoll);
        }

        [Test]
        public void Miss_ChangesNothingAndHasNoNumbers()
        {
            var example = new Example().Attacker((StatType.Accuracy, 0));
            example.Setup.Enemies[0].InitialShield = 30;

            var result = example.Deal();

            Assert.IsTrue(result.IsMiss);
            Assert.IsFalse(result.IsCrit);
            Assert.AreEqual("0 0 0 0", Steps(result));
            Assert.AreEqual("0 0 0 0", result.FinalDamage + " " + result.ShieldAbsorbed + " " + result.HpDamage + " " + result.TargetHpAfter);
            Assert.IsEmpty(result.Layers);
            Assert.AreEqual(30, example.Kit.Unit(1).Shield);
            Assert.AreEqual(500, example.Kit.Unit(1).CurrentHp);
            Assert.AreEqual(0, example.Kit.Count("HitTaken 1 by 0"));

            var missed = example.Kit.Battle.State.Events.Single(e => e.TargetId == 1);
            Assert.AreEqual(EventType.Miss, missed.Type);
            Assert.AreSame(result, missed.Payload);
            StringAssert.Contains(" Miss actor=0 target=1 kind=Skill\n", BattleLogText.Write(example.Kit.Battle.State));
        }

        [Test]
        public void NoTargetLeft_IsNotAMiss()
        {
            var kit = new BattleTestKit(Setup(Player(energy: new EnergySetup(3, 0, 0, 1)), Enemy(0)));
            kit.On(TriggerType.BeforeAction, 0, () => kit.Kill(1));
            var next = -1;
            kit.Rules.AfterResolve = (battle, actor) => next = battle.Roll(0, 1000000);

            kit.Step();

            Assert.AreEqual(1, kit.Battle.State.Events.Count(e => e.Payload is DamageResult));
            Assert.AreEqual(RollAfter(1, 0), next);
            Assert.AreEqual(1, kit.Unit(0).Energy);
        }

        [TestCase(1)]
        [TestCase(2)]
        public void EveryTargetOfEveryHit_IsJudgedAlone(int hits)
        {
            var setup = Setup(Player(atk: 100, energy: new EnergySetup(3, 1, 0, 0), skills: Skill(1, TargetType.AllEnemies)), Enemy(0), Enemy(1), Enemy(2));
            setup.Player.BaseStats = Changed(setup.Player.BaseStats, (StatType.CritRate, 50));
            foreach (var enemy in setup.Enemies) enemy.BaseStats = Changed(enemy.BaseStats, (StatType.Dodge, 50));
            setup.Config.Damage = Damage(5);
            var kit = new BattleTestKit(setup);
            kit.Rules.Hits = hits;

            var random = new BattleRandom(1);
            var expected = new List<string>();
            for (var i = 0; i < hits * 3; i++)
            {
                var target = i % 3 + 1;
                if (random.Range(0, 999) >= 500)
                {
                    expected.Add(target + " miss");
                    continue;
                }

                var crit = random.Range(0, 999) < 500;
                expected.Add(target + " " + 100 * (crit ? 1500 : 1000) * (1000 + random.Range(-50, 50)) / 1000000 + " " + crit);
            }

            kit.Step();

            CollectionAssert.AreEqual(expected, kit.Battle.State.Events.Where(e => e.Payload is DamageResult).Select(e =>
            {
                var result = (DamageResult)e.Payload;
                return e.TargetId + (result.IsMiss ? " miss" : " " + result.FinalDamage + " " + result.IsCrit);
            }));
        }

        [TestCase(-50, 148, "95")]
        [TestCase(0, 156, "100")]
        [TestCase(23, 159, "102.3")]
        [TestCase(50, 163, "105")]
        public void Variance_IsDrawnInTenths(int roll, int damage, string layer)
        {
            var example = new Example();
            example.Setup.Config.Damage = Damage(5);
            example.Setup.Seed = SeedWhere(random => random.Next() != 0 && random.Next() != 0 && random.Range(-50, 50) == roll);

            var result = example.Deal();

            Assert.AreEqual(damage, result.FinalDamage);
            Assert.AreEqual(layer, result.Layers[DamageLayer.Variance].ToString());
            Assert.AreEqual("150 100 104 156", Steps(result));
        }

        [TestCase("0", 1)]
        [TestCase("2.5", 51)]
        [TestCase("5", 101)]
        public void Variance_CoversItsWholeWidth(string variance, int count)
        {
            var width = (int)Number(variance).Tenths;
            var example = new Example();
            example.Setup.Config.Damage = Damage(Number(variance));
            var seen = new HashSet<long>();
            for (var seed = 1; seed <= 1000; seed++)
            {
                example.Setup.Seed = seed;
                seen.Add(example.Deal().Layers[DamageLayer.Variance].Tenths);
            }

            CollectionAssert.AreEquivalent(Enumerable.Range(1000 - width, count).Select(tenths => (long)tenths), seen);
        }

        [TestCase(1, 1)]
        [TestCase(5, 5)]
        public void SmallDamage_IsTheMinimum(int minDamage, int damage)
        {
            var example = new Example().Attacker((StatType.Atk, 1)).Target((StatType.Def, int.MaxValue), (StatType.DmgTaken, -70));
            example.Setup.Config.Damage = Damage(0, minDamage);

            Assert.AreEqual(damage, example.Deal().FinalDamage);
        }

        [TestCase(DamageKind.Dot)]
        [TestCase(DamageKind.True)]
        public void SmallDamageOfEveryKind_IsTheMinimum(DamageKind kind)
        {
            var example = new Example { Kind = kind }.Attacker((StatType.Atk, 1));
            example.Setup.Config.Damage = Damage(0, 5);

            Assert.AreEqual(5, example.Deal().FinalDamage);
        }

        [Test]
        public void HugeDamage_IsCutToInt()
        {
            var example = new Example().Attacker((StatType.Atk, int.MaxValue), (StatType.DmgDealt, int.MaxValue), (StatType.SkillDmg, int.MaxValue));
            example.Options = request => request.CoefPercent = 10000;

            var result = example.Deal();

            Assert.AreEqual(int.MaxValue, result.FinalDamage);
            Assert.AreEqual(int.MaxValue, result.HpDamage);
            Assert.AreEqual(0, result.TargetHpAfter);
            Assert.AreEqual(int.MaxValue.ToString(), result.AfterCrit.ToString());
        }

        [Test]
        public void NegativeLayers_AreZeroNotADoubleNegative()
        {
            var example = new Example().Attacker((StatType.DmgDealt, -200)).Target((StatType.DmgTaken, -200));
            example.Setup.Config.StatLimits = Limits((StatType.DmgDealt, new StatRange(-500, null)), (StatType.DmgTaken, new StatRange(-500, null)));

            var result = example.Deal();

            Assert.AreEqual(1, result.FinalDamage);
            Assert.AreEqual("Defense:66.7 Attacker:0 Target:0 Crit:150 Variance:100", Layers(result));
        }

        [Test]
        public void RandomInputs_MatchTheExactFraction()
        {
            var inputs = new BattleRandom(15);
            for (var i = 0; i < 2000; i++)
            {
                int atk = inputs.Range(1, 5000), def = inputs.Range(1, 3000), dealt = inputs.Range(0, 2000), skill = inputs.Range(0, 2000);
                int taken = inputs.Range(-700, 1000), crit = inputs.Range(1500, 5000), coef = inputs.Range(1, 5000), ignore = inputs.Range(0, 1000);
                var example = new Example()
                    .Attacker((StatType.Atk, atk), (StatType.DmgDealt, Tenths(dealt)), (StatType.SkillDmg, Tenths(skill)), (StatType.CritDmg, Tenths(crit)))
                    .Target((StatType.Def, def), (StatType.DmgTaken, Tenths(taken)));
                example.Options = request =>
                {
                    request.CoefPercent = Tenths(coef);
                    request.IgnoreDefensePercent = Tenths(ignore);
                };

                var result = example.Deal();

                var numerator = new BigInteger(atk) * coef * 100000 * (1000 + dealt + skill) * (1000 + taken) * crit;
                var denominator = new BigInteger(1000) * (100000 + def * (1000 - ignore)) * 1000 * 1000 * 1000;
                var exact = (int)(numerator / denominator);
                Assert.AreEqual(Math.Max(1, exact), result.FinalDamage, "input " + i);
                Assert.AreEqual(exact, result.AfterCrit.Whole, "input " + i);
            }
        }

        [TestCase(50, "66.7", "66.6")]
        [TestCase(200, "33.3", "33.3")]
        [TestCase(100, "50", "50")]
        public void Steps_AreCutAndLayersAreRounded(int def, string layer, string afterDefense)
        {
            var example = new Example { Options = request => { } }.Target((StatType.Def, def));

            var result = example.Deal();

            Assert.AreEqual(layer, result.Layers[DamageLayer.Defense].ToString());
            Assert.AreEqual(afterDefense, result.AfterDefense.ToString());
        }

        [Test]
        public void LayersOfAResult_CannotBeWritten()
        {
            var layers = new Example().Deal().Layers;

            Assert.IsNotInstanceOf<System.Collections.ICollection>(layers);
            Assert.IsNotInstanceOf<ICollection<KeyValuePair<DamageLayer, StatNumber>>>(layers);
            foreach (var type in new[] { typeof(DamageResult), typeof(DamageConfig), typeof(BattleUnit) })
            {
                CollectionAssert.IsEmpty(type.GetProperties().Where(property => property.GetSetMethod(type == typeof(DamageResult)) != null).Select(property => type.Name + "." + property.Name));
            }
        }

        /// <summary>첫 플레이어 턴에 action 을 하고, 맞은 유닛을 순서대로 적는다.</summary>
        private static BattleTestKit WithHits(BattleSetup setup, List<string> hits, Action<BattleTestKit, BattleUnit, BattleUnit> onHit = null)
        {
            var kit = new BattleTestKit(setup);
            kit.Battle.Subscribe(TriggerType.HitTaken, (trigger, unit, source) =>
            {
                hits.Add(unit.UnitId + " by " + source.UnitId);
                onHit?.Invoke(kit, unit, source);
            });
            return kit;
        }

        [Test]
        public void HitTaken_IsForEveryLivingUnitThatWasHit()
        {
            var hits = new List<string>();
            var setup = Setup(Player(atk: 100, energy: new EnergySetup(3, 1, 0, 0), skills: Skill(1, TargetType.AllEnemies)), Enemy(0), Enemy(1, hp: 100), Enemy(2));
            setup.Enemies[2].InitialShield = 1000;
            var kit = WithHits(setup, hits);

            kit.Step();

            // 유닛 2 는 죽었고, 유닛 3 은 쉴드가 다 막았다.
            CollectionAssert.AreEqual(new[] { "1 by 0", "3 by 0" }, hits);
            Assert.AreEqual(1, kit.Count("UnitDied 2"));
            Assert.AreEqual(1000, kit.Unit(3).CurrentHp);
            Assert.AreEqual(900, kit.Unit(3).Shield);
        }

        [Test]
        public void UnitKilledByItsOwnHitTaken_GetsNoMoreCallbacks()
        {
            var second = new List<string>();
            var kit = WithHits(Setup(Player(), Enemy(0), Enemy(1)), new List<string>(), (k, unit, source) => k.Kill(unit.UnitId));
            kit.Battle.Subscribe(TriggerType.HitTaken, (trigger, unit, source) => second.Add("HitTaken " + unit.UnitId));
            kit.Battle.Subscribe(TriggerType.BattleStart, (trigger, unit, source) => kit.DealPiercing(1, 1, 0));

            kit.Step();

            CollectionAssert.IsEmpty(second);
            Assert.AreEqual(1, kit.Count("UnitDied 1"));
        }

        /// <summary>적의 피해에 앞의 콜백이 마지막 적을, 뒤의 콜백이 플레이어를 죽인다. 승리는 피해가 다 끝난 뒤에 본다.</summary>
        [Test]
        public void HitTakenThatKillsBothSides_Loses()
        {
            var kit = WithHits(Setup(Player(), Enemy(0)), new List<string>(), (k, unit, source) => k.Kill(1));
            kit.Battle.Subscribe(TriggerType.HitTaken, (trigger, unit, source) => kit.DealPiercing(0, 99999, 1));
            kit.Battle.Subscribe(TriggerType.BattleStart, (trigger, unit, source) => kit.DealPiercing(0, 1, 1));

            kit.Step();

            Assert.AreEqual(Result.Lose, kit.Battle.State.Result);
        }

        [Test]
        public void DamageWhoseHitTakenEndsTheBattle_StillReturnsItsResult()
        {
            DamageResult result = null;
            var kit = WithHits(Setup(Player(), Enemy(0)), new List<string>(), (k, unit, source) => k.Kill(0));
            kit.Battle.Subscribe(TriggerType.BattleStart, (trigger, unit, source) => result = kit.DealPiercing(1, 10, 0));

            kit.Step();

            Assert.AreEqual(Result.Lose, kit.Battle.State.Result);
            Assert.AreEqual(10, result.FinalDamage);
        }

        [Test]
        public void CounterThatKillsThePlayer_LosesAtOnce()
        {
            var hits = new List<string>();
            var kit = WithHits(Setup(Player(hp: 10), Enemy(0)), hits, (k, unit, source) =>
            {
                if (unit.UnitId == 1) k.DealPiercing(source.UnitId, 99999, unit.UnitId);
            });

            var later = 0;
            kit.Battle.Subscribe(TriggerType.HitTaken, (trigger, unit, source) => later++);

            Assert.AreEqual(StepResult.Ended, kit.Step());

            // 진 뒤에는 남은 피격 시도 부르지 않는다.
            Assert.AreEqual(Result.Lose, kit.Battle.State.Result);
            Assert.AreEqual(0, later);
            CollectionAssert.AreEqual(new[] { "1 by 0" }, hits);
            Assert.AreEqual(0, kit.Count("AfterAction 0"));
            CollectionAssert.AreEqual(
                new[] { "Damaged 0>1", "Damaged 1>0", "UnitDied 1>0" },
                kit.Battle.State.Events.Where(e => e.TargetId != null).Select(e => e.Type + " " + e.ActorId + ">" + e.TargetId));
        }

        [Test]
        public void CounterThatKillsTheLastEnemyInItsAction_WinsAfterTheAction()
        {
            var kit = WithHits(Setup(Player(), Enemy(0, spd: 20)), new List<string>(), (k, unit, source) =>
            {
                if (unit.UnitId == 0) k.DealPiercing(source.UnitId, 99999, unit.UnitId);
            });

            Assert.AreEqual(StepResult.Ended, kit.Step());

            Assert.AreEqual(Result.Win, kit.Battle.State.Result);
            Assert.AreEqual(1, kit.Count("AfterAction 1"));
            Assert.AreEqual(0, kit.Count("TurnEnd 1"));
        }

        [Test]
        public void CounterThatKillsTheLastEnemyOutsideAnAction_WinsAtOnce()
        {
            var kit = WithHits(Setup(Player(), Enemy(0)), new List<string>(), (k, unit, source) => k.DealPiercing(source.UnitId, 99999, unit.UnitId));
            kit.Battle.Subscribe(TriggerType.BattleStart, (trigger, unit, source) => kit.DealPiercing(0, 1, 1));

            Assert.AreEqual(StepResult.Ended, kit.Step());

            Assert.AreEqual(Result.Win, kit.Battle.State.Result);
            Assert.AreEqual(0, kit.Count("RoundStart"));
        }

        [Test]
        public void ShieldThatBreaksOnTheKillingHit_IsLoggedInOrder()
        {
            var example = new Example();
            example.Setup.Enemies[0].BaseStats = Changed(example.Setup.Enemies[0].BaseStats, (StatType.Hp, 100));
            example.Setup.Enemies[0].InitialShield = 30;

            var result = example.Deal();

            // HP 로 간 피해는 남은 HP 보다 커도 그대로다.
            Assert.AreEqual(126, result.HpDamage);
            Assert.AreEqual(0, result.TargetHpAfter);
            CollectionAssert.AreEqual(new[] { EventType.ShieldBroken, EventType.Damaged, EventType.UnitDied },
                example.Kit.Battle.State.Events.Where(e => e.TargetId == 1).Select(e => e.Type));
            Assert.AreEqual(0, example.Kit.Count("HitTaken 1 by 0"));
        }

        [TestCase(100, 30, EventType.ShieldBroken, EventType.Damaged, EventType.UnitDied)]
        [TestCase(0, 0, EventType.Miss)]
        public void SourceOfTheRequest_IsOnEveryEvent(int accuracy, int shield, params EventType[] expected)
        {
            var example = new Example().Attacker((StatType.Accuracy, accuracy)).Target((StatType.Hp, 50));
            example.Setup.Enemies[0].InitialShield = shield;
            example.Options = request => request.SourceRef = new SourceRef(SourceKind.Companion, 2);

            example.Deal();

            CollectionAssert.AreEqual(expected.Select(type => type + " Companion 2"), example.Kit.Battle.State.Events.Where(e => e.TargetId == 1)
                .Select(e => e.Type + " " + e.SourceRef.Value.Kind + " " + e.SourceRef.Value.Id));
        }

        [Test]
        public void TrueDamage_LogHasNoLayers()
        {
            var example = new Example { Kind = DamageKind.True };

            example.Deal();

            StringAssert.Contains(" kind=True damage=150 hp=350 steps=base:150,defense:150,bonus:150,crit:150\n", BattleLogText.Write(example.Kit.Battle.State));
        }

        [Test]
        public void DeadAttacker_StillDealsDamage()
        {
            var kit = new BattleTestKit(Setup(Player(), Enemy(0, atk: 100), Enemy(1)));
            DamageResult result = null;
            kit.Battle.Subscribe(TriggerType.BattleStart, (trigger, unit, source) =>
            {
                kit.Kill(1);
                result = kit.Battle.DealDamage(new DamageRequest(kit.Unit(1), kit.Unit(0), DamageKind.Dot) { CoefPercent = 30 });
            });

            kit.Step();

            Assert.AreEqual(30, result.FinalDamage);
        }

        [TestCase(false, "0")]
        [TestCase(true, "-")]
        public void Counter_AimsAtTheAttackerOnlyWhileItLives(bool attackerDies, string expected)
        {
            var aimed = "";
            var kit = WithHits(Setup(Player(), Enemy(0), Enemy(1)), new List<string>(), (k, unit, source) =>
            {
                if (aimed != "") return;
                var targets = k.Battle.SelectTargets(unit, TargetType.Attacker, source).NextHit();
                aimed = targets.Count == 0 ? "-" : string.Join(",", targets.Select(target => target.UnitId));
            });
            kit.Battle.Subscribe(TriggerType.BattleStart, (trigger, unit, source) =>
            {
                if (!attackerDies)
                {
                    kit.DealPiercing(1, 1, 0);
                    return;
                }

                kit.Kill(1);
                kit.DealPiercing(0, 1, 1);
            });

            kit.Step();

            Assert.AreEqual(expected, aimed);
        }

        [TestCase(0)]
        [TestCase(100001)]
        public void CoefOutOfRange_IsRejected(int tenths)
        {
            AssertInvalid("coefPercent", kit => new DamageRequest(kit.Unit(0), kit.Unit(1), DamageKind.Skill) { CoefPercent = Tenths(tenths) });
        }

        [TestCase(-1)]
        [TestCase(1001)]
        public void IgnoreDefenseOutOfRange_IsRejected(int tenths)
        {
            AssertInvalid("ignoreDefensePercent", kit => new DamageRequest(kit.Unit(0), kit.Unit(1), DamageKind.Skill) { IgnoreDefensePercent = Tenths(tenths) });
        }

        [TestCase(DamageKind.True, 0)]
        [TestCase(DamageKind.Skill, 10)]
        [TestCase(DamageKind.Basic, 10)]
        [TestCase(DamageKind.Dot, 10)]
        public void InvalidFlatDamage_IsRejected(DamageKind kind, int amount)
        {
            AssertInvalid("flatDamage", kit => new DamageRequest(kit.Unit(0), kit.Unit(1), kind) { FlatDamage = amount });
        }

        [Test]
        public void SkillOfAnotherUnit_IsRejected()
        {
            AssertInvalid("skill", kit => new DamageRequest(kit.Unit(1), kit.Unit(0), DamageKind.Skill) { Skill = kit.Unit(0).Skills[0] });
        }

        /// <summary>요청을 이름을 대고 거절하고, 상태와 이벤트와 이어지는 난수가 그대로다.</summary>
        private static void AssertInvalid(string field, Func<BattleTestKit, DamageRequest> request)
        {
            var kit = new BattleTestKit(Setup(Player(energy: new EnergySetup(3, 0, 0, 0), skills: Skill(1)), Enemy(0)));
            var next = -1;
            kit.Battle.Subscribe(TriggerType.BattleStart, (trigger, unit, source) =>
            {
                var before = kit.Snapshot();
                StringAssert.Contains(field, Assert.Throws<ArgumentException>(() => kit.Battle.DealDamage(request(kit))).Message);
                Assert.AreEqual(before, kit.Snapshot());
                next = kit.Battle.Roll(0, 1000000);
            });

            kit.Step();

            Assert.AreEqual(RollAfter(1, 0), next);
        }

        [Test]
        public void MissingUnitOrRequest_Throws()
        {
            var kit = new BattleTestKit(Setup(Player(), Enemy(0)));
            Assert.Throws<ArgumentNullException>(() => new DamageRequest(null, kit.Unit(1), DamageKind.Basic));
            Assert.Throws<ArgumentNullException>(() => new DamageRequest(kit.Unit(0), null, DamageKind.Basic));
            Assert.Throws<ArgumentException>(() => new DamageRequest(kit.Unit(0), kit.Unit(1), (DamageKind)9));
            var calls = 0;
            kit.Battle.Subscribe(TriggerType.BattleStart, (trigger, unit, source) =>
            {
                calls++;
                AssertRejected<ArgumentNullException>(kit, () => kit.Battle.DealDamage(null));
            });

            kit.Step();

            Assert.AreEqual(1, calls);
        }

        [Test]
        public void DeadTarget_IsLeftAloneWithoutDraws()
        {
            var kit = new BattleTestKit(Setup(Player(), Enemy(0), Enemy(1)));
            var next = -1;
            kit.Battle.Subscribe(TriggerType.BattleStart, (trigger, unit, source) =>
            {
                kit.Kill(1);
                var before = kit.Snapshot();
                Assert.IsNull(kit.Battle.DealDamage(new DamageRequest(kit.Unit(0), kit.Unit(1), DamageKind.Basic)));
                AssertRejected<ArgumentException>(kit, () => kit.Battle.DealDamage(new DamageRequest(kit.Unit(0), kit.Unit(1), DamageKind.Basic) { CoefPercent = 0 }));
                Assert.AreEqual(before, kit.Snapshot());
                next = kit.Battle.Roll(0, 1000000);
            });

            kit.Step();

            Assert.AreEqual(RollAfter(1, 0), next);
        }

        [Test]
        public void BrokenBattle_RejectsDamage()
        {
            var kit = new BattleTestKit(Setup(Player(), Enemy(0), Enemy(1)));
            var calls = 0;
            kit.On(TriggerType.UnitDied, 1, () => throw new NotSupportedException());
            kit.Battle.Subscribe(TriggerType.BattleStart, (trigger, unit, source) =>
            {
                calls++;
                Assert.Throws<NotSupportedException>(() => kit.Kill(1));
                AssertRejected<InvalidOperationException>(kit, () => kit.DealPiercing(2, 1, 0));
            });

            Assert.Throws<InvalidOperationException>(() => kit.Step());
            Assert.AreEqual(1, calls);
        }

        [Test]
        public void BuffOnTheTargetDuringTheBattle_IsUsed()
        {
            var example = new Example();
            example.Options = request =>
            {
                request.CoefPercent = 150;
                example.Kit.Battle.AddModifier(request.Target, Flat(StatType.DmgTaken, -50));
            };

            // -20 과 -50 을 더해 -70% 다: 100 × 1.3 × 0.3 × 1.5 = 58.5
            Assert.AreEqual(58, example.Deal().FinalDamage);
        }

        [Test]
        public void BuffDuringTheBattle_IsUsed()
        {
            var example = new Example();
            example.Options = request =>
            {
                request.CoefPercent = 150;
                example.Kit.Battle.AddModifier(request.Attacker, Flat(StatType.Atk, 100));
            };

            Assert.AreEqual(312, example.Deal().FinalDamage);
        }

        [Test]
        public void ConfigOfARunningBattle_CannotBeReplaced()
        {
            var setup = Setup(Player(), Enemy(0));
            var kit = new BattleTestKit(setup);
            setup.Config.Damage = Damage(0, 500);

            kit.Step();

            Assert.AreEqual(999, kit.Unit(1).CurrentHp);
        }
    }
}
