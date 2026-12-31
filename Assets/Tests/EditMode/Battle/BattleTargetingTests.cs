using System;
using System.Collections.Generic;
using System.Linq;
using DungeonGO2.Battle;
using NUnit.Framework;
using static DungeonGO2.Tests.EditMode.Battle.BattleTestKit;

namespace DungeonGO2.Tests.EditMode.Battle
{
    /// <summary>타입별 대상, 판정 직전의 확정, 히트마다의 재평가, 필터, 효과의 대상.</summary>
    public class BattleTargetingTests
    {
        /// <summary>자동전투에서 코스트 cost 인 type 스킬을 바로 쓰는 플레이어. type 이 없으면 일반 공격이다.</summary>
        private static BattleTestKit Kit(TargetType? type, int[] hps, int cost = 1, int variance = 0, int seed = 1)
        {
            var skills = type == null ? new SkillDef[0] : new[] { Skill(cost, type.Value) };
            var player = Player(atk: 100, energy: new EnergySetup(3, cost, 0, 0), skills: skills);
            var setup = Setup(player, hps.Select((hp, slot) => Enemy(slot, hp: hp)).ToArray());
            setup.Seed = seed;
            setup.Config.Damage = Damage(variance);
            return new BattleTestKit(setup);
        }

        /// <summary>보스(유닛 1)가 가장 먼저 행동하고 일반 적이 하나 더 있다.</summary>
        private static BattleSetup BossFirst(params SkillDef[] skills)
        {
            var boss = Enemy(0, spd: 20, unitType: UnitType.Boss, energy: new EnergySetup(3, 3, 0, 0), skills: skills);
            return Setup(Player(), boss, Enemy(1));
        }

        private static int[] Ids(IEnumerable<BattleUnit> units) => units.Select(unit => unit.UnitId).ToArray();

        private static Func<IReadOnlyList<BattleUnit>, IReadOnlyList<BattleUnit>> Only(params int[] ids)
        {
            return candidates => candidates.Where(unit => ids.Contains(unit.UnitId)).ToArray();
        }

        private static Func<IReadOnlyList<BattleUnit>, IReadOnlyList<BattleUnit>> Without(int id)
        {
            return candidates => candidates.Where(unit => unit.UnitId != id).ToArray();
        }

        /// <summary>플레이어가 때린 적을 순서대로.</summary>
        private static int[] Hit(BattleTestKit kit)
        {
            return kit.Battle.State.Events
                .Where(e => e.Type == EventType.Damaged && e.ActorId == 0)
                .Select(e => e.TargetId.Value)
                .ToArray();
        }

        /// <summary>시드의 난수를 used 개 쓴 뒤의 값.</summary>
        private static int RandomAfter(int used, int seed = 1)
        {
            var random = new BattleRandom(seed);
            for (var i = 0; i < used; i++) random.Range(0, 1);
            return random.Range(0, 1000000);
        }

        [Test]
        public void SingleEnemy_TakesTheFrontEnemy()
        {
            var kit = Kit(null, new[] { 1000, 1000, 1000 });

            kit.Step();

            CollectionAssert.AreEqual(new[] { 1 }, kit.PlayerChoices()[0].TargetIds);
        }

        [Test]
        public void SingleEnemy_SkipsTheDeadEnemy()
        {
            var kit = Kit(null, new[] { 1000, 1000, 1000 });
            kit.On(TriggerType.TurnStart, 0, () => kit.Kill(1));

            kit.Step();

            CollectionAssert.AreEqual(new[] { 2 }, kit.PlayerChoices()[0].TargetIds);
        }

        [Test]
        public void AllEnemies_TakesEveryLivingEnemy()
        {
            var kit = Kit(TargetType.AllEnemies, new[] { 1000, 1000, 1000 });
            kit.On(TriggerType.TurnStart, 0, () => kit.Kill(2));

            kit.Step();

            CollectionAssert.AreEqual(new[] { 1, 3 }, kit.PlayerChoices()[0].TargetIds);
        }

