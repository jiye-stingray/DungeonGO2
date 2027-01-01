using System;
using System.Collections.Generic;
using System.Linq;
using DungeonGO2.Battle;

namespace DungeonGO2.BattleLab
{
    /// <summary>
    /// 런 방식에서 전투를 치르는 방식. 게임의 자동전투 규칙(AutoBattlePolicy)은 고치지 않고, 비교용 방식은 BattleLab 안에서 플레이어 행동을 직접 고른다.
    /// 방식은 판마다 상태를 가지므로 판마다 새로 만든다.
    /// </summary>
    internal static class RunPlays
    {
        private static readonly Dictionary<string, Func<AutoBattlePolicy, BattleState, PlayStyle>> Registry =
            new Dictionary<string, Func<AutoBattlePolicy, BattleState, PlayStyle>>
            {
                ["auto"] = (_, __) => new AutoStyle(),
                ["runfirst"] = (policy, state) => new RunFirstStyle(policy, state),
                ["rotate"] = (policy, _) => new RotateStyle(policy)
            };

        public static IReadOnlyList<string> Names { get; } = Registry.Keys.ToList();

        /// <summary>이름의 방식을 만드는 함수. 없는 이름이면 false 다.</summary>
        public static bool TryGet(string name, out Func<AutoBattlePolicy, BattleState, PlayStyle> create) => Registry.TryGetValue(name, out create);

        /// <summary>플레이어와 다른 편의 살아 있는 유닛 수. 자동전투가 전체 공격을 앞세울지 정할 때 보는 수와 같다.</summary>
        internal static int LivingEnemies(BattleState state, BattleUnit player) => state.Units.Count(unit => unit.Side != player.Side && unit.IsAlive);

        /// <summary>
        /// 자동전투의 정렬에 "같은 코스트면 런 스킬 먼저"를 더한다. 그 밖의 순서는 스킬 목록 순서다.
        /// 코스트로 줄 세우지 않는 정책(목록 순서)에는 같은 코스트끼리의 겨룸이 없으므로 자동전투와 같은 목록 순서다.
        /// </summary>
        internal static IEnumerable<SkillInstance> Order(AutoBattlePolicy policy, IEnumerable<SkillInstance> skills)
        {
            if (policy.SkillPriority == SkillPriority.HighestCost) return skills.OrderByDescending(skill => skill.Def.Cost).ThenBy(RunFirst);
            if (policy.SkillPriority == SkillPriority.LowestCost) return skills.OrderBy(skill => skill.Def.Cost).ThenBy(RunFirst);
            return skills;
        }

        private static int RunFirst(SkillInstance skill) => skill.Source == SkillSource.Run ? 0 : 1;

        internal static bool LowHp(AutoBattlePolicy policy, BattleUnit unit) => (long)unit.CurrentHp * 100 <= (long)unit.MaxHp * policy.HealThresholdPercent;
    }

    /// <summary>
    /// 나: 자동전투와 같은 규칙(회복 먼저, 가장 비싼 스킬까지 모았다 쓰기, 적이 많으면 전체 공격)에서 같은 코스트끼리의 순서만 런 스킬 먼저로 바꾼다.
    /// 런 스킬과 코스트가 같은 스킬이 없으면 자동전투와 같은 행동을 고른다.
    /// </summary>
    internal sealed class RunFirstStyle : PlayStyle
    {
        private readonly AutoBattlePolicy _policy;
        private readonly BattleState _state;

        public RunFirstStyle(AutoBattlePolicy policy, BattleState state)
        {
            _policy = policy ?? throw new ArgumentNullException(nameof(policy));
            _state = state ?? throw new ArgumentNullException(nameof(state));
        }

        public override Decision Decide(BattleUnit player)
        {
            var lowHp = RunPlays.LowHp(_policy, player);
            var usable = player.Skills.Where(player.CanUse).ToList();
            if (_policy.HealFirst && lowHp)
            {
                var heal = RunPlays.Order(_policy, usable.Where(skill => skill.Def.Heals)).FirstOrDefault();
                if (heal != null) return Decision.Use(heal);
            }

            if (_policy.EnergyUse == EnergyUse.SaveForHighestCost && player.Energy < AutoBattlePolicy.SavingGoal(player)) return Decision.Basic;

            IEnumerable<SkillInstance> candidates = usable.Where(skill => lowHp || !skill.Def.Heals).ToList();
            if (RunPlays.LivingEnemies(_state, player) >= _policy.PreferAoeWhenEnemies && candidates.Any(IsAoe)) candidates = candidates.Where(IsAoe);
            var chosen = RunPlays.Order(_policy, candidates).FirstOrDefault();
            return chosen == null ? Decision.Basic : Decision.Use(chosen);
        }

        private static bool IsAoe(SkillInstance skill) => skill.Def.TargetType == TargetType.AllEnemies;
    }

    /// <summary>
    /// 다: 회복 먼저는 자동전투와 같다. 모으는 목표를 "가장 비싼 스킬"이 아니라 "이 판에서 가장 덜 쓴 스킬"로 잡아, 가진 능동 스킬을 돌아가며 쓴다.
    /// 덜 쓴 횟수가 같으면 비싼 것, 런 스킬, 목록 순서로 고른다. 회복 스킬은 HP 가 낮을 때만 쓰므로 돌아가며 쓰는 데 넣지 않는다.
    /// 목표 스킬의 에너지가 모이기 전에는 일반 공격으로 모은다.
    /// </summary>
    internal sealed class RotateStyle : PlayStyle
    {
        private readonly AutoBattlePolicy _policy;
        private readonly Dictionary<int, int> _uses = new Dictionary<int, int>();

        public RotateStyle(AutoBattlePolicy policy)
        {
            _policy = policy ?? throw new ArgumentNullException(nameof(policy));
        }

        public override Decision Decide(BattleUnit player)
        {
            if (_policy.HealFirst && RunPlays.LowHp(_policy, player))
            {
                var heal = RunPlays.Order(_policy, player.Skills.Where(player.CanUse).Where(skill => skill.Def.Heals)).FirstOrDefault();
                if (heal != null) return Use(heal);
            }

            var goal = player.Skills
                .Where(skill => skill.Def.Kind == SkillKind.Active && !skill.Def.Heals && skill.Def.Cost <= player.MaxEnergy)
                .Select((skill, order) => (Skill: skill, Order: order))
                .OrderBy(pair => Used(pair.Skill))
                .ThenByDescending(pair => pair.Skill.Def.Cost)
                .ThenBy(pair => pair.Skill.Source == SkillSource.Run ? 0 : 1)
                .ThenBy(pair => pair.Order)
                .Select(pair => pair.Skill)
                .FirstOrDefault();
            return goal != null && player.CanUse(goal) ? Use(goal) : Decision.Basic;
        }

        private int Used(SkillInstance skill) => _uses.TryGetValue(skill.InstanceId, out var count) ? count : 0;

        private Decision Use(SkillInstance skill)
        {
            _uses[skill.InstanceId] = Used(skill) + 1;
            return Decision.Use(skill);
        }
    }
}
