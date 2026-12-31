using System;
using System.Collections.Generic;
using System.Linq;

namespace DungeonGO2.Battle.Playback
{
    /// <summary>
    /// 재생 위치. 묶음마다 시작 시각을 정해 두고, 흐른 시간만큼 앞으로 가며 시작한 묶음을 알린다.
    /// 배속은 흐른 시간에 곱한다. 건너뛰면 남은 묶음을 한꺼번에 내고 모델을 전투의 끝 값으로 맞춘다.
    /// </summary>
    public sealed class PlaybackCursor
    {
        private readonly PlaybackScript _script;
        private readonly PlaybackTiming _timing;
        private readonly int[] _startMs;
        private readonly int[] _durationMs;
        private int _next;
        private int _speedAt;

        public PlaybackCursor(PlaybackScript script, PlaybackTiming timing)
        {
            _script = script ?? throw new ArgumentNullException(nameof(script));
            if (timing == null) throw new ArgumentNullException(nameof(timing));
            timing.Validate();
            _timing = timing.Copy();

            _startMs = new int[script.Groups.Count];
            _durationMs = new int[script.Groups.Count];
            long at = 0;
            long end = 0;
            for (var i = 0; i < script.Groups.Count; i++)
            {
                _startMs[i] = (int)at;
                _durationMs[i] = script.Groups[i].Cues.Max(cue => timing.StepOf(cue.Kind));
                end = Math.Max(end, at + script.Groups[i].Cues.Max(cue => timing.Of(cue.Kind)));
                at += _durationMs[i];
                if (Math.Max(at, end) > int.MaxValue) throw new ArgumentException("재생 길이가 int 밀리초를 넘는다.", nameof(timing));
            }

            TotalMs = (int)Math.Max(at, end);
            Model = new PlaybackModel(script);
            _speedAt = IndexOfSpeed(script.Speed);
        }

        public PlaybackModel Model { get; }
        /// <summary>모든 동작이 끝나는 때. 마지막 묶음의 돌진이 다음 묶음보다 늦게 돌아오면 그때까지다.</summary>
        public int TotalMs { get; }
        /// <summary>1배속 기준의 재생 위치.</summary>
        public double PositionMs { get; private set; }
        public bool IsFinished { get; private set; }
        public int Speed => _script.SpeedOptions[_speedAt];

        /// <summary>전투 설정의 배속 중 하나만 받는다.</summary>
        public bool SetSpeed(int speed)
        {
            var at = IndexOfSpeed(speed);
            if (at < 0) return false;
            _speedAt = at;
            return true;
        }

        /// <summary>배속 목록의 다음 칸으로. 마지막이면 처음으로 돌아간다. 같은 값이 여러 번 있어도 칸 단위로 넘어간다.</summary>
        public int CycleSpeed()
        {
            _speedAt = (_speedAt + 1) % _script.SpeedOptions.Count;
            return Speed;
        }

        private int IndexOfSpeed(int speed)
        {
            for (var i = 0; i < _script.SpeedOptions.Count; i++)
            {
                if (_script.SpeedOptions[i] == speed) return i;
            }

            return -1;
        }

        public int StartMs(int group) => _startMs[group];
        /// <summary>묶음이 시작해서 다음 묶음이 시작할 때까지. 돌진은 이보다 오래 움직일 수 있다.</summary>
        public int DurationMs(int group) => _durationMs[group];

        /// <summary>
        /// 실제로 흐른 초만큼 간다. 새로 시작한 묶음의 번호를 차례로 돌려주고 모델에 그 동작을 넣는다.
        /// 마지막 묶음이 끝나면 모델을 끝 값으로 맞춘다.
        /// </summary>
        public IReadOnlyList<int> Advance(double seconds)
        {
            if (double.IsNaN(seconds) || seconds < 0) throw new ArgumentOutOfRangeException(nameof(seconds));
            if (IsFinished) return ReadOnlyItems.Of(new int[0]);

            PositionMs = Math.Min(TotalMs, PositionMs + seconds * 1000 * Speed);
            var started = new List<int>();
            while (_next < _startMs.Length && _startMs[_next] <= PositionMs) started.Add(Begin(_next++));
            if (_next == _startMs.Length && PositionMs >= TotalMs) Finish();
            return ReadOnlyItems.Of(started);
        }

        /// <summary>남은 묶음을 모두 시작한 것으로 치고 끝낸다. 돌려준 묶음은 화면이 애니메이션 없이 반영한다.</summary>
        public IReadOnlyList<int> SkipToEnd()
        {
            var skipped = new List<int>();
            while (_next < _startMs.Length) skipped.Add(Begin(_next++));
            PositionMs = TotalMs;
            Finish();
            return ReadOnlyItems.Of(skipped);
        }

        /// <summary>
        /// group 번째 묶음의 index 번째 동작의 지금 순간. 시작 전이면 진행도 0, 길이가 0 이거나 끝났으면 1 이다.
        /// 시간은 만들 때 받은 시간표 하나에서 온다.
        /// </summary>
        public CueMoment Moment(int group, int index)
        {
            var cue = _script.Groups[group].Cues[index];
            var duration = _timing.Of(cue.Kind);
            var elapsed = PositionMs - _startMs[group];
            double progress;
            if (elapsed < 0) progress = 0;
            else if (duration == 0) progress = 1;
            else progress = Math.Min(1, elapsed / duration);
            var handOver = duration == 0 ? 1 : (double)_timing.StepOf(cue.Kind) / duration;
            return new CueMoment(cue, Math.Max(0, elapsed), duration, progress, handOver);
        }

        private int Begin(int group)
        {
            foreach (var cue in _script.Groups[group].Cues) Model.Apply(cue);
            return group;
        }

        private void Finish()
        {
            if (IsFinished) return;
            IsFinished = true;
            Model.ApplyFinal(_script);
        }
    }
}