        [TestCase(300, 200, 250)]
        [TestCase(300, 200, 200)]
        public void LowestHpEnemy_TakesTheLowestInFrontSlot(int first, int second, int third)
        {
            var kit = Kit(TargetType.LowestHpEnemy, new[] { first, second, third });

            kit.Step();

            CollectionAssert.AreEqual(new[] { 2 }, kit.PlayerChoices()[0].TargetIds);
        }

        [Test]
        public void LowestHpEnemy_ComparesHpNotRatio()
        {
            var kit = Kit(TargetType.LowestHpEnemy, new[] { 1000, 200 });
            kit.On(TriggerType.TurnStart, 0, () => kit.DealPiercing(1, 700, 1));

            kit.Step();

            CollectionAssert.AreEqual(new[] { 2 }, kit.PlayerChoices()[0].TargetIds);
        }

        [Test]
        public void RandomEnemy_DrawsEvenly()
        {
            var counts = new int[4];
            for (var seed = 0; seed < 3000; seed++)
            {
                var kit = Kit(TargetType.RandomEnemy, new[] { 1000, 1000, 1000 }, seed: seed);
                kit.Step();
                counts[kit.PlayerChoices()[0].TargetIds[0]]++;
            }

            CollectionAssert.AreEqual(new[] { 0, 999, 986, 1015 }, counts);
        }

        [Test]
        public void Self_OfPlayerIsThePlayer()
        {
            var setup = Setup(Player(energy: new EnergySetup(3, 1, 0, 0), skills: Skill(1, TargetType.Self)), Enemy(0));
            setup.AutoBattle = false;
            var kit = new BattleTestKit(setup);
            kit.Step();

            kit.Battle.SubmitAction(ActionType.Skill, 0);
            kit.Step();

            CollectionAssert.AreEqual(new[] { 0 }, kit.PlayerChoices()[0].TargetIds);
        }

        [Test]
        public void Self_OfBossIsTheBoss()
        {
            var kit = new BattleTestKit(BossFirst(Skill(1, TargetType.Self)));
            kit.Rules.Pattern = unit => unit.Skills[0];

            kit.Step();

            CollectionAssert.AreEqual(new[] { 1 }, kit.Choices(1)[0].TargetIds);
        }

        [TestCase(TargetType.SingleEnemy, 0)]
        [TestCase(TargetType.AllEnemies, 0)]
        [TestCase(TargetType.RandomEnemy, 1)]
        [TestCase(TargetType.LowestHpEnemy, 0)]
        public void EnemyTypeOfBoss_TakesThePlayer(TargetType type, int draws)
        {
            var kit = new BattleTestKit(BossFirst(Skill(1, type)));
            kit.Rules.Pattern = unit => unit.Skills[0];
            var next = -1;
            kit.On(TriggerType.BeforeAction, 1, () => next = kit.Battle.Roll(0, 1000000));

            kit.Step();

            CollectionAssert.AreEqual(new[] { 0 }, kit.Choices(1)[0].TargetIds);
            Assert.AreEqual(RandomAfter(draws), next);
        }

        [Test]
        public void DeadSingleTarget_FallsBackToTheNextEnemy()
        {
            var kit = Kit(null, new[] { 1000, 1000, 1000 });
            kit.On(TriggerType.BeforeAction, 0, () => kit.Kill(1));

            kit.Step();

            AssertResolved(kit.Resolved()[0], new[] { 1 }, new[] { 2 }, fallback: true);
            CollectionAssert.AreEqual(new[] { 1, 2 }, Hit(kit));
        }

        [Test]
        public void LivingSingleTarget_IsKept()
        {
            var kit = Kit(null, new[] { 1000, 1000, 1000 });

            kit.Step();

            AssertResolved(kit.Resolved()[0], new[] { 1 }, new[] { 1 });
        }

