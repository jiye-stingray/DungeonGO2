using System;
using System.Collections.Generic;
using UnityEngine;

namespace DungeonGO2.Battle.View.Screen
{
    /// <summary>
    /// 미리 구운 도트 글꼴 하나. 글자판 그림과 글자마다의 자리(JSON)를 읽어, 문자열을 설계 크기 그대로 픽셀로 찍는다.
    /// 시안(mock.py 의 text_img)과 같은 규칙이다: 잉크 오른쪽 끝까지가 폭, 위쪽 빈 줄은 자르고, 외곽선은 둘레 1px 이다.
    /// 글자판은 Assets/Art/BattleScreen/Source~/make_battle_screen_art.py 가 만든다.
    /// </summary>
    public sealed class PixelFont
    {
        private readonly Dictionary<char, Glyph> _glyphs = new Dictionary<char, Glyph>();
        private readonly bool[] _ink;
        private readonly int _atlasWidth;

        public PixelFont(TextAsset metrics, Texture2D atlas)
        {
            if (metrics == null) throw new ArgumentNullException(nameof(metrics));
            if (atlas == null) throw new ArgumentNullException(nameof(atlas));
            var file = JsonUtility.FromJson<FontFile>(metrics.text);
            if (file.glyphs == null || file.glyphs.Length % 8 != 0) throw new ArgumentException("글자 표가 8개씩 끊기지 않는다", nameof(metrics));
            if (atlas.width != file.atlasWidth || atlas.height != file.atlasHeight) throw new ArgumentException("글자판 크기가 표와 다르다", nameof(atlas));

            Name = file.name;
            Size = file.size;
            _atlasWidth = atlas.width;
            var pixels = atlas.GetPixels32();
            _ink = new bool[pixels.Length];
            for (var y = 0; y < atlas.height; y++)
            {
                // 텍스처는 아래가 0 이고 표는 위에서부터 잰다.
                var row = (atlas.height - 1 - y) * atlas.width;
                for (var x = 0; x < atlas.width; x++) _ink[row + x] = pixels[y * atlas.width + x].a > 0;
            }

            for (var i = 0; i < file.glyphs.Length; i += 8)
            {
                var g = file.glyphs;
                _glyphs[(char)g[i]] = new Glyph(g[i + 1], g[i + 2], g[i + 3], g[i + 4], g[i + 5], g[i + 6], g[i + 7]);
            }
        }

        public string Name { get; }
        /// <summary>설계 크기(px).</summary>
        public int Size { get; }

        public bool Has(char c) => _glyphs.ContainsKey(c);

        /// <summary>찍을 문자열의 크기. 글꼴에 없는 글자는 빈칸으로 본다.</summary>
        public Vector2Int Measure(string text, bool outline = false, bool bold = false)
        {
            var image = Render(text, Palette.White, outline ? Palette.Outline : (Color32?)null, bold);
            return new Vector2Int(image.Width, image.Height);
        }

