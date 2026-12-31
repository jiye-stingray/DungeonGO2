using System;
using System.Collections.Generic;
using System.Linq;

namespace DungeonGO2.Battle
{
    /// <summary>행동이나 효과 하나의 대상. 판정하는 쪽은 히트마다 NextHit() 을 부른다.</summary>
    public sealed class TargetSelection
    {
        private readonly BattleSimulation _battle;
        /// <summary>트리거가 준 대상. Attacker 와 ActionTarget 만 쓴다.</summary>
        private readonly IReadOnlyList<BattleUnit> _given;
        private readonly TargetRule _rule;
        private IReadOnlyList<BattleUnit> _targets = Array.Empty<BattleUnit>();
        private IReadOnlyList<int> _requestedIds;
        private bool _filtered;
        private bool _hit;

        internal TargetSelection(BattleSimulation battle, BattleUnit owner, TargetType type, IReadOnlyList<BattleUnit> given,
            TargetRule rule)
        {
            _battle = battle;
            _given = given;
            _rule = rule;
            Owner = owner;
            Type = type;
        }

        public TargetType Type { get; }

        internal BattleUnit Owner { get; }

        private bool RepicksEveryHit => Type == TargetType.RandomEnemy || Type == TargetType.LowestHpEnemy;

        /// <summary>타겟 지정 단계의 1차 대상을 고르고 그 번호를 준다.</summary>
        internal IReadOnlyList<int> Choose()
        {
            if (Type == TargetType.Self) _targets = Living(new[] { Owner });
            else if (Type == TargetType.Attacker || Type == TargetType.ActionTarget) _targets = Living(_given);
            else _targets = Pick(_rule);

            _requestedIds = Ids(_targets);
            return _requestedIds;
        }

        /// <summary>판정 직전의 최종 대상을 정한다.</summary>
        internal TargetsResolvedPayload Confirm()
        {
            var fallback = false;
            var firstDied = _targets.Count > 0 && !_targets[0].IsAlive;
            if (Type == TargetType.LowestHpEnemy || (firstDied && (Type == TargetType.SingleEnemy || Type == TargetType.RandomEnemy)))
            {
                _targets = Pick(TargetRule.Default);
                fallback = Type == TargetType.SingleEnemy && _targets.Count > 0;
            }
            else _targets = Living(_targets);

            var rule = Type == TargetType.SingleEnemy ? _rule : (TargetRule?)null;
            return new TargetsResolvedPayload(Type, rule, _requestedIds, Ids(_targets), fallback, _filtered);
        }

        /// <summary>
        /// 이번 히트의 대상 중 지금 살아 있는 유닛. 전투가 끝났으면 비어 있다. 트리거와 규칙 안에서만 부른다.
        /// </summary>
        public IReadOnlyList<BattleUnit> NextHit()
        {
            _battle.ThrowIfCannotTarget(nameof(NextHit));
            if (_battle.IsOver) return Array.Empty<BattleUnit>();

            if (_hit && RepicksEveryHit) _targets = Pick(TargetRule.Default);
            _hit = true;
            return Living(_targets);
        }

        /// <summary>마지막으로 고른 대상 중 지금 살아 있는 유닛. 다시 고르지 않는다.</summary>
        internal IReadOnlyList<BattleUnit> Remaining() => Living(_targets);

        /// <summary>필터를 거친 상대 후보에서 타입대로 고른다. 후보가 없으면 난수를 쓰지 않는다.</summary>
        private IReadOnlyList<BattleUnit> Pick(TargetRule rule)
        {
            _battle.Candidates(Owner, out var living, out var candidates);
            var narrowed = candidates.Count < living.Count;

            if (Type != TargetType.RandomEnemy)
            {
                var picked = PickFrom(candidates, rule);
                _filtered = narrowed && !picked.SequenceEqual(PickFrom(living, rule));
                return picked;
            }

            _filtered = narrowed;
            return candidates.Count == 0
                ? candidates
                : new[] { candidates[_battle.Roll(0, candidates.Count - 1)] };
        }

        /// <summary>난수를 쓰지 않는 타입의 선택. units 는 슬롯 순이다.</summary>
        private IReadOnlyList<BattleUnit> PickFrom(IReadOnlyList<BattleUnit> units, TargetRule rule)
        {
            if (Type == TargetType.AllEnemies) return units;

            // 포커스가 units 에 없으면 맨 앞을 고른다.
            if (Type == TargetType.SingleEnemy && rule == TargetRule.Focus)
            {
                var focused = units.Where(unit => unit.UnitId == _battle.State.Focus.UnitId).ToArray();
                if (focused.Length > 0) return focused;
            }

            // 정렬은 같은 HP 의 슬롯 순을 지킨다.
            var ordered = Type == TargetType.LowestHpEnemy ? units.OrderBy(unit => unit.CurrentHp) : units.AsEnumerable();
            return ordered.Take(1).ToArray();
        }

        private static IReadOnlyList<BattleUnit> Living(IEnumerable<BattleUnit> units) => units.Where(unit => unit.IsAlive).ToArray();

        private static IReadOnlyList<int> Ids(IEnumerable<BattleUnit> units) => units.Select(unit => unit.UnitId).ToReadOnlyView();
    }
}