        [Test]
        public void DeadSingleTargetWithNoOtherEnemy_ResolvesEmpty()
        {
            var kit = Kit(null, new[] { 1000 });
            kit.On(TriggerType.BeforeAction, 0, () => kit.Kill(1));

            kit.Step();

            AssertResolved(kit.Resolved()[0], new[] { 1 }, new int[0]);
            Assert.AreEqual(1, kit.Count("Resolve 0"));
            CollectionAssert.AreEqual(new[] { 1 }, Hit(kit));
            StringAssert.Contains("requested=1 resolved=-\n", BattleLogText.Write(kit.Battle.State));
        }

        [Test]
        public void AllEnemies_DropsOnlyTheDead()
        {
            var kit = Kit(TargetType.AllEnemies, new[] { 1000, 1000, 1000 });
            kit.On(TriggerType.BeforeAction, 0, () => kit.Kill(2));

            kit.Step();

            AssertResolved(kit.Resolved()[0], new[] { 1, 2, 3 }, new[] { 1, 3 });
        }

        [Test]
        public void LivingRandomTarget_IsNotDrawnAgain()
        {
            var kit = Kit(TargetType.RandomEnemy, new[] { 1000, 1000, 1000 }, variance: 5);
            var random = new BattleRandom(1);
            var picked = random.Range(0, 2) + 1;
            random.Range(0, 999);
            random.Range(0, 999);
            var damage = 100 * (1000 + random.Range(-50, 50)) / 1000;

            kit.Step();

            AssertResolved(kit.Resolved()[0], new[] { picked }, new[] { picked });
            Assert.AreEqual(1000 - damage, kit.Unit(picked).CurrentHp);
            Assert.AreEqual(1, kit.Count("FilterTargets 0"));
        }

        [Test]
        public void DeadRandomTarget_IsDrawnAgain()
        {
            var kit = Kit(TargetType.RandomEnemy, new[] { 1000, 1000, 1000 });
            var random = new BattleRandom(1);
            var picked = random.Range(0, 2) + 1;
            var rest = new[] { 1, 2, 3 }.Where(id => id != picked).ToArray();
            var again = rest[random.Range(0, 1)];
            kit.On(TriggerType.BeforeAction, 0, () => kit.Kill(picked));

            kit.Step();

            AssertResolved(kit.Resolved()[0], new[] { picked }, new[] { again });
        }

        [Test]
        public void DeadOnlyRandomTarget_DrawsNothingAndWins()
        {
            var kit = Kit(TargetType.RandomEnemy, new[] { 1000 }, cost: 2);
            var next = -1;
            kit.On(TriggerType.BeforeAction, 0, () => kit.Kill(1));
            kit.Rules.AfterResolve = (battle, actor) => next = battle.Roll(0, 1000000);

            Assert.AreEqual(StepResult.Ended, kit.Step());

            AssertResolved(kit.Resolved()[0], new[] { 1 }, new int[0]);
            Assert.AreEqual(RandomAfter(1), next);
            Assert.AreEqual(0, kit.Unit(0).Energy);
            Assert.AreEqual(Result.Win, kit.Battle.State.Result);
        }

        [Test]
        public void LowestHpEnemy_IsPickedAgainBeforeResolve()
        {
            var kit = Kit(TargetType.LowestHpEnemy, new[] { 300, 200, 250 });
            kit.On(TriggerType.BeforeAction, 0, () => kit.DealPiercing(3, 150, 3));

            kit.Step();

            AssertResolved(kit.Resolved()[0], new[] { 2 }, new[] { 3 });
        }

        [Test]
        public void ActorDeadAtBeforeAction_HasNoResolution()
        {
            var kit = new BattleTestKit(BossFirst());
            kit.On(TriggerType.BeforeAction, 1, () => kit.Kill(1));

            kit.Step();

            Assert.IsEmpty(kit.Resolved());
        }

        [Test]
        public void PlayerDeadAtBeforeAction_HasNoResolution()
        {
            var kit = Kit(null, new[] { 1000 });
            kit.On(TriggerType.BeforeAction, 0, () => kit.Kill(0));

            kit.Step();

            Assert.IsEmpty(kit.Resolved());
        }

