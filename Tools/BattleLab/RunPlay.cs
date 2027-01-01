using System;
using System.Collections.Generic;
using System.Linq;
using DungeonGO2.Battle;

namespace DungeonGO2.BattleLab
{
    /// <summary>
    /// 런 방식에서 전투를 치르는 방식. 판의 자동전투 정책을 바꾸고 전투가 게임의 자동전투 규칙(AutoBattlePolicy)으로 행동을 고른다.
    /// auto 는 설정 파일의 정책, highest 는 같은 정책에서 에너지 쓰는 때만 SaveForHighestCost(가장 비싼 스킬까지 모았다 쓰기)로 바꾼 비교 기준이다.
    /// </summary>
    internal static class RunPlays
    {
        private static readonly Dictionary<string, Func<AutoBattlePolicy, AutoBattlePolicy>> Registry =
            new Dictionary<string, Func<AutoBattlePolicy, AutoBattlePolicy>>
            {
                ["auto"] = policy => policy,
                ["highest"] = policy => PlayStyles.WithEnergyUse(policy, EnergyUse.SaveForHighestCost)
            };

        public static IReadOnlyList<string> Names { get; } = Registry.Keys.ToList();

        /// <summary>이름의 방식이 판의 정책을 바꾸는 함수. 없는 이름이면 false 다.</summary>
        public static bool TryGet(string name, out Func<AutoBattlePolicy, AutoBattlePolicy> policy) => Registry.TryGetValue(name, out policy);
    }
}
