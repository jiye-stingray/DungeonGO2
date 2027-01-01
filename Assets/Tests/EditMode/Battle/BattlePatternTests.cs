using System;
using System.Linq;
using DungeonGO2.Battle;
using NUnit.Framework;
using static DungeonGO2.Tests.EditMode.Battle.BattleTestKit;

namespace DungeonGO2.Tests.EditMode.Battle
{
    /// <summary>기획서 12 규칙 4 행동 패턴. 보스는 플레이어 뒤에 행동하는 유닛 1 이다.</summary>
    public sealed class BattlePatternTests
    {
        private const string Basic = PatternPhase.BasicAttack;

        private static PatternPhase Phase(int hpBelowPercent, params string[] actions) => new PatternPhase(hpBelowPercent, actions);

        private static PatternDef Pattern(params PatternPhase[] phases) => new PatternDef("pattern", phases);

        /// <summary>에너지 0 에서 일반 공격마다 1 씩 모으는 보스. slam 은 코스트 2, roar 는 코스트 1 이다.</summary>
        private static UnitSetup Boss(PatternDef pattern, EnergySetup energy = null, int hp = 1000, params SkillDef[] more)
        {
            var skills = new[] { Skill(2, id: "slam"), Skill(1, id: "roar") }.Concat(more).ToArray();
            var boss = Enemy(0, hp: hp, unitType: UnitType.Boss, energy: energy ?? new EnergySetup(3, 0, 0, 1), skills: skills);
            boss.Pattern = pattern;
            return boss;
        }

        private static BattleTestKit Kit(UnitSetup boss) => new BattleTestKit(Setup(Player(hp: 100000), boss));

        /// <summary>보스가 고른 행동을 basic 또는 스킬 id 로.</summary>
        private static string[] Actions(BattleTestKit kit)
        {
            return kit.Choices(1).Select(choice => choice.SkillInstanceId == null
                ? Basic
                : kit.Unit(1).Skills.Single(skill => skill.InstanceId == choice.SkillInstanceId).Def.Id).ToArray();
        }

        /// <summary>보스가 turns 번 행동할 때까지 나아간다.</summary>
        private static void BossActs(BattleTestKit kit, int turns)
        {
            while (kit.Choices(1).Length < turns && kit.Battle.State.Result == Result.None) kit.Step();
        }

        [Test]
        public void Actions_RepeatInOrder()
        {
            var kit = Kit(Boss(Pattern(Phase(100, Basic, Basic, "slam"))));

            BossActs(kit, 6);

            CollectionAssert.AreEqual(new[] { Basic, Basic, "slam", Basic, Basic, "slam" }, Actions(kit));
            Assert.IsTrue(kit.Choices(1).All(choice => choice.ChosenBy == Chooser.Pattern));
        }

        /// <summary>행동 id 는 같은 id 의 패시브가 있어도 능동 스킬을 가리킨다. 검사와 전투가 같은 판정을 쓴다.</summary>
        [Test]
        public void PatternAction_NamesTheActiveSkillOfThatId()
        {
            var boss = Boss(Pattern(Phase(100, "slam")), new EnergySetup(3, 3, 0, 1));
            boss.Skills.Add(new SkillSetup(Passive("slam", SkillTrigger.OnBattleStart, TargetType.Self, new EnergyEffect(1)), boss.Skills[0].Source));
            var kit = Kit(boss);

            BossActs(kit, 1);

            var chosen = kit.Choices(1).Single().SkillInstanceId;
            Assert.AreEqual(SkillKind.Active, kit.Unit(1).Skills.Single(skill => skill.InstanceId == chosen).Def.Kind);
        }

        [Test]
        public void ShortOfEnergy_AttacksAndKeepsThePlace()
        {
            var kit = Kit(Boss(Pattern(Phase(100, "slam", "roar"))));

            BossActs(kit, 1);
            Assert.AreEqual(0, kit.Unit(1).PatternPosition);
            BossActs(kit, 5);

            // 0 → 1 → 2 에서 slam, 0 → 1 에서 roar, 그다음 slam 은 다시 모은다.
            CollectionAssert.AreEqual(new[] { Basic, Basic, "slam", Basic, "roar" }, Actions(kit));
        }