        [TestCase(TargetType.SingleEnemy, "150,1000", 4, "1,1")]
        [TestCase(TargetType.AllEnemies, "100,300,200", 3, "1,2,3,2,3,2")]
        [TestCase(TargetType.LowestHpEnemy, "300,250,260", 4, "2,2,2,3")]
        public void Hits_FollowTheType(TargetType type, string hps, int hits, string order)
        {
            var kit = Kit(type, Numbers(hps));
            kit.Rules.Hits = hits;

            kit.Step();

            CollectionAssert.AreEqual(Numbers(order), Hit(kit));
        }

        [TestCase(1000, "3,1,1,3,1,2", 24)]
        [TestCase(100, "3,2,1", 12)]
        public void RandomHits_DrawEveryTime(int hp, string order, int draws)
        {
            var kit = Kit(TargetType.RandomEnemy, new[] { hp, hp, hp });
            kit.Rules.Hits = 6;
            var next = -1;
            kit.Rules.AfterResolve = (battle, actor) => next = battle.Roll(0, 1000000);

            kit.Step();

            CollectionAssert.AreEqual(Numbers(order), Hit(kit));
            Assert.AreEqual(RandomAfter(draws), next);
        }

        [Test]
        public void AllEnemies_KeepsItsListBetweenHits()
        {
            var kit = Kit(TargetType.AllEnemies, new[] { 100, 1000, 1000 });
            kit.Rules.Filter = Only(1);
            kit.Rules.Hits = 2;

            kit.Step();

            CollectionAssert.AreEqual(new[] { 1 }, Hit(kit));
        }

        [Test]
        public void AllEnemies_KeepsItsListBeforeResolve()
        {
            var kit = Kit(TargetType.AllEnemies, new[] { 1000, 1000, 1000 });
            kit.Rules.Filter = Only(1);
            kit.On(TriggerType.BeforeAction, 0, () => kit.Kill(1));

            kit.Step();

            AssertResolved(kit.Resolved()[0], new[] { 1 }, new int[0], filter: true);
        }

        [TestCase(TargetType.SingleEnemy)]
        [TestCase(TargetType.AllEnemies)]
        [TestCase(TargetType.RandomEnemy)]
        public void NextHit_LeavesOutUnitsKilledAfterResolve(TargetType type)
        {
            var kit = Kit(null, new[] { 1000, 1000 });
            IReadOnlyList<BattleUnit> hit = null;
            kit.On(TriggerType.BeforeAction, 0, () =>
            {
                var targets = kit.Battle.SelectTargets(kit.Unit(0), type);
                kit.Kill(1);
                kit.Kill(2);
                hit = targets.NextHit();
            });

            kit.Step();

            Assert.IsEmpty(hit);
        }

        [Test]
        public void EnemyKilledDuringTheHit_IsSkipped()
        {
            var kit = Kit(TargetType.AllEnemies, new[] { 100, 300, 300 });
            kit.On(TriggerType.UnitDied, 1, () => kit.Kill(2));
            var next = -1;
            kit.Rules.AfterResolve = (battle, actor) => next = battle.Roll(0, 1000000);

            kit.Step();

            var amounts = kit.Battle.State.Events
                .Where(e => e.Type == EventType.Damaged)
                .Select(e => e.TargetId + ":" + ((DamageResult)e.Payload).FinalDamage);
            CollectionAssert.AreEqual(new[] { "1:100", "2:99999", "3:100" }, amounts);
            // 맞은 둘이 난수를 셋씩 뽑는다.
            Assert.AreEqual(RandomAfter(6), next);
        }

        [Test]
        public void NextHit_AfterTheBattleEnds_IsEmptyAndDrawsNothing()
        {
            var kit = Kit(null, new[] { 1000, 1000 });
            var calls = 0;
            kit.On(TriggerType.TurnStart, 0, () =>
            {
                calls++;
                var targets = kit.Battle.SelectTargets(kit.Unit(0), TargetType.RandomEnemy);
                Assert.AreEqual(1, targets.NextHit().Count);
                kit.Kill(0);
                Assert.IsEmpty(targets.NextHit());
                Assert.AreEqual(RandomAfter(1), kit.Battle.Roll(0, 1000000));
            });

            kit.Step();

            Assert.AreEqual(1, calls);
        }

