using System;

namespace DungeonGO2.Battle.Playback
{
    /// <summary>동작마다 1배속에서 걸리는 시간(밀리초). 값은 화면 설정 데이터에서 온다.</summary>
    public sealed class PlaybackTiming
    {
        public int RoundStartMs { get; set; } = 500;
        public int TurnStartMs { get; set; } = 200;
        public int LungeMs { get; set; } = 250;
        public int HitMs { get; set; } = 400;
        public int MissMs { get; set; } = 400;
        public int ShieldBreakMs { get; set; } = 400;
        public int DeathMs { get; set; } = 600;
        public int HpSetMs { get; set; }
        public int BattleEndMs { get; set; } = 800;

        public int Of(CueKind kind)
        {
            switch (kind)
            {
                case CueKind.RoundStart: return RoundStartMs;
                case CueKind.TurnStart: return TurnStartMs;
                case CueKind.Lunge: return LungeMs;
                case CueKind.Hit: return HitMs;
                case CueKind.Miss: return MissMs;
                case CueKind.ShieldBreak: return ShieldBreakMs;
                case CueKind.Death: return DeathMs;
                case CueKind.HpSet: return HpSetMs;
                case CueKind.BattleEnd: return BattleEndMs;
                default: throw new ArgumentOutOfRangeException(nameof(kind), kind, null);
            }
        }

        internal void Validate()
        {
            foreach (CueKind kind in Enum.GetValues(typeof(CueKind)))
            {
                if (Of(kind) < 0) throw new ArgumentException(kind + " time is negative");
            }
        }
    }
}
