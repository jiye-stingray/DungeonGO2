using System;
using UnityEngine;

namespace DungeonGO2.Battle.View.Screen
{
    public enum ButtonKind { Red, Blue, Stone, Gold }

    /// <summary>
    /// 팩의 버튼·패널 짜임을 코드로 늘린 것. 시안(design_art.Canvas 의 panel, button, gauge, cells)과 픽셀까지 같다.
    /// </summary>
    public static class PixelShapes
    {
        /// <summary>펫 그림의 불투명 상자를 18×18 칸 안쪽 16×16 가운데에 놓는다. 16 보다 크면 위를 자른다.</summary>
        public static void PetIcon(PixelPainter p, SpriteBoxes boxes, Sprite sprite, RectInt cell, int order)
        {
            var box = boxes.Of(sprite);
            var width = Mathf.Min(16, box.Right - box.Left);
            var height = Mathf.Min(16, box.Bottom - box.Top);
            var part = new RectInt(box.Left, box.Bottom - height, width, height);
            p.SpritePart(sprite, part, cell.x + 1 + (16 - width) / 2, cell.y + 1 + (16 - height) / 2, order);
        }

        /// <summary>귀퉁이를 2단 계단으로 깎은 네모(시안의 rounded).</summary>
        public static void Rounded(PixelPainter p, int x, int y, int w, int h, Color32 color, int order)
        {
            p.Rect(x + 2, y, w - 4, h, color, order);
            p.Rect(x + 1, y + 1, w - 2, h - 2, color, order);
            p.Rect(x, y + 2, w, h - 4, color, order);
        }

        /// <summary>9분할 패널: 바깥 1px #222222, 안쪽 윗변 1px 밝은 돌, 면, 귀퉁이 1px 깎음.</summary>
        public static void Panel(PixelPainter p, int x, int y, int w, int h, int order, Color32? face = null, Color32? top = null)
        {
            p.Rect(x + 1, y, w - 2, h, Palette.Outline, order);
            p.Rect(x, y + 1, w, h - 2, Palette.Outline, order);
            p.Rect(x + 1, y + 1, w - 2, h - 2, face ?? Palette.Stone1, order);
            p.Rect(x + 2, y + 1, w - 4, 1, top ?? Palette.Stone3, order);
        }

        /// <summary>
        /// 바닥 스위치 짜임의 버튼: 윗면, 아래 2px 옆면, 옆과 아래 1px 외곽선, 윗면 귀퉁이 1px 한 단계 어둡게. 윗변에는 외곽선이 없다.
        /// 눌리면 윗면이 2px 내려가고 옆면이 사라진다. 돌려주는 값은 윗면이다.
        /// </summary>
        public static RectInt Button(PixelPainter p, int x, int y, int w, int h, ButtonKind kind, bool pressed, int order)
        {
            Color32 face, side, corner;
            switch (kind)
            {
                case ButtonKind.Red: face = Palette.Red; side = Palette.Plum; corner = Palette.DarkRed; break;
                case ButtonKind.Blue: face = Palette.Blue; side = Palette.Navy; corner = Palette.Steel; break;
                case ButtonKind.Stone: face = Palette.Stone2; side = Palette.Stone1; corner = Palette.Stone1; break;
                case ButtonKind.Gold: face = Palette.Gold; side = Palette.Rust; corner = Palette.Orange; break;
                default: throw new ArgumentOutOfRangeException(nameof(kind), kind, null);
            }

            RectInt top;
            if (pressed)
            {
                y += 2;
                h -= 2;
                p.Rect(x, y, w, h, Palette.Outline, order);
                p.Rect(x + 1, y, w - 2, h - 1, face, order);
                top = new RectInt(x + 1, y, w - 2, h - 1);
            }
            else
            {
                p.Rect(x, y, w, h, Palette.Outline, order);
                p.Rect(x + 1, y, w - 2, h - 3, face, order);
                p.Rect(x + 1, y + h - 3, w - 2, 2, side, order);
                top = new RectInt(x + 1, y, w - 2, h - 3);
            }

            p.Rect(top.x, top.y, 1, 1, corner, order);
            p.Rect(top.xMax - 1, top.y, 1, 1, corner, order);
            p.Rect(top.x, top.yMax - 1, 1, 1, corner, order);
            p.Rect(top.xMax - 1, top.yMax - 1, 1, 1, corner, order);
            p.Rect(x, y, 1, 1, Palette.Outline, order);
            return top;
        }

        /// <summary>게이지: 테두리 1px, 빈 칸, 채움은 본색과 아래 1px 그늘. 채움 길이는 1px 단위로 반올림(짝수 쪽)한다.</summary>
        public static int Gauge(PixelPainter p, int x, int y, int w, int h, double fraction, Color32 fill, Color32 shade, int order, Color32? empty = null)
        {
            p.Rect(x, y, w, h, Palette.Outline, order);
            var innerW = w - 2;
            var innerH = h - 2;
            p.Rect(x + 1, y + 1, innerW, innerH, empty ?? Palette.Stone1, order);
            var n = FillWidth(fraction, innerW);
            if (n > 0)
            {
                p.Rect(x + 1, y + 1, n, innerH, fill, order);
                if (innerH >= 2) p.Rect(x + 1, y + innerH, n, 1, shade, order);
            }

            return n;
        }

        /// <summary>채움 길이. 시안의 int(round(frac * iw)) 와 같다(파이썬 round 는 짝수 쪽으로 반올림한다).</summary>
        public static int FillWidth(double fraction, int innerWidth)
        {
            var clamped = Math.Max(0.0, Math.Min(1.0, fraction));
            return (int)Math.Round(clamped * innerWidth, MidpointRounding.ToEven);
        }

        /// <summary>에너지 칸. 칸끼리 테두리를 함께 쓴다. 폭은 n × (cw − 1) + 1 이다.</summary>
        public static int Cells(PixelPainter p, int x, int y, int n, int filled, int cw, int ch, int order)
        {
            var w = n * (cw - 1) + 1;
            p.Rect(x, y, w, ch, Palette.Outline, order);
            for (var i = 0; i < n; i++)
            {
                var cx = x + 1 + i * (cw - 1);
                p.Rect(cx, y + 1, cw - 2, ch - 2, i < filled ? Palette.Gold : Palette.Stone1, order);
                if (i < filled && ch - 2 >= 2) p.Rect(cx, y + ch - 2, cw - 2, 1, Palette.Orange, order);
            }

            return w;
        }

        /// <summary>HP 줄과 그 위 3px 쉴드 줄. 쉴드가 없으면 쉴드 줄을 그리지 않는다.</summary>
        public static void HpBar(PixelPainter p, int x, int y, int w, int h, int hp, int maxHp, int shield, int order)
        {
            var max = Math.Max(1, maxHp);
            if (shield > 0)
            {
                var sw = Math.Max(3, (int)Math.Round((double)shield / max * (w - 2), MidpointRounding.ToEven) + 2);
                Gauge(p, x, y - 2, Math.Min(sw, w), 3, 1.0, Palette.Teal, Palette.Blue, order);
            }

            Gauge(p, x, y, w, h, (double)hp / max, Palette.Red, Palette.DarkRed, order);
        }
    }
}