        [Test]
        public void NextHit_OutsideStep_ThrowsAndDrawsNothing()
        {
            var setup = Setup(Player(), Enemy(0), Enemy(1));
            setup.AutoBattle = false;
            var kit = new BattleTestKit(setup);
            TargetSelection targets = null;
            var next = -1;
            kit.On(TriggerType.TurnStart, 0, () =>
            {
                targets = kit.Battle.SelectTargets(kit.Unit(0), TargetType.RandomEnemy);
                targets.NextHit();
            });
            kit.On(TriggerType.BeforeAction, 0, () => next = kit.Battle.Roll(0, 1000000));
            kit.Step();

            AssertRejected<InvalidOperationException>(kit, () => targets.NextHit());
            kit.Battle.SubmitAction(ActionType.BasicAttack);
            kit.Step();

            Assert.AreEqual(RandomAfter(1), next);
        }

        [Test]
        public void Filter_GetsLivingOpponentsInSlotOrder()
        {
            var setup = Setup(Player(atk: 100), Enemy(2), Enemy(0, hp: 100), Enemy(1));
            var kit = new BattleTestKit(setup);
            var seen = new List<string>();
            kit.Rules.Filter = candidates =>
            {
                if (candidates[0].Side == Side.Enemy) seen.Add(string.Join(",", Ids(candidates)));
                return candidates;
            };

            kit.Step(5);

            CollectionAssert.AreEqual(new[] { "1,2,3", "2,3" }, seen);
        }

        [TestCase(TargetType.SingleEnemy)]
        [TestCase(TargetType.AllEnemies)]
        [TestCase(TargetType.LowestHpEnemy)]
        [TestCase(TargetType.RandomEnemy)]
        public void Filter_ChangesTheTarget(TargetType type)
        {
            var kit = Kit(type, new[] { 300, 200, 250 });
            kit.Rules.Filter = Only(3);

            kit.Step();

            CollectionAssert.AreEqual(new[] { 3 }, kit.PlayerChoices()[0].TargetIds);
            AssertResolved(kit.Resolved()[0], new[] { 3 }, new[] { 3 }, filter: true);
            StringAssert.Contains("resolved=3 filter=True\n", BattleLogText.Write(kit.Battle.State));
        }

        [Test]
        public void Filter_ThatKeepsTheResult_IsNotApplied()
        {
            var kit = Kit(TargetType.SingleEnemy, new[] { 1000, 1000, 1000 });
            kit.Rules.Filter = Only(1, 3);

            kit.Step();

            AssertResolved(kit.Resolved()[0], new[] { 1 }, new[] { 1 });
        }

        [Test]
        public void Filter_ThatNarrowsRandomCandidates_IsApplied()
        {
            var kit = Kit(TargetType.RandomEnemy, new[] { 1000, 1000, 1000 });
            kit.Rules.Filter = Only(1, 3);

            kit.Step();

            Assert.IsTrue(kit.Resolved()[0].FilterApplied);
        }

        [Test]
        public void FilterResult_IsReadInSlotOrderOnce()
        {
            var kit = Kit(TargetType.AllEnemies, new[] { 1000, 1000, 1000 });
            kit.Rules.Filter = candidates => candidates.Reverse().Concat(candidates).ToArray();

            kit.Step();

            AssertResolved(kit.Resolved()[0], new[] { 1, 2, 3 }, new[] { 1, 2, 3 });
        }

        [Test]
        public void EmptyFilterResult_IsIgnored()
        {
            var kit = Kit(TargetType.SingleEnemy, new[] { 1000, 1000 });
            kit.Rules.Filter = candidates => new BattleUnit[0];

            kit.Step();

            AssertResolved(kit.Resolved()[0], new[] { 1 }, new[] { 1 });
        }