        [Test]
        public void NextPhase_StartsAtTheOwnTurnFromItsFirstAction()
        {
            var boss = Boss(Pattern(Phase(100, Basic, Basic, "slam"), Phase(50, "roar", Basic)), new EnergySetup(3, 3, 0, 1));
            var kit = Kit(boss);
            // 2라운드의 보스 차례 앞에서 HP 를 절반으로 만든다. 단계는 보스 턴이 시작될 때 바뀐다.
            kit.On(TriggerType.TurnEnd, 0, () =>
            {
                if (kit.Battle.State.Round >= 2 && kit.Unit(1).CurrentHp > 500) kit.DealPiercing(1, kit.Unit(1).CurrentHp - 500, 0);
            });
            BossActs(kit, 1);
            Assert.AreEqual(0, kit.Unit(1).PatternPhase);

            BossActs(kit, 3);

            CollectionAssert.AreEqual(new[] { Basic, "roar", Basic }, Actions(kit));
            Assert.AreEqual(1, kit.Unit(1).PatternPhase);
        }

        [Test]
        public void HpDroppingDuringTheOwnAction_ChangesThePhaseOnTheNextTurn()
        {
            // 플레이어는 행동하지 못하고, 보스가 때릴 때마다 반격으로 HP 의 1% 를 깎는다.
            var counter = Passive("counter", SkillTrigger.OnHitTaken, TargetType.Attacker, new DamageEffect(1000));
            var player = Stunned(Player(hp: 100000, atk: 20));
            player.Skills.Add(new SkillSetup(counter, SkillSource.Run));
            var boss = Boss(Pattern(Phase(100, Basic, "slam"), Phase(99, "roar")), new EnergySetup(3, 3, 0, 1), hp: 20000);
            var kit = new BattleTestKit(Setup(player, boss));

            BossActs(kit, 1);
            Assert.AreEqual(19800, kit.Unit(1).CurrentHp);
            Assert.AreEqual(0, kit.Unit(1).PatternPhase);
            BossActs(kit, 2);

            CollectionAssert.AreEqual(new[] { Basic, "roar" }, Actions(kit));
        }

        [Test]
        public void ManyPhasesPassed_GoesToTheLastOne()
        {
            var boss = Boss(Pattern(Phase(100, Basic), Phase(70, "roar"), Phase(40, "slam")), new EnergySetup(3, 3, 0, 1));
            var kit = Kit(boss);
            kit.On(TriggerType.TurnEnd, 0, () => { if (kit.Unit(1).CurrentHp > 300) kit.DealPiercing(1, kit.Unit(1).CurrentHp - 300, 0); });

            BossActs(kit, 1);

            CollectionAssert.AreEqual(new[] { "slam" }, Actions(kit));
            Assert.AreEqual(2, kit.Unit(1).PatternPhase);
        }

        [Test]
        public void HealingAboveTheLine_DoesNotGoBack()
        {
            var heal = Skill(1, TargetType.Self, coefPercent: 10000, id: "mend");
            var boss = Boss(Pattern(Phase(100, Basic), Phase(50, "mend", Basic, "roar")), new EnergySetup(3, 3, 0, 1), hp: 200, more: heal);
            var kit = Kit(boss);
            kit.On(TriggerType.TurnEnd, 0, () => { if (kit.Unit(1).PatternPhase == 0 && kit.Unit(1).CurrentHp > 80) kit.DealPiercing(1, 120, 0); });

            BossActs(kit, 3);

            CollectionAssert.AreEqual(new[] { "mend", Basic, "roar" }, Actions(kit));
            Assert.Greater(kit.Unit(1).CurrentHp, 100);
            Assert.AreEqual(1, kit.Unit(1).PatternPhase);
        }

        [Test]
        public void StunnedTurn_KeepsThePlace()
        {
            var bash = Active(1, TargetType.SingleEnemy, "bash", new ApplyStatusEffect(Stun, chance: 100, durationTurns: 1));
            var player = Player(hp: 100000, energy: new EnergySetup(3, 1, 0, 0), skills: bash);
            var kit = new BattleTestKit(Setup(player, Boss(Pattern(Phase(100, "roar", Basic)), new EnergySetup(3, 3, 0, 1))));

            kit.Step(2);
            Assert.AreEqual(1, kit.Battle.State.Events.Count(e => e.Type == EventType.ActionSkipped && e.ActorId == 1));
            Assert.AreEqual(0, kit.Unit(1).PatternPosition);
            BossActs(kit, 2);

            CollectionAssert.AreEqual(new[] { "roar", Basic }, Actions(kit));
        }

