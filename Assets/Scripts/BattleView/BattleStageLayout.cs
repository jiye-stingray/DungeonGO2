using UnityEngine;

namespace DungeonGO2.Battle.View
{
    /// <summary>
    /// 임시 배치. 유닛이 서는 자리(발밑, 원본 px)와 바닥 크기다. 화면 시안이 정해지면 이 값만 바꾼다.
    /// </summary>
    public sealed class BattleStageLayout : MonoBehaviour
    {
        [Tooltip("플레이어의 발밑")]
        public Vector2Int playerPx = new Vector2Int(-40, -8);
        [Tooltip("적 슬롯 0 부터의 발밑")]
        public Vector2Int[] enemySlotsPx =
        {
            new Vector2Int(24, -8), new Vector2Int(48, 16), new Vector2Int(48, -32), new Vector2Int(72, -8), new Vector2Int(24, 24)
        };
        [Tooltip("바닥 타일 칸 수")]
        public Vector2Int floorTiles = new Vector2Int(12, 20);

        public Vector2Int HomeOf(Side side, int slotIndex)
        {
            if (side == Side.Ally) return playerPx;
            return slotIndex >= 0 && slotIndex < enemySlotsPx.Length ? enemySlotsPx[slotIndex] : enemySlotsPx[enemySlotsPx.Length - 1] + new Vector2Int(0, 16 * slotIndex);
        }
    }
}
