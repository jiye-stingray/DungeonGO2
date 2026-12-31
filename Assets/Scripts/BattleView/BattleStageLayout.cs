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
        [Tooltip("적의 발밑. 슬롯 번호가 작은 적부터 차례로 선다. 전투 설정의 최대 적 수만큼 둔다")]
        public Vector2Int[] enemiesPx =
        {
            new Vector2Int(24, -8), new Vector2Int(48, 16), new Vector2Int(48, -32), new Vector2Int(72, -8), new Vector2Int(24, 24)
        };
        [Tooltip("바닥 타일 칸 수")]
        public Vector2Int floorTiles = new Vector2Int(12, 20);

        /// <summary>
        /// order 는 적 가운데 슬롯 번호가 몇 번째로 작은지다. 자리보다 적이 많으면 마지막 자리 옆으로 한 칸씩 비켜 선다.
        /// </summary>
        public Vector2Int HomeOf(Side side, int order)
        {
            if (side == Side.Ally) return playerPx;
            if (order < enemiesPx.Length) return enemiesPx[order];
            var last = enemiesPx.Length > 0 ? enemiesPx[enemiesPx.Length - 1] : playerPx;
            return last + new Vector2Int(16 * (order - enemiesPx.Length + 1), 0);
        }
    }
}
