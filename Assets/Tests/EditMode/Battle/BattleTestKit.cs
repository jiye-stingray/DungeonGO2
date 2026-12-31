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
        public Action<BattleSimulation, BattleUnit> AfterResolve;

        public void GainEnergy(BattleSimulation battle, BattleUnit unit)
        {
            _log.Add("GainEnergy " + unit.UnitId);
            _base.GainEnergy(battle, unit);
        }

        public bool CanAct(BattleSimulation battle, BattleUnit unit)
        {
            _log.Add("CanAct " + unit.UnitId);
            return CanActOverride?.Invoke(unit) ?? _base.CanAct(battle, unit);
        }

        public ActionType ChooseAction(BattleSimulation battle, BattleUnit unit)
        {
            _log.Add("ChooseAction " + unit.UnitId);
            return _base.ChooseAction(battle, unit);
        }

        public IReadOnlyList<BattleUnit> SelectTargets(BattleSimulation battle, BattleUnit actor, ActionType action)
        {
            _log.Add("SelectTargets " + actor.UnitId);
            return _base.SelectTargets(battle, actor, action);
        }

        public void ResolveAction(BattleSimulation battle, BattleUnit actor, ActionType action, IReadOnlyList<BattleUnit> targets)
        {
            _log.Add("Resolve " + actor.UnitId);
            _base.ResolveAction(battle, actor, action, targets);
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

        public static UnitSetup Player(int hp = 1000, int atk = 1, int spd = 10, int? energy = null)
        {
            return new UnitSetup { SourceId = "player", Stats = new StatBlock { Hp = hp, Atk = atk, Spd = spd }, Energy = energy };
        }

        public static UnitSetup Enemy(int slot, int hp = 1000, int atk = 1, int spd = 5, int? energy = null)
        {
            return new UnitSetup
            {
                SourceId = "mon_slime_01",
                UnitType = UnitType.Normal,
                SlotIndex = slot,
                Stats = new StatBlock { Hp = hp, Atk = atk, Spd = spd },
                Energy = energy
            };
        }

        public static BattleSetup Setup(UnitSetup player, params UnitSetup[] enemies)
        {
            return new BattleSetup
            {
                Seed = 1,
                Player = player,
                Enemies = enemies.ToList(),
                Config = Config(),
                AutoBattle = true
            };
        }

        public static BattleConfig Config()
        {
            return new BattleConfig { MaxEnemies = 5, MaxRounds = 50, SpeedOptions = new[] { 1, 2, 3 } };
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

        /// <summary>끝까지 마친 행동 턴 하나의 기록.</summary>
        public static string[] Turn(int id, bool energy = false)
        {
            var turn = new List<string> { "TurnStart " + id };
            if (energy) turn.Add("GainEnergy " + id);
            turn.AddRange(new[]
            {
                "CanAct " + id, "ChooseAction " + id, "SelectTargets " + id, "BeforeAction " + id,
                "Resolve " + id, "AfterAction " + id, "TurnEnd " + id
            });
            return turn.ToArray();
        }

        /// <summary>문자열과 문자열 배열을 순서대로 잇는다.</summary>
        public static string[] Sequence(params object[] parts)
        {
            return parts.SelectMany(part => part as string[] ?? new[] { (string)part }).ToArray();
        }
    }
}
