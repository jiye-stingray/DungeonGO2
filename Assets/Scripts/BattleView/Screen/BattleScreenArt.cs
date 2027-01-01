using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace DungeonGO2.Battle.View.Screen
{
    /// <summary>키 하나에 그림 하나.</summary>
    [Serializable]
    public sealed class KeyedSprite
    {
        public string key;
        public Sprite sprite;
        [Tooltip("에너지가 모자랄 때 쓰는 한 단계 어두운 그림. 없으면 sprite")]
        public Sprite dark;
    }

    /// <summary>미리 구운 도트 글꼴 하나(make_battle_screen_art.py 가 만든다).</summary>
    [Serializable]
    public sealed class BakedFont
    {
        public TextAsset metrics;
        public Texture2D atlas;
    }

    /// <summary>
    /// 전투 화면(HUD)이 쓰는 그림과 글꼴. 유닛 그림은 BattlePlaybackArt 가 맡는다.
    /// 스킬 아이콘은 스킬 id, 상태 아이콘은 상태 정의의 iconKey 로 찾는다(06 SkillDef 에 아이콘 칸이 없어 여기서 짝짓는다).
    /// </summary>
    [CreateAssetMenu(menuName = "DungeonGO2/Battle Screen Art")]
    public sealed class BattleScreenArt : ScriptableObject
    {
        [Header("글꼴 (Galmuri, SIL OFL 1.1)")]
        public BakedFont galmuri7 = new BakedFont();
        public BakedFont galmuri9 = new BakedFont();
        public BakedFont galmuri11 = new BakedFont();
        public BakedFont galmuri11Bold = new BakedFont();
        public BakedFont galmuri14 = new BakedFont();

        [Header("전장")]
        public Sprite[] floors = new Sprite[0];
        public Sprite wallMid;
        public Sprite wallTopMid;
        public Sprite wallBanner;
        public Sprite wallHole;

        [Header("버튼과 칸")]
        public Sprite attackIcon;
        [Tooltip("스킬 id → 아이콘. 없는 스킬은 fallbackSkill")]
        public KeyedSprite[] skills = new KeyedSprite[0];
        public KeyedSprite fallbackSkill = new KeyedSprite();
        [Tooltip("패시브 스킬 id → 아이콘. 펫 스킬은 펫 그림을 쓴다")]
        public KeyedSprite[] passives = new KeyedSprite[0];
        public Sprite fallbackPassive;
        [Tooltip("상태 정의의 iconKey → 8×8 아이콘")]
        public KeyedSprite[] statuses = new KeyedSprite[0];
        public Sprite badgeLock;
        public Sprite badgeEnergy;
        [Tooltip("3×5 숫자 0~9 (흰색)")]
        public Sprite[] digits = new Sprite[10];
        [Tooltip("3×5 숫자 0~9 (노란색, 스택 수)")]
        public Sprite[] digitsYellow = new Sprite[10];

        [Header("이펙트")]
        public Sprite targetRing;
        public Sprite critFlash;
        public Sprite shieldBreak;
        [Tooltip("유물이 발동할 때 칸 귀퉁이에 찍는 반짝임(카드 화면의 진화 반짝임 f0)")]
        public Sprite relicSpark;

        [Header("결과 창")]
        public Sprite chest;
        public Sprite coin;
        public Sprite defeatedPlayer;

        [Header("기타")]
        [Tooltip("팩 프레임과 새 그림의 불투명 상자 (sprite-boxes.json)")]
        public TextAsset spriteBoxes;
        [Tooltip("행동 불가 초상화와 패배 그림을 돌 색으로 바꾸는 셰이더")]
        public Shader stoneShader;

        public Sprite SkillIcon(string skillId, bool dark)
        {
            var found = skills.FirstOrDefault(entry => entry.key == skillId) ?? fallbackSkill;
            return dark && found.dark != null ? found.dark : found.sprite;
        }

        public Sprite PassiveIcon(string skillId) => passives.FirstOrDefault(entry => entry.key == skillId)?.sprite ?? fallbackPassive;

        /// <summary>모르는 아이콘 키는 null 이라 칩을 그리지 않는다.</summary>
        public Sprite StatusIcon(string iconKey) => iconKey == null ? null : statuses.FirstOrDefault(entry => entry.key == iconKey)?.sprite;

        public IEnumerable<BakedFont> Fonts => new[] { galmuri7, galmuri9, galmuri11, galmuri11Bold, galmuri14 };
    }
}
