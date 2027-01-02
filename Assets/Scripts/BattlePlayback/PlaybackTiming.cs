using System;

namespace DungeonGO2.Battle.Playback
{
    /// <summary>동작마다 1배속에서 걸리는 시간(밀리초). 기본값을 두지 않는다. 값은 화면 설정 데이터 하나에서 온다.</summary>
    public sealed class PlaybackTiming
    {
        public int RoundStartMs { get; set; }
        public int TurnStartMs { get; set; }
        public int LungeMs { get; set; }
        /// <summary>돌진이 상대에 닿는 때. 다음 묶음은 이때 시작하고 돌진은 돌아오는 동안 이어진다. LungeMs 보다 길면 LungeMs 다.</summary>
        public int LungeImpactMs { get; set; }
        public int HitMs { get; set; }
        public int MissMs { get; set; }
        public int ShieldBreakMs { get; set; }
        public int DeathMs { get; set; }
        public int HpSetMs { get; set; }
        public int HealMs { get; set; }
        public int ShieldGainMs { get; set; }
        public int BattleEndMs { get; set; }

        public int Of(CueKind kind)
        {
            switch (kind)
            {
                case CueKind.RoundStart: return RoundStartMs;
                case CueKind.TurnStart: return TurnStartMs;
                case CueKind.Lunge: return LungeMs;
                case CueKind.Hit: return HitMs;
                case CueKind.Miss: return MissMs;
                case CueKind.ShieldBreak:
                case CueKind.ShieldLoss: return ShieldBreakMs;
                case CueKind.Death: return DeathMs;
                case CueKind.HpSet: return HpSetMs;
                case CueKind.Heal: return HealMs;
                case CueKind.ShieldGain: return ShieldGainMs;
                case CueKind.BattleEnd: return BattleEndMs;
                default: throw new ArgumentOutOfRangeException(nameof(kind), kind, null);
            }
        }

        /// <summary>이 동작이 있는 묶음이 다음 묶음까지 차지하는 시간.</summary>
        public int StepOf(CueKind kind) => kind == CueKind.Lunge ? Math.Min(LungeImpactMs, LungeMs) : Of(kind);

        internal PlaybackTiming Copy() => (PlaybackTiming)MemberwiseClone();

        internal void Validate()
        {
            foreach (CueKind kind in Enum.GetValues(typeof(CueKind)))
            {
                if (Of(kind) < 0) throw new ArgumentException(kind + " time is negative");
            }

            if (LungeImpactMs < 0) throw new ArgumentException("LungeImpact time is negative");
        }
    }
}
