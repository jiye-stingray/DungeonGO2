using System.Collections.Generic;
using DungeonGO2.Battle.Playback;
using UnityEngine;

namespace DungeonGO2.Battle.View
{
    /// <summary>동작 하나가 띄울 숫자와 글자. 전투 화면은 글꼴로, 데모는 숫자 그림으로 띄운다.</summary>
    public interface IPlaybackNumbers
    {
        /// <summary>stage 아래에 만들어 돌려준다. 돌려준 것은 재생이 동작의 진행도에 맞춰 움직이고 치운다.</summary>
        IEnumerable<FloatingSprites> Spawn(Transform stage, PlaybackCue cue, UnitView view, SpriteLayer layer);
    }
}
