using System.Collections.Generic;
using System.Linq;

namespace DungeonGO2.Battle
{
    /// <summary>상태를 붙이고 떼는 하나뿐인 자리. 피해, 스탯, 쉴드, 기록은 BattleSimulation 의 창구에 맡긴다.</summary>
    internal sealed class Statuses
    {
        private readonly BattleSimulation _battle;
        private int _nextInstanceId;
        /// <summary>유닛 턴의 번호. 부여된 그 턴에는 남은 턴을 줄이지 않는다.</summary>
        private int _turn;

        public Statuses(BattleSimulation battle)
        {
            _battle = battle;
        }

        /// <summary>이 턴에 틱할 지속 피해를 붙은 순서로 준다. 이 뒤에 붙는 것은 다음 턴부터다.</summary>
        public IReadOnlyList<StatusInstance> StartTurn(BattleUnit unit)
        {
            _turn++;
            return unit.StatusList.Where(status => status.Def.Category == StatusCategory.Dot).ToArray();
        }

        /// <summary>면역과 중첩을 보고 붙이거나 갱신한다. 무시되면 이벤트가 없다. 확률은 부르기 전에 굴린다.</summary>
        public void Apply(BattleUnit target, SkillInstance skill, StatusGrant grant)
        {
            var def = grant.Status;
            if (_battle.IsOver || !target.IsAlive || target.ImmuneCategories.Contains(def.Category)) return;

            var status = Attached(target, skill, def);
            var refreshed = status != null;
            if (refreshed && def.RefreshMode == RefreshMode.Ignore) return;

            if (!refreshed)
            {
                status = new StatusInstance(_nextInstanceId++, def);
                target.StatusList.Add(status);
            }

            var owner = _battle.State.Units[skill.OwnerUnitId];
            status.Take(grant, skill, owner.Stats[StatType.Atk].Whole, _turn);
            _battle.RecordSkill(EventType.StatusApplied, skill, target,
                new StatusAppliedPayload(status.InstanceId, def.Id, status.Stacks, status.RemainingTurns, refreshed));
            if (def.StatModifier != null) _battle.Recalculate(target, def.StatModifier.Stat, owner, skill.SourceRef);
        }

        /// <summary>StartTurn 이 준 지속 피해를 차례로 준다. 죽거나 전투가 끝나면 멈춘다.</summary>
        public void Tick(BattleUnit unit, IReadOnlyList<StatusInstance> dots)
        {
            foreach (var status in dots)
            {
                if (_battle.IsOver || !unit.IsAlive) return;
                _battle.DealTick(unit, status);
            }
        }

        /// <summary>이 유닛의 행동을 막는 상태. 없으면 null 이다.</summary>
        public StatusInstance Blocker(BattleUnit unit) => unit.StatusList.FirstOrDefault(status => status.Def.Category == StatusCategory.Control);

        /// <summary>유닛의 턴이 끝나 남은 턴을 하나 줄이고, 0 이 된 것을 뗀다.</summary>
        public void CountDown(BattleUnit unit)
        {
            foreach (var status in unit.StatusList.Where(status => status.RemainingTurns.HasValue && status.AppliedTurn != _turn).ToArray())
            {
                // 앞의 쉴드가 끝나며 함께 치워졌을 수 있다.
                if (!unit.StatusList.Contains(status)) continue;
                status.RemainingTurns--;
                if (status.RemainingTurns > 0) continue;
                _battle.BeginStatus(status);
                Detach(unit, status, EventType.StatusExpired, new StatusExpiredPayload(status.InstanceId, status.Def.Id));
                if (unit.Shield == 0) ClearShields(unit);
                _battle.EndActivation();
            }
        }

        /// <summary>쉴드가 0 이 됐다. 남은 시한 쉴드가 나중에 받을 쉴드를 깎지 않게 모두 치운다.</summary>
        public void ClearShields(BattleUnit unit)
        {
            foreach (var status in unit.StatusList.Where(status => status.Def.Category == StatusCategory.Shield).ToArray())
            {
                Remove(unit, status, StatusRemoval.ShieldBroken);
            }
        }

        public void Clear(BattleUnit unit, StatusRemoval reason)
        {
            while (unit.StatusList.Count > 0) Remove(unit, unit.StatusList[0], reason);
        }

        /// <summary>새 부여가 합쳐지거나 막힐, 이미 붙은 상태.</summary>
        private static StatusInstance Attached(BattleUnit target, SkillInstance skill, StatusDef def)
        {
            switch (def.Category)
            {
                case StatusCategory.Shield:
                    // 부여량과 만료가 저마다 다르다.
                    return null;
                case StatusCategory.Control:
                    return target.StatusList.FirstOrDefault(status => status.Def.Category == StatusCategory.Control);
                case StatusCategory.StatMod:
                    return target.StatusList.FirstOrDefault(status => status.Def.Category == StatusCategory.StatMod && status.Skill == skill && status.Def.IsSameStatMod(def));
                default:
                    return target.StatusList.FirstOrDefault(status => status.Def == def);
            }
        }

        private void Remove(BattleUnit unit, StatusInstance status, StatusRemoval reason)
        {
            Detach(unit, status, EventType.StatusRemoved, new StatusRemovedPayload(status.InstanceId, status.Def.Id, reason));
        }

        private void Detach(BattleUnit unit, StatusInstance status, EventType type, object payload)
        {
            unit.StatusList.Remove(status);
            _battle.RecordSkill(type, status.Skill, unit, payload);
            if (status.Def.StatModifier != null) _battle.Recalculate(unit, status.Def.StatModifier.Stat, _battle.State.Units[status.SourceUnitId], status.SourceRef);
            if (status.ShieldGranted > 0) _battle.TakeShield(unit, status.ShieldGranted, status.Skill);
        }
    }
}
