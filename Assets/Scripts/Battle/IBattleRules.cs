using System.Collections.Generic;

namespace DungeonGO2.Battle
{
    public interface IBattleRules
    {
        bool CanAct(BattleSimulation battle, BattleUnit unit);

        /// <summary>
        /// 에너지가 있는 몬스터의 행동 패턴. 고르기만 한다. 패턴이 없으면 false 다.
        /// true 이면 skill 은 그 유닛의 스킬이고, null 이면 일반 공격이다.
        /// </summary>
        bool TryGetPattern(BattleSimulation battle, BattleUnit unit, out SkillInstance skill);

        /// <summary>
        /// 살아 있는 상대(슬롯 순) 중 대상이 될 수 있는 유닛을 고르기만 한다. 돌려준 순서와 겹침은 무시하고,
        /// 비어 있으면 후보를 그대로 쓴다.
        /// </summary>
        IReadOnlyList<BattleUnit> FilterTargets(BattleSimulation battle, BattleUnit actor, IReadOnlyList<BattleUnit> candidates);

        /// <summary>확률을 통과한 상태이상 부여. 죽은 유닛에게는 부르지 않는다. 여기서 전투를 바꿔도 된다.</summary>
        void ApplyStatus(BattleSimulation battle, BattleUnit owner, BattleUnit target, SkillInstance skill, ApplyStatusEffect effect);
    }
}
