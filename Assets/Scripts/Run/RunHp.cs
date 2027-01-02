using System;

namespace DungeonGO2.Run
{
    /// <summary>런 안에서 HP 가 따르는 규칙(기획서 11 규칙 3). 시험 런과 모험이 같이 쓴다.</summary>
    public static class RunHp
    {
        /// <summary>
        /// 최대 HP 가 oldMax 에서 newMax 로 바뀐 뒤의 HP. 늘면 늘어난 만큼 오르고(규칙 3-5), 줄면 줄어든 최대치로 자른다(12-1 규칙 2-4).
        /// 0 이하가 될 수 있는 값(이벤트 미리보기)도 그대로 돌려준다.
        /// </summary>
        public static long AfterMaxChange(long hp, int oldMax, int newMax) => Math.Min(newMax, hp + Math.Max(0, newMax - oldMax));
    }
}