        [Test]
        public void EntryPassive_IsAnOnHpBelowPassiveOfTheMonster()
        {
            var howl = Passive("howl", SkillTrigger.OnHpBelow, TargetType.Self, new ShieldEffect(maxHpPercent: 10));
            var boss = Boss(Pattern(Phase(100, Basic), Phase(50, "roar")), new EnergySetup(3, 3, 0, 1));
            boss.Skills.Add(new SkillSetup(howl, SkillSource.Monster));
            var kit = Kit(boss);
            kit.On(TriggerType.TurnEnd, 0, () => { if (kit.Unit(1).CurrentHp > 500) kit.DealPiercing(1, kit.Unit(1).CurrentHp - 500, 0); });

            BossActs(kit, 2);

            CollectionAssert.AreEqual(new[] { "1 howl" }, kit.Fired());
            CollectionAssert.AreEqual(new[] { "roar", "roar" }, Actions(kit));
            Assert.AreEqual(1, kit.Unit(1).PatternPhase);
        }

        [Test]
        public void Pattern_UsesNoRandom()
        {
            string[] Run(int seed)
            {
                var setup = Setup(Player(hp: 100000), Boss(Pattern(Phase(100, Basic, "roar", "slam", Basic))));
                setup.Seed = seed;
                var kit = new BattleTestKit(setup);
                BossActs(kit, 8);
                return Actions(kit);
            }

            var first = Run(1);
            foreach (var seed in new[] { 2, 918273, -5 }) CollectionAssert.AreEqual(first, Run(seed));
        }

        [Test]
        public void UnitWithoutPattern_HasNoPatternPlace()
        {
            var kit = new BattleTestKit(Setup(Player(), Enemy(0)));

            Assert.IsNull(kit.Unit(1).PatternPhase);
            Assert.IsNull(kit.Unit(1).PatternPosition);
        }

        [TestCase(new[] { 90 }, "first phase must start at hpBelowPercent 100")]
        [TestCase(new[] { 100, 50, 50 }, "must get lower")]
        [TestCase(new[] { 100, 60, 70 }, "must get lower")]
        public void WrongPhaseLines_AreRejected(int[] lines, string message)
        {
            var error = Assert.Throws<ArgumentException>(() => Pattern(lines.Select(line => Phase(line, Basic)).ToArray()));
            StringAssert.Contains(message, error.Message);
        }

        [TestCase(0)]
        [TestCase(101)]
        public void PhaseLineOutOfRange_IsRejected(int line)
        {
            Assert.Throws<ArgumentException>(() => Phase(line, Basic));
        }

        [Test]
        public void EmptyPattern_IsRejected()
        {
            Assert.Throws<ArgumentException>(() => Phase(100));
            Assert.Throws<ArgumentException>(() => Phase(100, Basic, ""));
            Assert.Throws<ArgumentException>(() => Pattern());
            Assert.Throws<ArgumentException>(() => new PatternDef("", new[] { Phase(100, Basic) }));
        }

        [Test]
        public void PatternOfThePlayer_IsRejected()
        {
            var player = Player(energy: new EnergySetup(3, 0, 0, 1));
            player.Pattern = Pattern(Phase(100, Basic));

            StringAssert.Contains("only for enemies", Assert.Throws<ArgumentException>(() => new BattleTestKit(Setup(player, Enemy(0)))).Message);
        }

        [Test]
        public void PatternOfAUnitWithoutEnergy_IsRejected()
        {
            var normal = Enemy(0);
            normal.Pattern = Pattern(Phase(100, Basic));

            StringAssert.Contains("only for units with energy", Assert.Throws<ArgumentException>(() => new BattleTestKit(Setup(Player(), normal))).Message);
        }

        [TestCase("smash")]
        [TestCase("howl")]
        public void PatternSkillTheUnitCannotUse_IsRejected(string action)
        {
            var boss = Boss(Pattern(Phase(100, Basic, action)));
            boss.Skills.Add(new SkillSetup(Passive("howl", SkillTrigger.OnBattleStart, TargetType.Self, new ShieldEffect(maxHpPercent: 1)), SkillSource.Monster));

            StringAssert.Contains(action + " must be one active skill", Assert.Throws<ArgumentException>(() => Kit(boss)).Message);
        }
    }
}