        [Test]
        public void FallbackWithEmptiedFilter_IgnoresTheFilter()
        {
            var kit = Kit(null, new[] { 1000, 1000, 1000 });
            kit.Rules.Filter = Only(3);
            kit.On(TriggerType.BeforeAction, 0, () => kit.Kill(3));

            kit.Step();

            AssertResolved(kit.Resolved()[0], new[] { 3 }, new[] { 1 }, fallback: true);
        }

        [Test]
        public void Fallback_GoesThroughTheFilter()
        {
            var kit = Kit(null, new[] { 1000, 1000, 1000 });
            kit.Rules.Filter = Only(1, 3);
            kit.On(TriggerType.BeforeAction, 0, () => kit.Kill(1));

            kit.Step();

            AssertResolved(kit.Resolved()[0], new[] { 1 }, new[] { 3 }, fallback: true, filter: true);
            StringAssert.Contains("resolved=3 fallback=True filter=True\n", BattleLogText.Write(kit.Battle.State));
        }

        [Test]
        public void Fallback_SkipsTheFilteredEnemy()
        {
            var kit = Kit(null, new[] { 1000, 1000, 1000 });
            kit.Rules.Filter = Without(2);
            kit.On(TriggerType.BeforeAction, 0, () => kit.Kill(1));

            kit.Step();

            CollectionAssert.AreEqual(new[] { 3 }, kit.Resolved()[0].ResolvedIds);
        }

        [TestCase(TargetType.LowestHpEnemy)]
        [TestCase(TargetType.RandomEnemy)]
        public void EveryHit_GoesThroughTheFilter(TargetType type)
        {
            var kit = Kit(type, new[] { 1000, 100, 500 });
            kit.Rules.Filter = Only(3);
            kit.Rules.Hits = 3;

            kit.Step();

            CollectionAssert.AreEqual(new[] { 3, 3, 3 }, Hit(kit));
        }

        [Test]
        public void Filter_CannotChangeTheBattleWheneverCalled()
        {
            var kit = Kit(TargetType.LowestHpEnemy, new[] { 1000, 1000 });
            kit.Rules.Hits = 2;
            TargetSelection self = null;
            kit.On(TriggerType.TurnStart, 0, () => self = kit.Battle.SelectTargets(kit.Unit(0), TargetType.Self));
            var calls = 0;
            kit.Rules.OnFilterTargets = (battle, actor) =>
            {
                calls++;
                AssertRejected<InvalidOperationException>(kit, () => battle.DealDamage(new DamageRequest(actor, kit.Unit(1), DamageKind.Basic)));
                AssertRejected<InvalidOperationException>(kit, () => battle.SetAutoBattle(false));
                AssertRejected<InvalidOperationException>(kit, () => battle.SelectTargets(actor, TargetType.Self));
                AssertRejected<InvalidOperationException>(kit, () => self.NextHit());
            };

            kit.Step();

            // 타겟 지정, 확정, 둘째 히트
            Assert.AreEqual(3, calls);
        }

        [Test]
        public void NullFilterResult_Throws()
        {
            var kit = Kit(null, new[] { 1000 });
            kit.Rules.Filter = candidates => null;

            Assert.Throws<ArgumentException>(() => kit.Step());
        }

        [Test]
        public void FilterResultOutsideCandidates_Throws()
        {
            var kit = Kit(null, new[] { 1000 });
            kit.Rules.Filter = candidates => new[] { kit.Unit(0) };

            Assert.Throws<ArgumentException>(() => kit.Step());
        }

        [TestCase(TargetType.Self)]
        [TestCase(TargetType.Attacker)]
        public void SelfAndAttacker_DoNotAskTheFilter(TargetType type)
        {
            var kit = Kit(null, new[] { 1000 });
            var calls = 0;
            kit.On(TriggerType.TurnStart, 0, () =>
            {
                calls++;
                kit.Battle.SelectTargets(kit.Unit(0), type, type == TargetType.Attacker ? kit.Unit(1) : null);
                Assert.AreEqual(0, kit.Count("FilterTargets 0"));
            });

            kit.Step();

            Assert.AreEqual(1, calls);
        }

