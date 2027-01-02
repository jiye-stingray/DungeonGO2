using System;
using System.Linq;
using DungeonGO2.Battle.View;
using DungeonGO2.Battle.View.Screen;
using DungeonGO2.Run;
using UnityEngine;

namespace DungeonGO2.CardScreen
{
    /// <summary>스탯 카드 하나의 아이콘.</summary>
    [Serializable]
    public sealed class StatCardIcon
    {
        public string augmentId;
        public Sprite icon;
    }

    /// <summary>
    /// 카드 화면이 쓰는 그림. 글꼴, 전장 타일, 버튼 배지, 스킬·패시브 아이콘은 전투 화면(BattleScreenArt)의 것을 그대로 쓴다.
    /// 스킬 카드의 아이콘은 그 스킬(진화면 진화한 스킬)의 아이콘이라 전투 화면의 스킬 칸·패시브 줄과 같은 그림이다.
    /// 여기에는 스탯 카드 아이콘, 등급 점, 진화 반짝임, 고른 번쩍임과 어둡게 그리는 셰이더만 둔다.
    /// </summary>
    [CreateAssetMenu(menuName = "DungeonGO2/Card Screen Art")]
    public sealed class CardScreenArt : ScriptableObject
    {
        public BattleScreenArt battle;
        [Tooltip("유닛 그림. 패시브 줄의 펫 칸이 펫의 그림(spriteKey)을 여기서 찾는다")]
        public BattlePlaybackArt units;

        [Header("카드")]
        public StatCardIcon[] statIcons = new StatCardIcon[0];
        [Tooltip("일반, 희귀, 전설 순서의 7×7 등급 점")]
        public Sprite[] gradeBadges = new Sprite[3];
        [Tooltip("진화 반짝임 f0, f1")]
        public Sprite[] evolveSparks = new Sprite[2];
        [Tooltip("고른 번쩍임 f0~f3. 날아가는 동안 f0·f1, 칸에 닿은 뒤 f2·f3")]
        public Sprite[] pickFlash = new Sprite[4];

        [Header("셰이더")]
        [Tooltip("팩 색상표 안에서 한 단계 어둡게(SpriteDarker). 어두운 전장과 고르지 않은 카드")]
        public Shader darkerShader;

        public Sprite StatIcon(string augmentId) => statIcons.FirstOrDefault(entry => entry.augmentId == augmentId)?.icon;

        public Sprite GradeBadge(AugmentGrade grade) => gradeBadges[(int)grade];

        /// <summary>카드의 아이콘. 스킬 카드는 그 스킬의 전투 화면 아이콘, 진화 카드는 진화한 스킬의 아이콘이다.</summary>
        public Sprite CardIcon(AugmentDef card, bool evolved)
        {
            if (!card.IsSkill) return StatIcon(card.Id);
            var skill = evolved ? card.EvolvedSkill : card.Skill;
            return card.Kind == AugmentKind.ActiveSkill ? battle.SkillIcon(skill.Id, false) : battle.PassiveIcon(skill.Id);
        }
    }
}
