using System.Collections.Generic;
using System.Linq;

namespace DungeonGO2.Battle
{
    /// <summary>시점마다 어느 패시브가 발동하는지 정하고 효과를 실행시킨다. 죽은 유닛의 패시브는 발동하지 않는다.</summary>
    internal sealed class PassiveSkills
    {
        private readonly BattleSimulation _battle;
        private readonly SkillEffects _effects;
        /// <summary>패시브의 효과를 실행하는 중이다. 이때 일어난 일은 행동, 피격, 처치 패시브를 부르지 않는다.</summary>
        private bool _running;

        public PassiveSkills(BattleSimulation battle, SkillEffects effects)
        {
            _battle = battle;
            _effects = effects;
        }

        /// <summary>유닛 하나의 턴이 시작된다. 모든 유닛의 발동 횟수를 되돌린다.</summary>
        public void StartTurn()
        {
            foreach (var skill in _battle.State.Units.SelectMany(unit => unit.Skills)) skill.TriggersThisTurn = 0;
        }

        /// <summary>주인이 정해지지 않은 시점. 플레이어부터 슬롯 순으로 부른다.</summary>
        public void FireAll(SkillTrigger trigger)
        {
            foreach (var unit in _battle.State.Units) Fire(trigger, unit);
        }

        /// <summary>
        /// unit 의 패시브 중 trigger 인 것을 목록 순서로 발동한다. given 은 트리거가 주는 대상이다.
        /// action 은 발동시킨 행동이고, 행동을 정해 둔 패시브는 그 행동일 때만 발동한다.
        /// </summary>
        public void Fire(SkillTrigger trigger, BattleUnit unit, IReadOnlyList<BattleUnit> given = null, ActionType? action = null)
        {
            if (_running && (trigger == SkillTrigger.OnAttack || trigger == SkillTrigger.OnHitTaken || trigger == SkillTrigger.OnKill)) return;

            // 조건은 효과를 하나라도 실행하기 전에 모두 본다. 앞의 패시브가 바꾼 HP 와 최대 HP 는 뒤의 임계치에 끼어들지 않는다.
            var ready = unit.Skills.Where(skill => skill.Def.Trigger == trigger && (skill.Def.TriggerAction == null || skill.Def.TriggerAction == action) && IsReady(unit, skill))
                .ToArray();
            if (trigger == SkillTrigger.OnHpBelow)
                foreach (var skill in ready) skill.HpBelowFired = true;

            foreach (var skill in ready)
            {
                if (_battle.IsOver || !unit.IsAlive) return;
                if (!_battle.Succeeds(skill.Def.Chance)) continue;

                if (trigger != SkillTrigger.OnEveryNRounds) skill.TriggersThisTurn++;
                _battle.BeginActivation(ActivationKind.Passive, skill.InstanceId, trigger);
                _battle.RecordSkill(EventType.PassiveTriggered, skill, null, new PassiveTriggeredPayload(skill.InstanceId, trigger));

                var outer = _running;
                _running = true;
                _effects.Run(unit, skill, null, given);
                _running = outer;
                _battle.EndActivation();
            }
        }

        /// <summary>확률을 굴리기 전의 조건.</summary>
        private bool IsReady(BattleUnit unit, SkillInstance skill)
        {
            var def = skill.Def;
            if (def.Trigger == SkillTrigger.OnEveryNRounds) return _battle.State.Round % def.TriggerParam.Value == 0;
            if (def.Trigger == SkillTrigger.OnHpBelow) return !skill.HpBelowFired && (long)unit.CurrentHp * 100 <= (long)unit.MaxHp * def.TriggerParam.Value;
            return skill.TriggersThisTurn < def.MaxTriggersPerTurn;
        }
    }
}
