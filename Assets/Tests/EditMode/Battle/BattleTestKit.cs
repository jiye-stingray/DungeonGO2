using System;
using System.Collections.Generic;
using System.Linq;
using DungeonGO2.Battle;
using NUnit.Framework;

namespace DungeonGO2.Tests.EditMode.Battle
{
    /// <summary>임시 규칙에 호출 기록과 바꿔 넣을 자리를 더한다.</summary>
    internal sealed class ScriptedRules : IBattleRules
    {
        private readonly TemporaryBattleRules _base = new TemporaryBattleRules();
        private readonly List<string> _log;

        public ScriptedRules(List<string> log)
        {
            _log = log;
        }

        public Func<BattleUnit, bool> CanActOverride;
        public Action<BattleSimulation, BattleUnit> OnFilterTargets;
        /// <summary>주면 후보 대신 이 결과를 돌려준다.</summary>
        public Func<IReadOnlyList<BattleUnit>, IReadOnlyList<BattleUnit>> Filter;
        /// <summary>판정 한 번이 임시 판정을 부르는 횟수.</summary>
        public int Hits = 1;
        public Action<BattleSimulation, BattleUnit> AfterResolve;
        /// <summary>주면 패턴이 있다고 답한다. 돌려준 null 은 일반 공격이다.</summary>
        public Func<BattleUnit, SkillInstance> Pattern;

        public bool CanAct(BattleSimulation battle, BattleUnit unit)
        {
            _log.Add("CanAct " + unit.UnitId);
            return CanActOverride?.Invoke(unit) ?? _base.CanAct(battle, unit);
        }

        public bool TryGetPattern(BattleSimulation battle, BattleUnit unit, out SkillInstance skill)
        {
            _log.Add("TryGetPattern " + unit.UnitId);
            skill = Pattern?.Invoke(unit);
            return Pattern != null;
        }

        public IReadOnlyList<BattleUnit> FilterTargets(BattleSimulation battle, BattleUnit actor,
            IReadOnlyList<BattleUnit> candidates)
        {
            _log.Add("FilterTargets " + actor.UnitId);
            OnFilterTargets?.Invoke(battle, actor);
            return Filter != null ? Filter(candidates) : _base.FilterTargets(battle, actor, candidates);
        }

        public void ResolveAction(BattleSimulation battle, BattleUnit actor, SkillInstance skill, TargetSelection targets)
        {
            _log.Add("Resolve " + actor.UnitId);
            for (var hit = 0; hit < Hits; hit++) _base.ResolveAction(battle, actor, skill, targets);
            AfterResolve?.Invoke(battle, actor);
        }
    }

    /// <summary>에너지 스탯 셋과 초기 에너지.</summary>
    internal sealed class EnergySetup
    {
        public readonly int Max;
        public readonly int Initial;
        public readonly int GainPerTurn;
        public readonly int GainPerBasic;

        public EnergySetup(int max, int initial, int gainPerTurn, int gainPerBasic)
        {
            Max = max;
            Initial = initial;
            GainPerTurn = gainPerTurn;
            GainPerBasic = gainPerBasic;
        }
    }

    /// <summary>전투 하나와, 트리거·규칙 자리가 불린 순서.</summary>
    internal sealed class BattleTestKit
    {
        public readonly List<string> Log = new List<string>();
        public readonly ScriptedRules Rules;
        public readonly BattleSimulation Battle;
        private int _steps;

        public BattleTestKit(BattleSetup setup)
        {
            Rules = new ScriptedRules(Log);
            Battle = new BattleSimulation(setup, Rules);
            foreach (TriggerType trigger in Enum.GetValues(typeof(TriggerType)))
            {
                // 피해마다 불려 턴의 순서를 가린다. 보는 테스트가 따로 등록한다.
                if (trigger == TriggerType.HitTaken) continue;
                Battle.Subscribe(trigger, (type, unit, source) =>
                    Log.Add(unit == null ? type.ToString() : type + " " + unit.UnitId));
            }
        }

        public BattleUnit Unit(int unitId) => Battle.State.Units[unitId];

        public void Kill(int unitId) => Hit(unitId, 99999, 0);