        /// <summary>보스의 행동 중에 효과가 묻는 대상.</summary>
        private static int[] AskDuringBossAction(int owner, TargetType type, int attacker)
        {
            var kit = new BattleTestKit(BossFirst());
            int[] ids = null;
            kit.On(TriggerType.BeforeAction, 1, () =>
                ids = Ids(kit.Battle.SelectTargets(kit.Unit(owner), type, kit.Unit(attacker)).NextHit()));
            kit.Step();
            return ids;
        }

        [Test]
        public void AttackerOfPlayer_IsTheBoss()
        {
            CollectionAssert.AreEqual(new[] { 1 }, AskDuringBossAction(0, TargetType.Attacker, 1));
        }

        [Test]
        public void AttackerOfMonster_IsThePlayer()
        {
            CollectionAssert.AreEqual(new[] { 0 }, AskDuringBossAction(1, TargetType.Attacker, 0));
        }

        [Test]
        public void DeadAttacker_GivesNoTarget()
        {
            var kit = Kit(null, new[] { 1000, 1000 });
            var calls = 0;
            kit.On(TriggerType.TurnStart, 0, () =>
            {
                calls++;
                kit.Kill(1);
                Assert.IsEmpty(kit.Battle.SelectTargets(kit.Unit(0), TargetType.Attacker, kit.Unit(1)).NextHit());
                AssertResolved(kit.Resolved()[0], new int[0], new int[0]);
            });

            kit.Step();

            Assert.AreEqual(1, calls);
        }

        [Test]
        public void Effect_KeepsOwnerAndSource()
        {
            var kit = Kit(null, new[] { 1000 });
            var calls = 0;
            kit.On(TriggerType.TurnStart, 0, () =>
            {
                calls++;
                var targets = kit.Battle.SelectTargets(kit.Unit(0), TargetType.Self,
                    sourceRef: new SourceRef(SourceKind.Companion, 0));

                var last = kit.Battle.State.Events.Last();
                Assert.AreEqual(TargetType.Self, targets.Type);
                CollectionAssert.AreEqual(new[] { 0 }, Ids(targets.NextHit()));
                Assert.AreEqual(EventType.TargetsResolved, last.Type);
                Assert.AreEqual(0, last.ActorId);
                Assert.AreEqual(SourceKind.Companion, last.SourceRef.Value.Kind);
                Assert.AreEqual(0, last.SourceRef.Value.Id);
            });

            kit.Step();

            Assert.AreEqual(1, calls);
        }

        [Test]
        public void EffectSingleEnemy_InAutoBattleTakesTheFrontEnemy()
        {
            var kit = Kit(null, new[] { 1000, 1000 });
            int[] ids = null;
            kit.On(TriggerType.TurnStart, 0, () =>
                ids = Ids(kit.Battle.SelectTargets(kit.Unit(0), TargetType.SingleEnemy).NextHit()));

            kit.Step();

            CollectionAssert.AreEqual(new[] { 1 }, ids);
        }

        [Test]
        public void EffectAfterTheEnd_GivesNoTargetAndNoEvent()
        {
            var kit = Kit(null, new[] { 1000, 1000 });
            var calls = 0;
            kit.Battle.Subscribe(TriggerType.BattleEnd, (t, u, s) =>
            {
                calls++;
                var before = kit.Snapshot();
                Assert.IsEmpty(kit.Battle.SelectTargets(kit.Unit(0), TargetType.SingleEnemy).NextHit());
                Assert.AreEqual(before, kit.Snapshot());
            });
            kit.On(TriggerType.TurnStart, 0, () => kit.Kill(0));

            kit.Step();

            Assert.AreEqual(1, calls);
        }

        private static void AssertEffectRejected(Action<BattleTestKit> call)
        {
            var kit = Kit(null, new[] { 1000 });
            var calls = 0;
            kit.On(TriggerType.TurnStart, 0, () =>
            {
                calls++;
                AssertRejected<ArgumentException>(kit, () => call(kit));
            });

            kit.Step();

            Assert.AreEqual(1, calls);
        }

        [Test]
        public void AttackerWithoutAttackerUnit_Throws()
        {
            AssertEffectRejected(kit => kit.Battle.SelectTargets(kit.Unit(0), TargetType.Attacker));
        }