        /// <summary>
        /// 글자를 찍는다. bold 는 같은 글자를 1px 옆에 한 번 더 찍는다(시안의 치명타 숫자). 픽셀은 위에서부터 한 줄씩이다.
        /// </summary>
        public PixelImage Render(string text, Color32 fill, Color32? outline = null, bool bold = false)
        {
            text = text ?? "";
            var pad = outline.HasValue ? 1 : 0;
            var right = 0;
            var bottom = 0;
            var pen = 0;
            foreach (var c in text)
            {
                if (!_glyphs.TryGetValue(c, out var glyph)) glyph = _glyphs.TryGetValue(' ', out var space) ? space : default;
                if (glyph.Width > 0)
                {
                    right = Math.Max(right, pen + glyph.OffsetX + glyph.Width);
                    bottom = Math.Max(bottom, glyph.OffsetY + glyph.Height);
                }

                pen += glyph.Advance;
            }

            var width = Math.Max(1, right + 2 * pad + (bold ? 1 : 0));
            var height = Math.Max(1, bottom + 2 * pad);
            var mask = new bool[width * height];
            pen = 0;
            foreach (var c in text)
            {
                if (!_glyphs.TryGetValue(c, out var glyph)) glyph = _glyphs.TryGetValue(' ', out var space) ? space : default;
                for (var y = 0; y < glyph.Height; y++)
                {
                    for (var x = 0; x < glyph.Width; x++)
                    {
                        if (!_ink[(glyph.Y + y) * _atlasWidth + glyph.X + x]) continue;
                        var px = pad + pen + glyph.OffsetX + x;
                        var py = pad + glyph.OffsetY + y;
                        mask[py * width + px] = true;
                        if (bold) mask[py * width + px + 1] = true;
                    }
                }

                pen += glyph.Advance;
            }

            var pixels = new Color32[width * height];
            if (outline.HasValue)
            {
                for (var y = 0; y < height; y++)
                {
                    for (var x = 0; x < width; x++)
                    {
                        if (!mask[y * width + x]) continue;
                        for (var dy = -1; dy <= 1; dy++)
                        {
                            for (var dx = -1; dx <= 1; dx++)
                            {
                                var ox = x + dx;
                                var oy = y + dy;
                                if (ox >= 0 && ox < width && oy >= 0 && oy < height) pixels[oy * width + ox] = outline.Value;
                            }
                        }
                    }
                }
            }

            for (var i = 0; i < mask.Length; i++)
            {
                if (mask[i]) pixels[i] = fill;
            }

            return PixelImage.CropTop(new PixelImage(width, height, pixels));
        }

        [Serializable]
        private sealed class FontFile
        {
            public string name;
            public int size;
            public int atlasWidth;
            public int atlasHeight;
            /// <summary>글자마다 8개: 코드, 글자판 x, y(위에서), 폭, 높이, 원점에서 x, y, 나아갈 폭.</summary>
            public int[] glyphs;
        }

        private readonly struct Glyph
        {
            public Glyph(int x, int y, int width, int height, int offsetX, int offsetY, int advance)
            {
                X = x;
                Y = y;
                Width = width;
                Height = height;
                OffsetX = offsetX;
                OffsetY = offsetY;
                Advance = advance;
            }

            public int X { get; }
            public int Y { get; }
            public int Width { get; }
            public int Height { get; }
            public int OffsetX { get; }
            public int OffsetY { get; }
            public int Advance { get; }
        }
    }

    /// <summary>위에서부터 한 줄씩 적은 픽셀. 알파는 0 이나 255 다.</summary>
    public sealed class PixelImage
    {
        public PixelImage(int width, int height, Color32[] pixels)
        {
            Width = width;
            Height = height;
            Pixels = pixels;
        }

        public int Width { get; }
        public int Height { get; }
        public Color32[] Pixels { get; }

        /// <summary>위쪽의 빈 줄을 잘라 글자 윗선을 맨 위에 맞춘다. 다 비었으면 한 줄을 남긴다.</summary>
        public static PixelImage CropTop(PixelImage image)
        {
            var top = 0;
            while (top < image.Height - 1 && RowEmpty(image, top)) top++;
            if (top == 0) return image;

            var pixels = new Color32[image.Width * (image.Height - top)];
            Array.Copy(image.Pixels, top * image.Width, pixels, 0, pixels.Length);
            return new PixelImage(image.Width, image.Height - top, pixels);
        }

        private static bool RowEmpty(PixelImage image, int y)
        {
            for (var x = 0; x < image.Width; x++)
            {
                if (image.Pixels[y * image.Width + x].a > 0) return false;
            }

            return true;
        }

        /// <summary>점 필터, 압축 없는 sRGB 텍스처로 만든다. 색이 그대로 나간다.</summary>
        public Texture2D ToTexture(string name)
        {
            var texture = new Texture2D(Width, Height, TextureFormat.RGBA32, false, false)
            {
                name = name,
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp,
                hideFlags = HideFlags.DontSave
            };
            var flipped = new Color32[Pixels.Length];
            for (var y = 0; y < Height; y++) Array.Copy(Pixels, y * Width, flipped, (Height - 1 - y) * Width, Width);
            texture.SetPixels32(flipped);
            texture.Apply(false, false);
            return texture;
        }
    }
}