        /// <summary>쉴드와 스탯에 상관없이 HP 를 amount 만큼 깎는다.</summary>
        public DamageResult Hit(int targetId, int amount, int attackerId)
        {
            return Battle.DealDamage(new DamageRequest(Unit(attackerId), Unit(targetId), DamageKind.True) { FlatDamage = amount, PiercesShield = true });
        }

        public void On(TriggerType trigger, int unitId, Action action)
        {
            Battle.Subscribe(trigger, (type, unit, source) =>
            {
                if (unit.UnitId == unitId) action();
            });
        }

        /// <summary>끝나지 않는 전투가 테스트를 멈춰 세우지 않게 부른 횟수를 막는다.</summary>
        public StepResult Step(int count = 1)
        {
            var result = StepResult.Advanced;
            for (var i = 0; i < count; i++)
            {
                Assert.Less(_steps++, 10000, "the battle does not end");
                result = Battle.Step();
            }

            return result;
        }

        public EventType[] EventTypes() => Battle.State.Events.Select(e => e.Type).ToArray();

        /// <summary>순서 기록에서 그 줄이 나온 횟수.</summary>
        public int Count(string entry) => Log.Count(line => line == entry);

        /// <summary>유닛이 고른 행동을 순서대로.</summary>
        public ActionChosenPayload[] Choices(int unitId)
        {
            return Battle.State.Events
                .Where(e => e.ActorId == unitId)
                .Select(e => e.Payload)
                .OfType<ActionChosenPayload>()
                .ToArray();
        }

        public ActionChosenPayload[] PlayerChoices() => Choices(0);

        public int PlayerChoices(Chooser chooser) => PlayerChoices().Count(choice => choice.ChosenBy == chooser);

        /// <summary>남은 TargetsResolved 를 순서대로.</summary>
        public TargetsResolvedPayload[] Resolved()
        {
            return Battle.State.Events.Select(e => e.Payload).OfType<TargetsResolvedPayload>().ToArray();
        }

        /// <summary>energy 를 주지 않으면 상한과 충전이 0 이라 에너지가 바뀌지 않는다.</summary>
        public static UnitSetup Player(int hp = 1000, int atk = 1, int spd = 10, EnergySetup energy = null, params SkillDef[] skills)
        {
            return new UnitSetup
            {
                SourceId = "player",
                BaseStats = Stats(hp, atk, spd, energy),
                InitialEnergy = energy?.Initial ?? 0,
                Skills = skills.ToList()
            };
        }

        public static UnitSetup Enemy(int slot, int hp = 1000, int atk = 1, int spd = 5,
            UnitType unitType = UnitType.Normal, EnergySetup energy = null, params SkillDef[] skills)
        {
            return new UnitSetup
            {
                SourceId = "mon_slime_01",
                UnitType = unitType,
                SlotIndex = slot,
                BaseStats = Stats(hp, atk, spd, energy),
                InitialEnergy = energy?.Initial,
                Skills = skills.ToList()
            };
        }

        /// <summary>
        /// 적지 않은 스탯은 보정이 없는 값이다. changes 는 그 위에 덮어쓴다.
        /// Def 1 의 방어 층(100/101)을 DmgDealt 1 의 층(101/100)이 정확히 되돌려 피해가 공격력 × 계수다.
        /// </summary>
        public static StatBlock Stats(int hp = 1000, int atk = 100, int spd = 10, EnergySetup energy = null,
            params (StatType Stat, StatNumber Value)[] changes)
        {
            var values = new Dictionary<StatType, StatNumber>
            {
                { StatType.Hp, hp },
                { StatType.Atk, atk },
                { StatType.Def, 1 },
                { StatType.Spd, spd },
                { StatType.CritDmg, 150 },
                { StatType.Accuracy, 100 },
                { StatType.DmgDealt, 1 },
                { StatType.EnergyMax, energy?.Max ?? 0 },
                { StatType.EnergyGainPerTurn, energy?.GainPerTurn ?? 0 },
                { StatType.EnergyGainPerBasic, energy?.GainPerBasic ?? 0 }
            };
            foreach (var change in changes) values[change.Stat] = change.Value;
            return new StatBlock(stat => values.TryGetValue(stat, out var value) ? value : 0);
        }

