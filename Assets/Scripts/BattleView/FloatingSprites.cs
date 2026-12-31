using System.Collections.Generic;
using System.Globalization;
using DungeonGO2.Battle.Playback;
using UnityEngine;

namespace DungeonGO2.Battle.View
{
    /// <summary>떠 있는 그림이 그려질 재질과 순서.</summary>
    public readonly struct SpriteLayer
    {
        public SpriteLayer(Material material, int sortingOrder)
        {
            Material = material;
            SortingOrder = sortingOrder;
        }

        public Material Material { get; }
        public int SortingOrder { get; }
    }

    /// <summary>
    /// 숫자나 이펙트처럼 잠깐 떴다 사라지는 그림. 글자는 떠오르다 깜빡이며 사라지고, 이펙트는 프레임을 넘긴 뒤 숨는다.
    /// 위치는 원본 픽셀 단위로만 움직인다.
    /// </summary>
    public sealed class FloatingSprites
    {
        private readonly GameObject _root;
        private readonly List<SpriteRenderer> _parts = new List<SpriteRenderer>();
        /// <summary>이펙트의 프레임. 글자면 null 이다.</summary>
        private readonly Sprite[] _frames;
        private readonly Vector2Int _anchor;

        private FloatingSprites(Transform parent, string name, Vector2Int anchor, Sprite[] frames)
        {
            _root = new GameObject(name);
            _root.transform.SetParent(parent, false);
            _anchor = anchor;
            _frames = frames;
        }

        public GameObject GameObject => _root;

        /// <summary>수를 글자 그림으로 찍는다. anchor 는 수 전체의 아래 가운데다.</summary>
        public static FloatingSprites Number(Transform parent, int value, Sprite[] digits, Vector2Int anchor, SpriteLayer layer)
        {
            var text = value.ToString(CultureInfo.InvariantCulture);
            var sprites = new Sprite[text.Length];
            for (var i = 0; i < text.Length; i++) sprites[i] = digits[text[i] - '0'];
            return Word(parent, "Number " + text, sprites, anchor, layer);
        }

        /// <summary>그림 여러 장을 가로로 잇는다. 그림의 피벗은 왼쪽 아래이고, 외곽선 1px 을 이웃과 겹쳐 붙인다.</summary>
        public static FloatingSprites Word(Transform parent, string name, Sprite[] sprites, Vector2Int anchor, SpriteLayer layer)
        {
            var floating = new FloatingSprites(parent, name, anchor, null);
            var width = 1;
            foreach (var sprite in sprites) width += PixelSnap.Width(sprite) - 1;

            var x = -(width / 2);
            foreach (var sprite in sprites)
            {
                floating.AddPart(sprite, layer).transform.localPosition = PixelSnap.ToWorld(new Vector2Int(x, 0));
                x += PixelSnap.Width(sprite) - 1;
            }

            floating.Place(Vector2Int.zero);
            return floating;
        }

        /// <summary>프레임을 차례로 넘기는 이펙트. 그림의 피벗은 가운데다.</summary>
        public static FloatingSprites Effect(Transform parent, string name, Sprite[] frames, Vector2Int anchor, SpriteLayer layer)
        {
            var floating = new FloatingSprites(parent, name, anchor, frames ?? new Sprite[0]);
            floating.AddPart(floating._frames.Length > 0 ? floating._frames[0] : null, layer);
            floating.Place(Vector2Int.zero);
            return floating;
        }

        public void Render(CueMoment moment, BattlePlaybackSettings settings)
        {
            if (_frames != null)
            {
                var index = (int)(moment.ElapsedMs / Mathf.Max(1, settings.effectFrameMs));
                var inRange = index < _frames.Length;
                if (inRange) _parts[0].sprite = _frames[index];
                SetVisible(inRange && !moment.IsOver);
                return;
            }

            // 앞 절반에 떠오르고, 마지막 5분의 1 동안 깜빡이다 사라진다.
            Place(new Vector2Int(0, Mathf.RoundToInt(settings.numberRisePx * Mathf.Clamp01((float)(moment.Progress / 0.5)))));
            SetVisible(!moment.IsOver && (moment.Progress < 0.8 || moment.BlinkOn(settings.blinkMs)));
        }

        public void Destroy()
        {
            if (Application.isPlaying) Object.Destroy(_root);
            else Object.DestroyImmediate(_root);
        }

        private SpriteRenderer AddPart(Sprite sprite, SpriteLayer layer)
        {
            var part = new GameObject("Part").AddComponent<SpriteRenderer>();
            part.transform.SetParent(_root.transform, false);
            part.sprite = sprite;
            part.sortingOrder = layer.SortingOrder;
            if (layer.Material != null) part.sharedMaterial = layer.Material;
            _parts.Add(part);
            return part;
        }

        private void Place(Vector2Int offset)
        {
            _root.transform.localPosition = PixelSnap.ToWorld(_anchor + offset);
        }

        private void SetVisible(bool visible)
        {
            foreach (var part in _parts) part.enabled = visible;
        }
    }
}
