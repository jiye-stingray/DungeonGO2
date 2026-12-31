using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

namespace DungeonGO2.Battle.View
{
    /// <summary>
    /// 숫자나 이펙트처럼 잠깐 떴다 사라지는 그림. 낱장 그림 여러 개를 픽셀 간격으로 붙인다.
    /// 위치는 원본 픽셀 단위로만 움직이고, 사라질 때는 깜빡인다.
    /// </summary>
    public sealed class FloatingSprites
    {
        private readonly GameObject _root;
        private readonly List<SpriteRenderer> _parts = new List<SpriteRenderer>();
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
        public IReadOnlyList<SpriteRenderer> Parts => _parts;

        /// <summary>
        /// 수를 글자 그림으로 찍는다. 글자는 외곽선 1px 을 이웃과 겹쳐 붙인다. anchor 는 수 전체의 아래 가운데다.
        /// </summary>
        public static FloatingSprites Number(Transform parent, int value, Sprite[] digits, Vector2Int anchor, Material material, int sortingOrder)
        {
            var text = value.ToString(CultureInfo.InvariantCulture);
            var sprites = new Sprite[text.Length];
            for (var i = 0; i < text.Length; i++) sprites[i] = digits[text[i] - '0'];
            return Word(parent, "Number " + text, sprites, anchor, material, sortingOrder);
        }

        /// <summary>그림 여러 장을 가로로 잇는다. 그림의 피벗은 왼쪽 아래다.</summary>
        public static FloatingSprites Word(Transform parent, string name, Sprite[] sprites, Vector2Int anchor, Material material, int sortingOrder)
        {
            var floating = new FloatingSprites(parent, name, anchor, null);
            var width = 0;
            foreach (var sprite in sprites) width += PixelSnap.Width(sprite) - 1;
            width += 1;

            var x = -(width / 2);
            foreach (var sprite in sprites)
            {
                var part = floating.AddPart(sprite, material, sortingOrder);
                part.transform.localPosition = PixelSnap.ToWorld(new Vector2Int(x, 0));
                x += PixelSnap.Width(sprite) - 1;
            }

            floating.Place(Vector2Int.zero);
            return floating;
        }

        /// <summary>프레임을 차례로 넘기는 이펙트. 그림의 피벗은 가운데다.</summary>
        public static FloatingSprites Effect(Transform parent, string name, Sprite[] frames, Vector2Int anchor, Material material, int sortingOrder)
        {
            var floating = new FloatingSprites(parent, name, anchor, frames);
            floating.AddPart(frames.Length > 0 ? frames[0] : null, material, sortingOrder);
            floating.Place(Vector2Int.zero);
            return floating;
        }

        /// <summary>떠오르는 숫자. 앞 절반에 risePx 만큼 올라가고, 마지막 5분의 1 동안 깜빡이다 사라진다.</summary>
        public void RenderRise(double progress, int risePx, int cueMs, int blinkMs)
        {
            Place(new Vector2Int(0, Mathf.RoundToInt(risePx * Mathf.Clamp01((float)(progress / 0.5)))));
            var visible = progress < 0.8 || (int)(progress * cueMs / Mathf.Max(1, blinkMs)) % 2 == 0;
            SetVisible(visible && progress < 1);
        }

        /// <summary>프레임마다 frameMs 씩 보이고 마지막 프레임 뒤에는 숨는다.</summary>
        public void RenderFrames(double elapsedMs, int frameMs)
        {
            var index = (int)(elapsedMs / Mathf.Max(1, frameMs));
            var inRange = _frames != null && index < _frames.Length;
            if (inRange) _parts[0].sprite = _frames[index];
            SetVisible(inRange);
        }

        public void Destroy()
        {
            if (Application.isPlaying) Object.Destroy(_root);
            else Object.DestroyImmediate(_root);
        }

        private SpriteRenderer AddPart(Sprite sprite, Material material, int sortingOrder)
        {
            var part = new GameObject("Part").AddComponent<SpriteRenderer>();
            part.transform.SetParent(_root.transform, false);
            part.sprite = sprite;
            part.sortingOrder = sortingOrder;
            if (material != null) part.sharedMaterial = material;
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
