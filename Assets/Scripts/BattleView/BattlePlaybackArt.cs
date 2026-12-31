using System;
using System.Linq;
using UnityEngine;

namespace DungeonGO2.Battle.View
{
    /// <summary>유닛 하나의 그림. 맞음 프레임은 플레이어 캐릭터에만 있다.</summary>
    [Serializable]
    public sealed class UnitSprites
    {
        public string sourceId;
        public Sprite[] idle = new Sprite[0];
        [Tooltip("비우면 대기 프레임을 쓴다")]
        public Sprite[] run = new Sprite[0];
        public Sprite hit;
    }

    /// <summary>재생 화면이 쓰는 그림. 유닛 그림은 sourceId 로 찾고, 없으면 진영의 기본 그림을 쓴다.</summary>
    [CreateAssetMenu(menuName = "DungeonGO2/Battle Playback Art")]
    public sealed class BattlePlaybackArt : ScriptableObject
    {
        public UnitSprites[] units = new UnitSprites[0];
        public UnitSprites defaultAlly = new UnitSprites();
        public UnitSprites defaultEnemy = new UnitSprites();

        [Header("숫자 (0~9 순서)")]
        public Sprite[] smallWhite = new Sprite[10];
        public Sprite[] smallRed = new Sprite[10];
        public Sprite[] smallTeal = new Sprite[10];
        public Sprite[] smallGreen = new Sprite[10];
        public Sprite[] bigYellow = new Sprite[10];
        public Sprite miss;

        [Header("이펙트")]
        public Sprite[] hitEffect = new Sprite[0];
        public Sprite[] shieldBreakEffect = new Sprite[0];

        [Header("바닥")]
        public Sprite[] floor = new Sprite[0];

        [Tooltip("모든 그림을 그리는 재질. 빛을 받지 않아 그림의 색이 그대로 나간다")]
        public Material spriteMaterial;
        [Tooltip("피격과 사망 때 유닛을 한 색으로 칠하는 재질")]
        public Material flashMaterial;

        public UnitSprites For(string sourceId, Side side)
        {
            return units.FirstOrDefault(unit => unit.sourceId == sourceId) ?? (side == Side.Ally ? defaultAlly : defaultEnemy);
        }
    }
}
