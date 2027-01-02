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
        public IReadOnlyList<UnitSnapshot> Units => ReadOnlyItems.Of(_units);

        public UnitSnapshot this[int unitId] => _units[unitId];

        public void Apply(PlaybackCue cue)
        {
            if (cue.UnitId.HasValue) _units[cue.UnitId.Value] = _units[cue.UnitId.Value].After(cue);
        }

        /// <summary>전투가 끝난 값으로 맞춘다. 건너뛴 이벤트가 바꾼 값도 여기서 들어온다.</summary>
        public void ApplyFinal(PlaybackScript script)
        {
            for (var i = 0; i < _units.Length; i++) _units[i] = script.Final[i];
        }
    }
}
