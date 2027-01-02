using DungeonGO2.Battle.Playback;
using UnityEngine;

namespace DungeonGO2.Battle.View
{
    /// <summary>재생의 시간과 움직임 크기. 시간은 1배속의 밀리초, 크기는 원본 픽셀이다.</summary>
    [CreateAssetMenu(menuName = "DungeonGO2/Battle Playback Settings")]
    public sealed class BattlePlaybackSettings : ScriptableObject
    {
        [Header("동작 시간 (ms, 1배속)")]
        public int roundStartMs = 500;
        public int turnStartMs = 200;
        public int lungeMs = 250;
        [Tooltip("돌진이 상대에 닿는 때. 피격은 이때 시작한다")]
        public int lungeImpactMs = 100;
        public int hitMs = 400;
        public int missMs = 400;
        public int shieldBreakMs = 400;
        public int deathMs = 600;
        public int healMs = 400;
        public int shieldGainMs = 400;
        public int battleEndMs = 800;

        [Header("애니메이션")]
        [Tooltip("대기와 달리기 프레임의 초당 장수")]
        public int frameFps = 8;
        [Tooltip("이펙트 프레임 하나의 시간 (ms)")]
        public int effectFrameMs = 80;
        [Tooltip("깜빡임 한 번(켜짐 또는 꺼짐)의 시간 (ms)")]
        public int blinkMs = 60;

        [Header("움직임 (원본 px)")]
        public int lungePx = 6;
        public int hopPx = 2;
        public int knockbackPx = 1;
        public int dodgePx = 3;
        public int numberRisePx = 6;
        [Tooltip("머리 위에서 숫자가 시작하는 높이")]
        public int numberGapPx = 2;

        public PlaybackTiming ToTiming()
        {
            return new PlaybackTiming
            {
                RoundStartMs = roundStartMs,
                TurnStartMs = turnStartMs,
                LungeMs = lungeMs,
                LungeImpactMs = lungeImpactMs,
                HitMs = hitMs,
                MissMs = missMs,
                ShieldBreakMs = shieldBreakMs,
                DeathMs = deathMs,
                HpSetMs = 0,
                HealMs = healMs,
                ShieldGainMs = shieldGainMs,
                BattleEndMs = battleEndMs
            };
        }
    }
}
