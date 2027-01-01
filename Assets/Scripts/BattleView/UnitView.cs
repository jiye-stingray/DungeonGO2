using DungeonGO2.Battle.Playback;
using UnityEngine;

namespace DungeonGO2.Battle.View
{
    /// <summary>
    /// 유닛 하나의 그림. 재생 위치와 지금 하는 동작의 순간을 받아 프레임, 위치, 번쩍임, 보임을 정한다.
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
            _material = material;
            _flashMaterial = flashMaterial;

            _renderer = gameObject.AddComponent<SpriteRenderer>();
            if (material != null) _renderer.sharedMaterial = material;
            _renderer.flipX = unit.Side == Side.Enemy;
            Render(0, unit.IsAlive, null, 0);
        }

        /// <summary>
        /// 펫 하나의 그림. 펫은 유닛이 아니라 HP 가 없고 늘 보인다. UnitId 는 유닛과 겹치지 않게 -1 - companionId 다.
        /// 펫의 스킬이 낸 돌진(PlaybackCue.CompanionId)만 이 그림이 한다.
        /// </summary>
        public void InitCompanion(int companionId, UnitSprites sprites, BattlePlaybackSettings settings, Material material, Material flashMaterial, Vector2Int home)
        {
            UnitId = -1 - companionId;
            Side = Side.Ally;
            _sprites = sprites;
            _settings = settings;
            _home = home;
            _material = material;
            _flashMaterial = flashMaterial;

            _renderer = gameObject.AddComponent<SpriteRenderer>();
            if (material != null) _renderer.sharedMaterial = material;
            Render(0, true, null, 0);
        }

        /// <summary>유닛 그림 자체가 움직이는 동작. Render 가 그리는 것은 이것뿐이다.</summary>
        public static bool Animates(CueKind kind)
        {
            switch (kind)
            {
                case CueKind.TurnStart:
                case CueKind.Lunge:
                case CueKind.Hit:
                case CueKind.Miss:
                case CueKind.Death:
                    return true;
                default:
                    return false;
            }
        }

        /// <summary>
        /// moment 가 없으면 대기다. dir 은 돌진할 쪽(+1 오른쪽, -1 왼쪽), 맞거나 피할 때는 밀려날 쪽이다.
        /// </summary>
        public void Render(double positionMs, bool alive, CueMoment? moment, int dir)
        {
            var frames = _sprites.idle;
            var offset = Vector2Int.zero;
            var flash = false;
            var visible = alive;

            if (moment.HasValue)
            {
                var m = moment.Value;
                switch (m.Cue.Kind)
                {
                    case CueKind.TurnStart:
                        offset.y = m.Progress > 0.25 && m.Progress < 0.75 ? _settings.hopPx : 0;
                        break;
                    case CueKind.Lunge:
                        if (_sprites.run.Length > 0) frames = _sprites.run;
                        offset.x = dir * (int)System.Math.Round(_settings.lungePx * Lunge(m.Progress, m.HandOverProgress));
                        break;
                    case CueKind.Hit:
                        flash = m.Progress < 0.5 && m.BlinkOn(_settings.blinkMs);
                        if (m.Progress < 0.4) offset.x = dir * _settings.knockbackPx;
                        if (_sprites.hit != null && m.Progress < 0.5) frames = new[] { _sprites.hit };
                        break;
                    case CueKind.Miss:
                        offset.x = m.Progress < 0.5 ? dir * _settings.dodgePx : 0;
                        break;
                    case CueKind.Death:
                        visible = m.BlinkOn(_settings.blinkMs);
                        flash = true;
                        break;
                }
            }

            _renderer.sprite = frames.Length == 0 ? null : frames[(int)(System.Math.Max(0, positionMs) / 1000.0 * System.Math.Max(0, _settings.frameFps)) % frames.Length];
            _renderer.enabled = visible;
            _renderer.sortingOrder = 1000 - _home.y;
            transform.localPosition = PixelSnap.ToWorld(_home + offset);

            Flashing = flash && visible;
            var wanted = Flashing && _flashMaterial != null ? _flashMaterial : _material;
            if (wanted != null && _renderer.sharedMaterial != wanted) _renderer.sharedMaterial = wanted;
        }

        /// <summary>상대에 닿는 때(impact)까지 앞으로 나가고, 남은 시간의 3분의 1 동안 멈췄다가 돌아온다.</summary>
        private static double Lunge(double p, double impact)
        {
            if (impact <= 0) impact = 1e-9;
            if (p < impact) return p / impact;
            var back = impact + (1 - impact) / 3;
            if (p < back || back >= 1) return 1;
            return (1 - p) / (1 - back);
        }
    }
}
