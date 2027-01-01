using System;
using System.Collections.Generic;
using System.Linq;
using DungeonGO2.Battle;

namespace DungeonGO2.BattleLab
{
    /// <summary>
    /// 런 방식에서 전투를 치르는 방식. 모두 게임의 자동전투 규칙(AutoBattlePolicy)을 그대로 부른다.
    /// auto 는 설정 파일의 정책, highest 는 같은 정책에서 에너지 쓰는 때만 SaveForHighestCost(가장 비싼 스킬까지 모았다 쓰기)로 바꾼 비교 기준이다.
    /// 방식은 판마다 상태를 가질 수 있으므로 판마다 새로 만든다.
    /// </summary>
    internal static class RunPlays
    {
        private static readonly Dictionary<string, Func<AutoBattlePolicy, BattleState, PlayStyle>> Registry =
            new Dictionary<string, Func<AutoBattlePolicy, BattleState, PlayStyle>>
            {
                ["auto"] = (_, __) => new AutoStyle(),
                ["highest"] = (policy, state) => new PolicyStyle(PlayStyles.WithEnergyUse(policy, EnergyUse.SaveForHighestCost), state)
            };

        public static IReadOnlyList<string> Names { get; } = Registry.Keys.ToList();

        /// <summary>이름의 방식을 만드는 함수. 없는 이름이면 false 다.</summary>
        public static bool TryGet(string name, out Func<AutoBattlePolicy, BattleState, PlayStyle> create) => Registry.TryGetValue(name, out create);

        /// <summary>플레이어와 다른 편의 살아 있는 유닛 수. 전투가 자동전투 규칙에 넘기는 수와 같다.</summary>
        internal static int LivingEnemies(BattleState state, BattleUnit player) => state.Units.Count(unit => unit.Side != player.Side && unit.IsAlive);
    }

    /// <summary>주어진 자동전투 정책이 플레이어의 행동을 고른다. 전투에 넣은 정책과 다른 정책으로 싸울 때 쓴다.</summary>
    internal sealed class PolicyStyle : PlayStyle
    {
        private readonly AutoBattlePolicy _policy;
        private readonly BattleState _state;

        public PolicyStyle(AutoBattlePolicy policy, BattleState state)
        {
            _policy = policy ?? throw new ArgumentNullException(nameof(policy));
            _state = state ?? throw new ArgumentNullException(nameof(state));
        }

        public override Decision Decide(BattleUnit player)
        {
            var chosen = _policy.Choose(player, RunPlays.LivingEnemies(_state, player));
            return chosen == null ? Decision.Basic : Decision.Use(chosen);
        }
    }
}
