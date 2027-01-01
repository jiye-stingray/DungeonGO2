using System;
using System.Collections.Generic;
using UnityEngine;

namespace DungeonGO2.Battle.View.Screen
{
    public enum TextAlign { Left, Center, Right }

    /// <summary>
    /// 이번 프레임에 찍은 것 하나의 자리. Layer 는 정렬 순서(sortingOrder)이고, 같은 층에서는 Sequence 가 큰 것이 위다.
    /// Text 는 글자일 때의 글이고 면이면 null 이다.
    /// </summary>
    public readonly struct DrawnBox
    {
        public DrawnBox(RectInt box, int layer, int sequence, string text)
        {
            Box = box;
            Layer = layer;
            Sequence = sequence;
            Text = text;
        }

        public RectInt Box { get; }
        public int Layer { get; }
        public int Sequence { get; }
        public string Text { get; }

        /// <summary>이것이 other 보다 위에 그려진다.</summary>
        public bool Above(DrawnBox other) => Layer != other.Layer ? Layer > other.Layer : Sequence > other.Sequence;
    }

    /// <summary>
    /// 180×320 원본 픽셀 캔버스(왼쪽 위가 0, 아래로 갈수록 y 가 크다)에 매 프레임 그린다.
    /// 그릴 때마다 스프라이트 렌더러를 빌려 쓰고, End 에서 쓰지 않은 것을 숨긴다. 위치는 언제나 1px 의 배수다.
    /// 면은 색마다 만든 1×1 텍스처를 정수배로 늘리고(정점 색을 곱하지 않아 색이 그대로 나간다), 글자는 PixelFont 로 찍은 텍스처다.
    /// </summary>
    public sealed class PixelPainter : IDisposable
    {
        private const int MaxCachedTexts = 600;

        private readonly Transform _root;
        private readonly Material _material;
        private readonly List<SpriteRenderer> _pool = new List<SpriteRenderer>();
        private readonly Dictionary<Color32, Sprite> _solids = new Dictionary<Color32, Sprite>();
        private readonly Dictionary<string, Sprite> _texts = new Dictionary<string, Sprite>();
        private readonly Dictionary<(Sprite, RectInt), Sprite> _crops = new Dictionary<(Sprite, RectInt), Sprite>();
        private readonly List<DrawnBox> _drawnTexts = new List<DrawnBox>();
        private readonly List<DrawnBox> _drawnSolids = new List<DrawnBox>();
        private int _used;

        /// <param name="root">캔버스의 왼쪽 위가 놓일 곳.</param>
        public PixelPainter(Transform root, Material material)
        {
            _root = root ? root : throw new ArgumentNullException(nameof(root));
            _material = material;
        }

        /// <summary>
        /// 같은 순서(sortingOrder) 안에서는 나중에 그린 것이 위다. 시안처럼 차례로 덧그리게 카메라 쪽으로 조금씩 당긴다.
        /// </summary>
        private float Depth => -_used * 0.0001f;

        /// <summary>
        /// 재질을 따로 주지 않은 사각형·그림·글자를 모두 이 재질로 그린다. 팝업 뒤를 팩 색표 안에서 한 단계 어둡게 그릴 때 잠깐 켠다.
        /// null 이면 기본 재질이다.
        /// </summary>
        public Material Tint { get; set; }

        /// <summary>그리는 것의 순서(sortingOrder)에 더하는 값. 다른 화면 위에 띠 같은 것을 얹을 때 쓴다.</summary>
        public int OrderOffset { get; set; }

        /// <summary>이번 프레임에 그린 렌더러 수.</summary>
        public int Used => _used;

        /// <summary>이번 프레임에 <see cref="Text"/> 로 찍은 글자 상자. 글자끼리 겹치지 않는지 볼 때 쓴다.</summary>
        public IReadOnlyList<DrawnBox> Texts => _drawnTexts;

        /// <summary>이번 프레임에 <see cref="Rect"/> 로 칠한 면. 글자 밑에 바탕이 깔렸는지 볼 때 쓴다.</summary>
        public IReadOnlyList<DrawnBox> Solids => _drawnSolids;

        /// <summary>새 프레임을 시작한다. 글자 그림이 너무 쌓였으면 이때 비운다(그리는 도중에 비우면 이미 놓은 글자가 사라진다).</summary>
        public void Begin()
        {
            _used = 0;
            _drawnTexts.Clear();
            _drawnSolids.Clear();
            if (_texts.Count > MaxCachedTexts) ClearTexts();
        }

        public void End()
        {
            for (var i = _used; i < _pool.Count; i++)
            {
                if (_pool[i].enabled) _pool[i].enabled = false;
            }
        }

        /// <summary>한 색 사각형.</summary>
        public void Rect(int x, int y, int w, int h, Color32 color, int order)
        {
            if (w <= 0 || h <= 0) return;
            _drawnSolids.Add(new DrawnBox(new RectInt(x, y, w, h), order + OrderOffset, _used, null));
            var r = Next(order, Solid(color), Tint);
            r.flipX = false;
            r.transform.localPosition = PixelSnap.ToWorld(new Vector2Int(x, -(y + h)), Depth);
            r.transform.localScale = new Vector3(w, h, 1);
        }