        [Test]
        public void AttackerUnitForOtherType_Throws()
        {
            AssertEffectRejected(kit => kit.Battle.SelectTargets(kit.Unit(0), TargetType.SingleEnemy, kit.Unit(1)));
        }

        [Test]
        public void UnknownType_Throws()
        {
            AssertEffectRejected(kit => kit.Battle.SelectTargets(kit.Unit(0), (TargetType)99));
        }

        [Test]
        public void OwnerOfOtherBattle_Throws()
        {
            var other = Kit(null, new[] { 1000 });

            AssertEffectRejected(kit => kit.Battle.SelectTargets(other.Unit(0), TargetType.Self));
        }

        [Test]
        public void AttackerOfOtherBattle_Throws()
        {
            var other = Kit(null, new[] { 1000 });

            AssertEffectRejected(kit => kit.Battle.SelectTargets(kit.Unit(0), TargetType.Attacker, other.Unit(1)));
        }

        [Test]
        public void SelectTargetsOutsideStep_Throws()
        {
            var kit = Kit(null, new[] { 1000 });
            kit.Step();

            AssertRejected<InvalidOperationException>(kit,
                () => kit.Battle.SelectTargets(kit.Unit(0), TargetType.SingleEnemy));
        }

        [TestCase("throw")]
        [TestCase("null")]
        [TestCase("foreign")]
        public void SwallowedFilterException_StopsTheBattle(string failure)
        {
            var kit = Kit(null, new[] { 1000 });
            kit.Rules.Filter = candidates =>
            {
                if (failure == "throw") throw new NotSupportedException();
                return failure == "null" ? null : new[] { kit.Unit(0) };
            };
            kit.On(TriggerType.TurnStart, 0, () =>
            {
                try
                {
                    kit.Battle.SelectTargets(kit.Unit(0), TargetType.SingleEnemy);
                }
                catch (Exception)
                {
                }
            });

            Assert.Throws<InvalidOperationException>(() => kit.Step());

            Assert.IsFalse(kit.Battle.SetAutoBattle(false));
            Assert.IsFalse(kit.Battle.SetSpeed(2));
        }

        /// <summary>읽을 때마다 플레이어가 적을 때리려 하는 목록.</summary>
        private sealed class HittingList : IReadOnlyList<BattleUnit>
        {
            private readonly BattleTestKit _kit;
            private readonly IReadOnlyList<BattleUnit> _units;

            public HittingList(BattleTestKit kit, IReadOnlyList<BattleUnit> units)
            {
                _kit = kit;
                _units = units;
            }

            public int Count => _units.Count;
            public BattleUnit this[int index] => _units[index];

            public IEnumerator<BattleUnit> GetEnumerator()
            {
                _kit.DealPiercing(1, 1, 1);
                return _units.GetEnumerator();
            }

            System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
        }

        [Test]
        public void FilterResult_CannotChangeTheBattleWhenRead()
        {
            var kit = Kit(null, new[] { 1000 });
            kit.Rules.Filter = candidates => new HittingList(kit, candidates);

            Assert.Throws<InvalidOperationException>(() => kit.Step());

            Assert.AreEqual(1000, kit.Unit(1).CurrentHp);
        }

        [TestCase("TryGetPattern")]
        [TestCase("FilterTargets")]
        public void SettingsAfterExceptionWhileChoosing_AreRejected(string rule)
        {
            var kit = new BattleTestKit(BossFirst());
            if (rule == "TryGetPattern") kit.Rules.Pattern = unit => throw new NotSupportedException();
            else kit.Rules.OnFilterTargets = (battle, actor) => throw new NotSupportedException();
            Assert.Throws<NotSupportedException>(() => kit.Step());
            var before = kit.Snapshot();

            Assert.IsFalse(kit.Battle.SetAutoBattle(false));
            Assert.IsFalse(kit.Battle.SetSpeed(2));

            Assert.AreEqual(before, kit.Snapshot());
        }
    }
}
