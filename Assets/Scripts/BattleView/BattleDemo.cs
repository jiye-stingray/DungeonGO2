using DungeonGO2.Battle.Data;
using DungeonGO2.Battle.Playback;
using UnityEngine;
using UnityEngine.InputSystem;

namespace DungeonGO2.Battle.View
{
    /// <summary>
    /// 판 JSON 하나를 자동전투로 끝까지 돌려 재생한다. 배속은 스페이스, 건너뛰기는 S, 다시 보기는 R 이다.
    /// </summary>
    public sealed class BattleDemo : MonoBehaviour
    {
        public BattlePlaybackDirector director;
        [Tooltip("Assets/Data/Battle 의 판 하나")]
        public TextAsset battle;
        public TextAsset skills;
        public TextAsset statuses;
        public TextAsset battleConfig;
        public int seed = 918273;

        private PlaybackScript _script;

        /// <summary>판을 읽어 돌린 결과. 다시 보기는 이것을 처음부터 재생한다.</summary>
        public PlaybackScript Script => _script;

        private void Start()
        {
            var reader = new BattleDataReader(skills.bytes, statuses.bytes, battleConfig.bytes);
            var setup = reader.Battle(battle.bytes, seed);
            _script = BattleRecorder.Record(setup, new TemporaryBattleRules());
            Debug.Log($"전투 재생: {setup.BattleId} seed={seed} 묶음={_script.Groups.Count} 결과={_script.Result}");
            director.Play(_script);
        }

        private void Update()
        {
            var keyboard = Keyboard.current;
            if (keyboard == null || _script == null) return;

            if (keyboard.spaceKey.wasPressedThisFrame) director.CycleSpeed();
            if (keyboard.sKey.wasPressedThisFrame) director.Skip();
            if (keyboard.rKey.wasPressedThisFrame) director.Play(_script);
        }
    }
}