        /// <summary>그림을 그 그림 상자의 왼쪽 위가 (x, y) 에 오게 놓는다. 피벗은 어디든 된다.</summary>
        public void Sprite(Sprite sprite, int x, int y, int order, bool flipX = false, Material material = null)
        {
            if (sprite == null) return;
            var r = Next(order, sprite, material ? material : Tint);
            var w = PixelSnap.Width(sprite);
            var h = PixelSnap.Height(sprite);
            var pivot = new Vector2Int(Mathf.RoundToInt(sprite.pivot.x), Mathf.RoundToInt(sprite.pivot.y));
            r.flipX = flipX;
            r.transform.localScale = Vector3.one;
            r.transform.localPosition = PixelSnap.ToWorld(new Vector2Int(x + (flipX ? w - pivot.x : pivot.x), -(y + h) + pivot.y), Depth);
        }

        /// <summary>그림의 일부(그림 안의 원본 px, 왼쪽 위 기준)만 놓는다. 텍스처를 읽지 않고 잘라 쓴다.</summary>
        public void SpritePart(Sprite sprite, RectInt part, int x, int y, int order, bool flipX = false, Material material = null)
        {
            if (sprite == null) return;
            Sprite(Crop(sprite, part), x, y, order, flipX, material);
        }

        /// <summary>글자를 찍는다. (x, y) 는 정렬의 기준점이고 y 는 글자 윗선이다. 찍은 크기를 돌려준다.</summary>
        public Vector2Int Text(PixelFont font, string text, int x, int y, Color32 fill, int order, TextAlign align = TextAlign.Left,
            Color32? outline = null, bool bold = false)
        {
            var sprite = TextSprite(font, text, fill, outline, bold);
            var w = PixelSnap.Width(sprite);
            if (align == TextAlign.Center) x -= w / 2;
            else if (align == TextAlign.Right) x -= w;
            var h = PixelSnap.Height(sprite);
            _drawnTexts.Add(new DrawnBox(new RectInt(x, y, w, h), order + OrderOffset, _used, text));
            Sprite(sprite, x, y, order);
            return new Vector2Int(w, h);
        }

        /// <summary>글자 그림. 같은 글꼴·글자·색이면 한 번만 만든다.</summary>
        public Sprite TextSprite(PixelFont font, string text, Color32 fill, Color32? outline = null, bool bold = false)
        {
            var key = $"{font.Name}|{text}|{fill.r},{fill.g},{fill.b}|{(outline.HasValue ? outline.Value.r + "," + outline.Value.g + "," + outline.Value.b : "-")}|{bold}";
            if (_texts.TryGetValue(key, out var cached)) return cached;

            var image = font.Render(text, fill, outline, bold);
            var texture = image.ToTexture(key);
            var sprite = UnityEngine.Sprite.Create(texture, new Rect(0, 0, image.Width, image.Height), Vector2.zero, PixelSnap.PixelsPerUnit, 0,
                SpriteMeshType.FullRect);
            sprite.name = key;
            _texts[key] = sprite;
            return sprite;
        }

        public void Dispose()
        {
            ClearTexts();
            foreach (var sprite in _solids.Values) DestroySprite(sprite, true);
            _solids.Clear();
            foreach (var sprite in _crops.Values) DestroySprite(sprite, false);
            _crops.Clear();
        }

        private SpriteRenderer Next(int order, Sprite sprite, Material material)
        {
            SpriteRenderer r;
            if (_used < _pool.Count)
            {
                r = _pool[_used];
            }
            else
            {
                r = new GameObject("Pixel").AddComponent<SpriteRenderer>();
                r.transform.SetParent(_root, false);
                _pool.Add(r);
            }

            _used++;
            r.enabled = true;
            r.sprite = sprite;
            r.sortingOrder = order + OrderOffset;
            var wanted = material != null ? material : _material;
            if (wanted != null && r.sharedMaterial != wanted) r.sharedMaterial = wanted;
            return r;
        }

        private Sprite Solid(Color32 color)
        {
            if (_solids.TryGetValue(color, out var sprite)) return sprite;
            var texture = new PixelImage(1, 1, new[] { color }).ToTexture($"Solid {color.r},{color.g},{color.b},{color.a}");
            sprite = UnityEngine.Sprite.Create(texture, new Rect(0, 0, 1, 1), Vector2.zero, PixelSnap.PixelsPerUnit, 0, SpriteMeshType.FullRect);
            _solids[color] = sprite;
            return sprite;
        }

        private Sprite Crop(Sprite sprite, RectInt part)
        {
            var key = (sprite, part);
            if (_crops.TryGetValue(key, out var cropped)) return cropped;
            var rect = sprite.rect;
            var source = new Rect(rect.x + part.x, rect.y + rect.height - part.y - part.height, part.width, part.height);
            cropped = UnityEngine.Sprite.Create(sprite.texture, source, Vector2.zero, PixelSnap.PixelsPerUnit, 0, SpriteMeshType.FullRect);
            cropped.name = sprite.name + " part";
            _crops[key] = cropped;
            return cropped;
        }

        private void ClearTexts()
        {
            foreach (var sprite in _texts.Values) DestroySprite(sprite, true);
            _texts.Clear();
        }

        private static void DestroySprite(Sprite sprite, bool withTexture)
        {
            if (sprite == null) return;
            var texture = sprite.texture;
            if (Application.isPlaying)
            {
                UnityEngine.Object.Destroy(sprite);
                if (withTexture) UnityEngine.Object.Destroy(texture);
            }
            else
            {
                UnityEngine.Object.DestroyImmediate(sprite);
                if (withTexture) UnityEngine.Object.DestroyImmediate(texture);
            }
        }
    }
}