        /// <summary>battle-config.json 과 같은 상한과 하한.</summary>
        public static StatLimits Limits(params (StatType Stat, StatRange Range)[] changes)
        {
            var ranges = new Dictionary<StatType, StatRange>
            {
                { StatType.Hp, new StatRange(1, null) },
                { StatType.Atk, new StatRange(1, null) },
                { StatType.Def, new StatRange(1, null) },
                { StatType.Spd, new StatRange(1, null) },
                { StatType.CritRate, new StatRange(0, 100) },
                { StatType.CritDmg, new StatRange(150, 500) },
                { StatType.Dodge, new StatRange(0, 60) },
                { StatType.Accuracy, new StatRange(0, 100) },
                { StatType.DmgTaken, new StatRange(-70, null) }
            };
            foreach (var change in changes) ranges[change.Stat] = change.Range;
            return new StatLimits(stat => ranges.TryGetValue(stat, out var range) ? range : new StatRange(0, null));
        }

        /// <summary>소수는 0.1 단위로 준다. 12.5 는 Tenths(125).</summary>
        public static StatNumber Tenths(long tenths) => StatNumber.FromTenths(tenths);

        public static StatModifier Flat(StatType stat, StatNumber value, StatSourceKind source = StatSourceKind.Buff, int sourceId = 0)
        {
            return new StatModifier(stat, ModifierKind.Flat, value, new StatSource(source, sourceId));
        }

        public static StatModifier Percent(StatType stat, StatNumber value, StatSourceKind source = StatSourceKind.Buff, int sourceId = 0)
        {
            return new StatModifier(stat, ModifierKind.Percent, value, new StatSource(source, sourceId));
        }

        /// <summary>"12.5" 를 스탯 값으로.</summary>
        public static StatNumber Number(string text)
        {
            var parts = text.Split('.');
            var tenths = long.Parse(parts[0]) * 10;
            if (parts.Length == 1) return Tenths(tenths);

            Assert.AreEqual(1, parts[1].Length, text);
            return Tenths(text.StartsWith("-") ? tenths - long.Parse(parts[1]) : tenths + long.Parse(parts[1]));
        }

        /// <summary>"+30 Equipment:1, -10% Buff" 를 한 스탯의 보정들로. 출처 번호를 적지 않으면 0 이다.</summary>
        public static StatModifier[] Modifiers(StatType stat, string text)
        {
            return text.Split(new[] { ", " }, StringSplitOptions.RemoveEmptyEntries).Select(part =>
            {
                var words = part.Split(' ');
                var from = words[1].Split(':');
                var source = (StatSourceKind)Enum.Parse(typeof(StatSourceKind), from[0]);
                var sourceId = from.Length == 1 ? 0 : int.Parse(from[1]);
                return words[0].EndsWith("%")
                    ? Percent(stat, Number(words[0].TrimEnd('%')), source, sourceId)
                    : Flat(stat, Number(words[0]), source, sourceId);
            }).ToArray();
        }

        public static SkillDef Skill(int cost, TargetType targetType = TargetType.SingleEnemy, int coefPercent = 100, string id = "skill")
        {
            var effect = targetType == TargetType.Self ? EffectType.Heal : EffectType.Damage;
            return new SkillDef(id, cost, targetType, effect, coefPercent);
        }

        public static BattleSetup Setup(UnitSetup player, params UnitSetup[] enemies)
        {
            return new BattleSetup
            {
                Seed = 1,
                Player = player,
                Enemies = enemies.ToList(),
                Config = Config(),
                AutoBattlePolicy = Policy(),
                AutoBattle = true
            };
        }

        /// <summary>편차가 없는 설정.</summary>
        public static BattleConfig Config()
        {
            return new BattleConfig { MaxEnemies = 5, MaxRounds = 50, SpeedOptions = new[] { 1, 2, 3 }, StatLimits = Limits(), Damage = Damage(0) };
        }

        /// <summary>편차 폭을 빼고 battle-config.json 과 같은 피해 설정.</summary>
        public static DamageConfig Damage(StatNumber variancePercent, int minDamage = 1) => new DamageConfig(100, minDamage, variancePercent);

        public static AutoBattlePolicy Policy(SkillPriority priority = SkillPriority.HighestCost)
        {
            return new AutoBattlePolicy(priority, 50, 3);
        }

