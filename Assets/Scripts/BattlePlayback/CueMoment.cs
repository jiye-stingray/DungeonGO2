namespace DungeonGO2.Battle.Playback
{
    /// <summary>동작 하나의 지금 순간. 화면은 이것만 보고 그린다.</summary>
    public readonly struct CueMoment
    {
        public CueMoment(PlaybackCue cue, double elapsedMs, int durationMs, double progress, double handOverProgress)
        {
            Cue = cue;
            ElapsedMs = elapsedMs;
            DurationMs = durationMs;
            Progress = progress;
            HandOverProgress = handOverProgress;
        }

        public PlaybackCue Cue { get; }
        /// <summary>동작이 시작하고 흐른 시간(1배속 ms). 시작 전이면 0 이다.</summary>
        public double ElapsedMs { get; }
        /// <summary>동작의 길이(1배속 ms).</summary>
        public int DurationMs { get; }
        /// <summary>0~1.</summary>
        public double Progress { get; }
        public bool IsOver => Progress >= 1;
        /// <summary>다음 묶음이 시작하는 진행도. 돌진은 상대에 닿는 때이고 나머지는 1 이다.</summary>
        public double HandOverProgress { get; }

        /// <summary>깜빡임의 켜짐. 간격 blinkMs 마다 켜짐과 꺼짐을 오간다. 0 이하의 간격은 1ms 로 본다.</summary>
        public bool BlinkOn(int blinkMs) => (long)(ElapsedMs / (blinkMs < 1 ? 1 : blinkMs)) % 2 == 0;
    }
}
