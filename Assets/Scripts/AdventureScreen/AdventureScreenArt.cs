using System.Linq;
using DungeonGO2.Battle.View.Screen;
using DungeonGO2.CardScreen;
using UnityEngine;

namespace DungeonGO2.AdventureScreen
{
    /// <summary>
    /// 모험 화면이 쓰는 그림. 글꼴, 전장 타일, 유닛 그림, 어둡게 그리는 셰이더는 카드 화면(CardScreenArt)과 전투 화면의 것을 그대로 쓴다.
    /// 여기에는 팩 조각(문, 샘, 상자, 물약, 코인, 하트, 플레이어)과 새로 찍은 그림(진행 점, 문 안 그림, 유물)을 이름으로 둔다.
    /// </summary>
    [CreateAssetMenu(menuName = "DungeonGO2/Adventure Screen Art")]
    public sealed class AdventureScreenArt : ScriptableObject
    {
        public CardScreenArt card;
        [Tooltip("팩 조각과 새 그림. 키는 파일 이름(확장자 뺀 것)이다")]
        public KeyedSprite[] sprites = new KeyedSprite[0];

        public BattleScreenArt Battle => card.battle;

        /// <summary>그 이름의 그림. 없으면 null.</summary>
        public Sprite Get(string key) => key == null ? null : sprites.FirstOrDefault(entry => entry.key == key)?.sprite;
    }
}