        /// <summary>플레이어 1명과 슬라임 3마리. 편차는 데이터 파일과 같은 5 다.</summary>
        public static BattleSetup Sample(int seed)
        {
            var setup = Setup(Player(atk: 100),
                Enemy(0, hp: 300, atk: 40, spd: 8),
                Enemy(1, hp: 300, atk: 40, spd: 8),
                Enemy(2, hp: 300, atk: 40, spd: 8));
            setup.Seed = seed;
            setup.Config.Damage = Damage(5);
            return setup;
        }

        /// <summary>공격력 100, 코스트 1·2·3 스킬을 하나씩 가진 플레이어.</summary>
        public static UnitSetup SamplePlayer()
        {
            return Player(atk: 100, energy: new EnergySetup(3, 2, 0, 1), skills: new[]
            {
                Skill(1, coefPercent: 130, id: "skill_smash"),
                Skill(2, coefPercent: 150, id: "skill_fireball"),
                Skill(3, TargetType.AllEnemies, id: "skill_cleave")
            });
        }

        /// <summary>데이터 파일의 판에 나오는 플레이어와 슬라임의 스탯과 편차로 바꾼다. 나머지 값은 그대로다.</summary>
        private static void UseDataFileStats(BattleSetup setup)
        {
            setup.Config.Damage = Damage(5);
            setup.Player.BaseStats = Changed(setup.Player.BaseStats, (StatType.Def, 50), (StatType.CritRate, 5), (StatType.Dodge, 5), (StatType.DmgDealt, 0));
            foreach (var enemy in setup.Enemies) enemy.BaseStats = Changed(enemy.BaseStats, (StatType.Def, 20), (StatType.DmgDealt, 0));
        }

        /// <summary>플레이어의 공격이 언제나 빗나간다.</summary>
        public static BattleSetup Missing(BattleSetup setup)
        {
            setup.Player.BaseStats = Changed(setup.Player.BaseStats, (StatType.Accuracy, 0));
            return setup;
        }

        public static StatBlock Changed(StatBlock stats, params (StatType Stat, StatNumber Value)[] changes)
        {
            return new StatBlock(stat => changes.Where(change => change.Stat == stat).Select(change => change.Value).DefaultIfEmpty(stats[stat]).First());
        }

        /// <summary>sample-battle.json 과 같은 판.</summary>
        public static BattleSetup SampleBattle()
        {
            var setup = Sample(918273);
            setup.BattleId = "b_sample_001";
            setup.Player = SamplePlayer();
            UseDataFileStats(setup);
            return setup;
        }

        /// <summary>boss-battle.json 과 같은 판.</summary>
        public static BattleSetup BossBattle()
        {
            var boss = Enemy(0, hp: 600, atk: 50, spd: 9, unitType: UnitType.Boss, energy: new EnergySetup(3, 0, 0, 1),
                skills: new[] { Skill(2, coefPercent: 200, id: "skill_king_slam") });
            boss.SourceId = "mon_slime_king";
            var setup = Setup(SamplePlayer(), boss,
                Enemy(1, hp: 300, atk: 40, spd: 8),
                Enemy(2, hp: 300, atk: 40, spd: 8));
            setup.Seed = 918273;
            setup.BattleId = "b_boss_001";
            UseDataFileStats(setup);
            return setup;
        }

        /// <summary>stat-battle.json 과 같은 판.</summary>
        public static BattleSetup StatBattle()
        {
            var setup = BossBattle();
            setup.BattleId = "b_stat_001";
            setup.Player.Modifiers = Modifiers(StatType.Hp, "+200 Equipment:2")
                .Concat(Modifiers(StatType.Atk, "+30 Equipment:1, +20 Pet:1, +10% Equipment:3, +20% Run:1"))
                .Concat(Modifiers(StatType.Def, "+12.5% Equipment:2"))
                .Concat(Modifiers(StatType.Spd, "-3 Run:2"))
                .Concat(Modifiers(StatType.CritRate, "+12.5 Equipment:3, +8 Pet:2"))
                .Concat(Modifiers(StatType.Dodge, "+70 Equipment:4"))
                .Concat(Modifiers(StatType.EnergyMax, "+1 Talent:1"))
                .Concat(Modifiers(StatType.EnergyGainPerBasic, "+1 Talent:2"))
                .ToList();
            setup.Enemies[0].BaseStats = Stats(1000, 60, 9, new EnergySetup(3, 0, 0, 1));
            setup.Enemies[1].BaseStats = Stats(400, 45, 8);
            setup.Enemies[2].BaseStats = Stats(400, 45, 7);
            UseDataFileStats(setup);
            return setup;
        }

