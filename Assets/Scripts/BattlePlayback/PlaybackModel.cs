using System.Collections.Generic;
using System.Linq;

namespace DungeonGO2.Battle.Playback
{
    /// <summary>화면에 지금 보이는 유닛의 값. 동작을 하나씩 받아 바뀐다.</summary>
    public sealed class PlaybackModel
    {
        private readonly UnitSnapshot[] _units;

        public PlaybackModel(PlaybackScript script)
        {
            _units = script.Start.ToArray();
        }

        /// <summary>인덱스가 unitId 다.</summary>
        public IReadOnlyList<UnitSnapshot> Units => _units;

        public void Apply(PlaybackCue cue)
        {
            if (!cue.UnitId.HasValue) return;

            var unit = _units[cue.UnitId.Value];
            switch (cue.Kind)
            {
                case CueKind.Hit:
                    _units[unit.UnitId] = unit.With(cue.HpAfter, cue.ShieldAfter, unit.IsAlive);
                    break;
                case CueKind.ShieldBreak:
                    _units[unit.UnitId] = unit.With(unit.Hp, 0, unit.IsAlive);
                    break;
                case CueKind.Death:
                    _units[unit.UnitId] = unit.With(unit.Hp, unit.Shield, false);
                    break;
                case CueKind.HpSet:
                    _units[unit.UnitId] = unit.With(cue.HpAfter, unit.Shield, unit.IsAlive);
                    break;
            }
        }

        /// <summary>전투가 끝난 값으로 맞춘다. 건너뛴 이벤트가 바꾼 값도 여기서 들어온다.</summary>
        public void ApplyFinal(PlaybackScript script)
        {
            for (var i = 0; i < _units.Length; i++) _units[i] = script.Final[i];
        }
    }
}
