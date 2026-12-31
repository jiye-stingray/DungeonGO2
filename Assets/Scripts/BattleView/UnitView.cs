using DungeonGO2.Battle.Playback;
using UnityEngine;

namespace DungeonGO2.Battle.View
{
    /// <summary>
    /// 유닛 하나의 그림. 재생 위치에서 지금 하는 동작과 그 진행도를 받아 프레임, 위치, 번쩍임, 보임을 정한다.
    /// 상태를 쌓지 않아 같은 위치면 언제나 같은 모습이다.
    /// </summary>
    public sealed class UnitView : MonoBehaviour
    {
        private SpriteRenderer _renderer;
        private Material _material;
        private Material _flashMaterial;
        private UnitSprites _sprites;
        private BattlePlaybackSettings _settings;
        private Vector2Int _home;

        public int UnitId { get; private set; }
        public Side Side { get; private set; }
        public Vector2Int Home => _home;
        public bool Visible => _renderer.enabled;
        public Sprite CurrentSprite => _renderer.sprite;
        public bool Flashing { get; private set; }
        /// <summary>그림의 높이(px). 숫자를 머리 위에 띄울 때 쓴다.</summary>
        public int HeightPx => PixelSnap.Height(_sprites.idle.Length > 0 ? _sprites.idle[0] : null);

        public void Init(UnitSnapshot unit, UnitSprites sprites, BattlePlaybackSettings settings, Material material, Material flashMaterial, Vector2Int home)
        {
            UnitId = unit.UnitId;
            Side = unit.Side;
            _sprites = sprites;
            _settings = settings;
            _home = home;

            _renderer = gameObject.AddComponent<SpriteRenderer>();
            _material = material;
            _flashMaterial = flashMaterial;
            if (material != null) _renderer.sharedMaterial = material;
            _renderer.flipX = unit.Side == Side.Enemy;
            Render(0, unit.IsAlive, null, 0, 0, 0);
        }

        /// <summary>
        /// cue 가 null 이면 대기다. progress 는 그 동작의 진행도(0~1), cueMs 는 동작의 길이다.
        /// dir 은 돌진할 쪽(+1 오른쪽, -1 왼쪽), 맞거나 피할 때는 밀려날 쪽이다.
        /// </summary>
        public void Render(double positionMs, bool alive, PlaybackCue cue, double progress, int cueMs, int dir)
        {
            var frames = _sprites.idle;
            var offset = Vector2Int.zero;
            var flash = false;
            var visible = alive;

            if (cue != null)
            {
                switch (cue.Kind)
                {
                    case CueKind.TurnStart:
                        offset.y = progress > 0.25 && progress < 0.75 ? _settings.hopPx : 0;
                        break;
                    case CueKind.Lunge:
                        if (_sprites.run.Length > 0) frames = _sprites.run;
                        offset.x = dir * (int)System.Math.Round(_settings.lungePx * Lunge(progress));
                        break;
                    case CueKind.Hit:
                        flash = progress < 0.5 && Blink(progress, cueMs) == 0;
                        if (progress < 0.4) offset.x = dir * _settings.knockbackPx;
                        if (_sprites.hit != null && progress < 0.5) frames = new[] { _sprites.hit };
                        break;
                    case CueKind.Miss:
                        offset.x = progress < 0.5 ? dir * _settings.dodgePx : 0;
                        break;
                    case CueKind.Death:
                        visible = Blink(progress, cueMs) == 0;
                        flash = true;
                        break;
                }
            }

            var frame = frames.Length == 0 ? null : frames[(int)(positionMs / 1000.0 * _settings.frameFps) % frames.Length];
            _renderer.sprite = frame;
            _renderer.enabled = visible;
            _renderer.sortingOrder = 1000 - _home.y;
            transform.localPosition = PixelSnap.ToWorld(_home + offset);

            Flashing = flash && visible;
            var wanted = Flashing && _flashMaterial != null ? _flashMaterial : _material;
            if (wanted != null && _renderer.sharedMaterial != wanted) _renderer.sharedMaterial = wanted;
        }

        /// <summary>앞으로 나갔다가 잠깐 멈추고 돌아온다.</summary>
        private static double Lunge(double p)
        {
            if (p < 0.4) return p / 0.4;
            if (p < 0.6) return 1;
            return (1 - p) / 0.4;
        }

        /// <summary>깜빡임의 몇 번째 칸인지(0 켜짐, 1 꺼짐).</summary>
        private int Blink(double progress, int cueMs)
        {
            var ms = progress * cueMs;
            return (int)(ms / Mathf.Max(1, _settings.blinkMs)) % 2;
        }
    }
}