        /// <summary>damage-battle.json 과 같은 판.</summary>
        public static BattleSetup DamageBattle()
        {
            var setup = BossBattle();
            setup.BattleId = "b_damage_001";
            setup.Player.BaseStats = Changed(setup.Player.BaseStats, (StatType.CritRate, 50), (StatType.Dodge, 30));
            setup.Player.Modifiers = Modifiers(StatType.DmgDealt, "+10 Equipment:1")
                .Concat(Modifiers(StatType.SkillDmg, "+20 Run:1"))
                .Concat(Modifiers(StatType.BasicDmg, "+12.5 Talent:1"))
                .ToList();
            setup.Player.InitialShield = 60;

            setup.Enemies[0].BaseStats = Changed(setup.Enemies[0].BaseStats, (StatType.Hp, 500), (StatType.Def, 50), (StatType.CritRate, 20));
            setup.Enemies[0].Modifiers = Modifiers(StatType.DmgTaken, "-20 Equipment:2").ToList();
            setup.Enemies[0].InitialShield = 30;
            setup.Enemies[1].BaseStats = Changed(setup.Enemies[1].BaseStats, (StatType.Dodge, 30));
            setup.Enemies[2].BaseStats = Changed(setup.Enemies[2].BaseStats, (StatType.Def, 100), (StatType.Accuracy, 80));
            setup.Enemies[2].InitialShield = 40;
            return setup;
        }

        /// <summary>target-battle.json 과 같은 판.</summary>
        public static BattleSetup TargetBattle()
        {
            var player = Player(atk: 100, energy: new EnergySetup(3, 2, 0, 1), skills: new[]
            {
                Skill(1, TargetType.RandomEnemy, 120, "skill_arrow"),
                Skill(2, TargetType.LowestHpEnemy, 160, "skill_execute"),
                Skill(3, TargetType.AllEnemies, id: "skill_cleave")
            });
            var guard = Enemy(1, hp: 260, atk: 45, spd: 9, unitType: UnitType.Elite, energy: new EnergySetup(3, 0, 0, 1),
                skills: new[] { Skill(2, TargetType.AllEnemies, 150, "skill_guard_wave") });
            guard.SourceId = "mon_slime_guard";
            var setup = Setup(player,
                Enemy(0, hp: 300, atk: 40, spd: 8),
                guard,
                Enemy(2, hp: 200, atk: 40, spd: 8));
            setup.Seed = 918273;
            setup.BattleId = "b_target_001";
            UseDataFileStats(setup);
            return setup;
        }

        /// <summary>플레이어 턴마다 actions 를 하나씩 넣고(null 은 일반 공격), 다 쓰면 자동전투를 켠다.</summary>
        public static BattleTestKit PlayManual(BattleSetup setup, params int?[] actions)
        {
            return PlayTaps(setup, actions.Select(skill => (Array.Empty<int>(), skill)).ToArray());
        }

        /// <summary>PlayManual 과 같되 행동마다 먼저 Taps 를 차례로 탭한다.</summary>
        public static BattleTestKit PlayTaps(BattleSetup setup, params (int[] Taps, int? Skill)[] actions)
        {
            setup.AutoBattle = false;
            var kit = new BattleTestKit(setup);
            var used = 0;
            StepResult result;
            while ((result = kit.Step()) != StepResult.Ended)
            {
                if (result != StepResult.WaitingForInput) continue;
                if (used == actions.Length)
                {
                    kit.Battle.SetAutoBattle(true);
                    continue;
                }

                var (taps, skill) = actions[used++];
                foreach (var unitId in taps) Assert.IsTrue(kit.Battle.SetFocus(unitId));
                Assert.IsTrue(kit.Battle.SubmitAction(skill == null ? ActionType.BasicAttack : ActionType.Skill, skill));
            }

            Assert.AreEqual(actions.Length, used);
            return kit;
        }

