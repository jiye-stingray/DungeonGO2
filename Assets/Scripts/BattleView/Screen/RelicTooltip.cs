using System.Collections.Generic;
using UnityEngine;

namespace DungeonGO2.Battle.View.Screen
{
    /// <summary>
    /// 유물 하나를 화면에 보이는 값. 전투 화면의 유물 줄과 모험 화면의 런 막대·결과 창이 같이 쓴다.
    /// 전투 규칙의 판 설정에는 유물이 없어, 모험이 가진 유물 목록을 화면에 따로 넘긴다.
    /// </summary>
    public sealed class RelicBadge
    {
        public string Id;
        public Sprite Icon;
        public string Name;
        public string Description;
        /// <summary>설명 창 아래 덧붙임 줄("얻은 곳: 스테이지 2 엘리트"). 없으면 null.</summary>
        public string Origin;
        /// <summary>이 유물이 플레이어에게 붙이는 패시브 스킬의 id. 전투에서 그 패시브가 발동하면 칸이 반짝인다.</summary>
        public IReadOnlyList<string> PassiveSkillIds = new string[0];
    }

    /// <summary>
    /// 유물(또는 카드) 설명 창: 창 위 3줄 꼭지, K 귀퉁이 2단, 테두리 #d3bfa9, 면 #483b3a, 이름 Galmuri9 금색, 효과 Galmuri9 2줄, 덧붙임 Galmuri7.
    /// 시안 mock_adv.py 의 tooltip 과 같다.
    /// </summary>
    public static class RelicTooltip
    {
        public const int X = 4;
        public const int Width = 172;
        public const int MaxLines = 2;
        public const int LineStep = 12;

        /// <summary>효과가 드는 폭.</summary>
        public const int TextWidth = Width - 12;

        /// <summary>창의 높이: 20 + 12 × 효과 줄 수 (+12 덧붙임).</summary>
        public static int Height(PixelFont g9, string description, string extra) =>
            20 + LineStep * TextWrap.Lines(g9, description, TextWidth).Count + (string.IsNullOrEmpty(extra) ? 0 : LineStep);

        /// <summary>창을 그리고 그 사각형을 돌려준다. anchorX 는 가리키는 칸의 가운데 x 다.</summary>
        public static RectInt Draw(PixelPainter p, PixelFont g9, PixelFont g7, int anchorX, int y, string name, string description, string extra, int order)
        {
            var lines = TextWrap.Lines(g9, description, TextWidth);
            var h = Height(g9, description, extra);
            for (var i = 0; i < 3; i++) p.Rect(anchorX - i, y - 3 + i, 1 + 2 * i, 1, Palette.Outline, order);
            p.Rect(anchorX, y - 1, 1, 1, Palette.Stone4, order);
            PixelShapes.Rounded(p, X, y, Width, h, Palette.Outline, order);
            PixelShapes.Rounded(p, X + 1, y + 1, Width - 2, h - 2, Palette.Stone4, order);
            p.Rect(X + 2, y + 2, Width - 4, h - 4, Palette.Stone1, order);
            p.Rect(anchorX - 1, y, 3, 2, Palette.Stone1, order);
            p.Rect(anchorX, y - 1, 1, 1, Palette.Stone4, order);
            p.Text(g9, name, X + 6, y + 5, Palette.Gold, order);
            for (var i = 0; i < lines.Count && i < MaxLines; i++) p.Text(g9, lines[i], X + 6, y + 18 + LineStep * i, Palette.White, order);
            if (!string.IsNullOrEmpty(extra)) p.Text(g7, extra, X + 6, y + 18 + LineStep * lines.Count, Palette.Stone4, order);
            return new RectInt(X, y, Width, h);
        }
    }

    /// <summary>글을 폭에 맞춰 띄어쓰기 자리에서 줄로 나눈다. 줄바꿈 문자는 그대로 줄을 나눈다. 시안의 wrap 과 같다.</summary>
    public static class TextWrap
    {
        public static IReadOnlyList<string> Lines(PixelFont font, string text, int maxWidth)
        {
            var lines = new List<string>();
            if (string.IsNullOrEmpty(text)) return lines;
            foreach (var part in text.Split('\n'))
            {
                var current = "";
                foreach (var word in part.Split(' '))
                {
                    var joined = current.Length > 0 ? current + " " + word : word;
                    if (current.Length == 0 || font.Measure(joined).x <= maxWidth) current = joined;
                    else
                    {
                        lines.Add(current);
                        current = word;
                    }
                }

                lines.Add(current);
            }

            return lines;
        }
    }
}
