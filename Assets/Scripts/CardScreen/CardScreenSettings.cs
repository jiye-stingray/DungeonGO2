using UnityEngine;

namespace DungeonGO2.CardScreen
{
    /// <summary>카드 화면의 연출 시간(명세 11). 모두 임시값이다.</summary>
    [CreateAssetMenu(menuName = "DungeonGO2/Card Screen Settings")]
    public sealed class CardScreenSettings : ScriptableObject
    {
        [Tooltip("카드가 차례로 올라오기 시작하는 간격(초)")]
        public float enterStagger = 0.08f;
        [Tooltip("카드 한 장이 자리 잡는 시간(초)")]
        public float enterSeconds = 0.12f;
        [Tooltip("제자리보다 몇 px 아래에서 올라오나")]
        public int enterRisePx = 8;
        [Tooltip("올라오는 데 몇 번 움직이나")]
        public int enterSteps = 4;
        [Tooltip("마지막 카드가 자리 잡은 뒤 탭을 받지 않는 시간(초)")]
        public float inputBlockSeconds = 0.3f;
        [Tooltip("진화 반짝임이 바뀌는 간격(초)")]
        public float sparkSeconds = 0.25f;
        [Tooltip("고른 능동 스킬의 번쩍임이 칸까지 가는 시간(초)")]
        public float flashTravelSeconds = 0.25f;
        [Tooltip("새 칸의 흰 테두리가 남는 시간(초)")]
        public float slotLitSeconds = 0.1f;
        [Tooltip("고른 뒤 다음 전투로 넘어가기까지(초)")]
        public float advanceSeconds = 0.6f;
        [Tooltip("건너뛰기를 한 번 누른 뒤 다시 누를 수 있는 시간(초)")]
        public float skipArmSeconds = 2f;

        public CardTimings ToTimings() => new CardTimings
        {
            EnterStagger = enterStagger,
            EnterSeconds = enterSeconds,
            EnterRisePx = enterRisePx,
            EnterSteps = enterSteps,
            InputBlockSeconds = inputBlockSeconds,
            SparkSeconds = sparkSeconds,
            FlashTravelSeconds = flashTravelSeconds,
            SlotLitSeconds = slotLitSeconds,
            AdvanceSeconds = advanceSeconds,
            SkipArmSeconds = skipArmSeconds
        };
    }
}