        /// <summary>수동 전투를 첫 입력 대기까지 돌린다.</summary>
        public static BattleTestKit Waiting(BattleSetup setup, Action<BattleTestKit> subscribe = null)
        {
            setup.AutoBattle = false;
            var kit = new BattleTestKit(setup);
            subscribe?.Invoke(kit);
            Assert.AreEqual(StepResult.WaitingForInput, kit.Step());
            return kit;
        }

        /// <summary>내역 하나를 "최종 = 기본값 [고정치] [퍼센트] 잘렸는가" 로.</summary>
        public static string Text(StatBreakdown stat)
        {
            string Sources(IReadOnlyDictionary<StatSourceKind, StatNumber> sums) =>
                string.Join(",", sums.OrderBy(sum => sum.Key).Select(sum => sum.Key + ":" + sum.Value));

            return stat.Final + " = " + stat.Base + " [" + Sources(stat.FlatBySource) + "] [" + Sources(stat.PercentBySource) + "] " + stat.Clamped;
        }

        /// <summary>전투의 지금 모습. 두 번 찍어 바뀐 것이 없는지 본다.</summary>
        public string Snapshot()
        {
            var state = Battle.State;
            var units = state.Units.Select(unit => unit.CurrentHp + ":" + unit.Shield + ":" + unit.Energy + ":" + unit.IsAlive);
            return string.Join(" ", units) + " queue=" + string.Join(",", state.TurnQueue) + " index=" + state.TurnIndex +
                " round=" + state.Round + " phase=" + state.Phase + " auto=" + state.AutoBattle + " speed=" + state.Speed +
                " focus=" + state.Focus.UnitId + ":" + state.Focus.SetBy +
                " calls=" + Log.Count +
                " stats=" + string.Join(",", state.Units.SelectMany(unit => StatTypes.All.Select(stat => Text(unit.CurrentStats.Breakdown(stat))))) + "\n" + BattleLogText.Write(state);
        }

        /// <summary>예외를 던지고 전투는 그대로여야 한다.</summary>
        public static void AssertRejected<T>(BattleTestKit kit, Action call) where T : Exception
        {
            var before = kit.Snapshot();
            Assert.Throws<T>(() => call());
            Assert.AreEqual(before, kit.Snapshot());
        }

        /// <summary>1차 대상과 최종 대상, 바뀐 이유.</summary>
        public static void AssertResolved(TargetsResolvedPayload resolved, int[] requested, int[] final,
            bool fallback = false, bool filter = false)
        {
            CollectionAssert.AreEqual(requested, resolved.RequestedIds);
            CollectionAssert.AreEqual(final, resolved.ResolvedIds);
            Assert.AreEqual(fallback, resolved.FallbackApplied, "fallback");
            Assert.AreEqual(filter, resolved.FilterApplied, "filter");
        }

        /// <summary>전투를 만들 수 없고 오류가 field 를 가리킨다.</summary>
        public static void AssertRejected(BattleSetup setup, string field)
        {
            var exception = Assert.Throws<ArgumentException>(() => new BattleSimulation(setup, new TemporaryBattleRules()));
            StringAssert.Contains(field, exception.Message);
        }

        /// <summary>끝까지 마친 행동 턴 하나의 기록.</summary>
        public static string[] Turn(int id)
        {
            return new[]
            {
                "TurnStart " + id, "CanAct " + id, "FilterTargets " + id, "BeforeAction " + id,
                "Resolve " + id, "AfterAction " + id, "TurnEnd " + id
            };
        }

        /// <summary>"1,2,3" 을 수의 배열로. 배열 인자는 NUnit 판마다 테스트 이름이 다르게 찍혀 글로 받는다.</summary>
        public static int[] Numbers(string text) => text.Split(',').Select(int.Parse).ToArray();

        /// <summary>문자열과 문자열 배열을 순서대로 잇는다.</summary>
        public static string[] Sequence(params object[] parts)
        {
            return parts.SelectMany(part => part as string[] ?? new[] { (string)part }).ToArray();
        }
    }
}
