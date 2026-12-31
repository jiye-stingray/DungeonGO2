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
        private readonly TemporaryBattleRules _base;
        private readonly List<string> _log;

        public ScriptedRules(List<string> log, int spread)
        {
            _base = new TemporaryBattleRules(spread);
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
        /// <summary>판정이 아무 피해도 주지 않는다.</summary>
        public bool Miss;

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
            for (var hit = 0; hit < Hits && !Miss; hit++) _base.ResolveAction(battle, actor, skill, targets);
            AfterResolve?.Invoke(battle, actor);
        }
    }

    /// <summary>전투 하나와, 트리거·규칙 자리가 불린 순서.</summary>
    internal sealed class BattleTestKit
    {
        public readonly List<string> Log = new List<string>();
        public readonly ScriptedRules Rules;
        public readonly BattleSimulation Battle;
        private int _steps;

        public BattleTestKit(BattleSetup setup, int spread = 0)
        {
            Rules = new ScriptedRules(Log, spread);
            Battle = new BattleSimulation(setup, Rules);
            foreach (TriggerType trigger in Enum.GetValues(typeof(TriggerType)))
            {
                Battle.Subscribe(trigger, (type, unit, source) =>
                    Log.Add(unit == null ? type.ToString() : type + " " + unit.UnitId));
            }
        }

        public BattleUnit Unit(int unitId) => Battle.State.Units[unitId];

        public void Kill(int unitId) => Battle.ApplyDamage(Unit(unitId), 99999, Unit(0));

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
        public static UnitSetup Player(int hp = 1000, int atk = 1, int spd = 10, EnergyConfig energy = null, params SkillDef[] skills)
        {
            return new UnitSetup
            {
                SourceId = "player",
                Stats = new StatBlock { Hp = hp, Atk = atk, Spd = spd },
                EnergyConfig = energy ?? new EnergyConfig(0, 0, 0, 0),
                Skills = skills.ToList()
            };
        }

        public static UnitSetup Enemy(int slot, int hp = 1000, int atk = 1, int spd = 5,
            UnitType unitType = UnitType.Normal, EnergyConfig energy = null, params SkillDef[] skills)
        {
            return new UnitSetup
            {
                SourceId = "mon_slime_01",
                UnitType = unitType,
                SlotIndex = slot,
                Stats = new StatBlock { Hp = hp, Atk = atk, Spd = spd },
                EnergyConfig = energy,
                Skills = skills.ToList()
            };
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

        public static BattleConfig Config()
        {
            return new BattleConfig { MaxEnemies = 5, MaxRounds = 50, SpeedOptions = new[] { 1, 2, 3 } };
        }

        public static AutoBattlePolicy Policy(SkillPriority priority = SkillPriority.HighestCost)
        {
            return new AutoBattlePolicy(priority, 50, 3);
        }

        /// <summary>플레이어 1명과 슬라임 3마리. 피해 폭 5 로 돌린다.</summary>
        public static BattleSetup Sample(int seed)
        {
            var setup = Setup(Player(atk: 100),
                Enemy(0, hp: 300, atk: 40, spd: 8),
                Enemy(1, hp: 300, atk: 40, spd: 8),
                Enemy(2, hp: 300, atk: 40, spd: 8));
            setup.Seed = seed;
            return setup;
        }

        /// <summary>공격력 100, 코스트 1·2·3 스킬을 하나씩 가진 플레이어.</summary>
        public static UnitSetup SamplePlayer()
        {
            return Player(atk: 100, energy: new EnergyConfig(3, 2, 0, 1), skills: new[]
            {
                Skill(1, coefPercent: 130, id: "skill_smash"),
                Skill(2, coefPercent: 150, id: "skill_fireball"),
                Skill(3, TargetType.AllEnemies, id: "skill_cleave")
            });
        }

        /// <summary>boss-battle.json 과 같은 판.</summary>
        public static BattleSetup BossBattle()
        {
            var boss = Enemy(0, hp: 600, atk: 50, spd: 9, unitType: UnitType.Boss, energy: new EnergyConfig(3, 0, 0, 1),
                skills: new[] { Skill(2, coefPercent: 200, id: "skill_king_slam") });
            boss.SourceId = "mon_slime_king";
            var setup = Setup(SamplePlayer(), boss,
                Enemy(1, hp: 300, atk: 40, spd: 8),
                Enemy(2, hp: 300, atk: 40, spd: 8));
            setup.Seed = 918273;
            return setup;
        }

        /// <summary>target-battle.json 과 같은 판.</summary>
        public static BattleSetup TargetBattle()
        {
            var player = Player(atk: 100, energy: new EnergyConfig(3, 2, 0, 1), skills: new[]
            {
                Skill(1, TargetType.RandomEnemy, 120, "skill_arrow"),
                Skill(2, TargetType.LowestHpEnemy, 160, "skill_execute"),
                Skill(3, TargetType.AllEnemies, id: "skill_cleave")
            });
            var guard = Enemy(1, hp: 260, atk: 45, spd: 9, unitType: UnitType.Elite, energy: new EnergyConfig(3, 0, 0, 1),
                skills: new[] { Skill(2, TargetType.AllEnemies, 150, "skill_guard_wave") });
            guard.SourceId = "mon_slime_guard";
            var setup = Setup(player,
                Enemy(0, hp: 300, atk: 40, spd: 8),
                guard,
                Enemy(2, hp: 200, atk: 40, spd: 8));
            setup.Seed = 918273;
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
            var kit = new BattleTestKit(setup, 5);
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

        /// <summary>전투의 지금 모습. 두 번 찍어 바뀐 것이 없는지 본다.</summary>
        public string Snapshot()
        {
            var state = Battle.State;
            var units = state.Units.Select(unit => unit.CurrentHp + ":" + unit.Energy + ":" + unit.IsAlive);
            return string.Join(" ", units) + " queue=" + string.Join(",", state.TurnQueue) + " index=" + state.TurnIndex +
                " round=" + state.Round + " phase=" + state.Phase + " auto=" + state.AutoBattle + " speed=" + state.Speed +
                " focus=" + state.Focus.UnitId + ":" + state.Focus.SetBy +
                " calls=" + Log.Count + "\n" + BattleLogText.Write(state);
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
            var exception = Assert.Throws<ArgumentException>(() => new BattleSimulation(setup, new TemporaryBattleRules(5)));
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
