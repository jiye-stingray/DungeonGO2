using System.Collections.Generic;
using System.Linq;
using DungeonGO2.Battle.View.Screen;
using NUnit.Framework;
using UnityEngine;

namespace DungeonGO2.Tests.PlayMode.AdventureScreen
{
    /// <summary>
    /// 한 프레임에 찍은 글자 상자(<see cref="PixelPainter.Texts"/>)가 서로 겹치거나 누를 자리에 걸치지 않는지, 벽 윗면의 밝은 줄 위에 바탕 없이 놓이지 않는지 본다.
    /// 누를 자리는 <c>TargetBoxes</c> 로 받는다(누를 수 없는 자리는 Text 가 null 이라 보지 않는다). 글자 사이에는 1px 이상 틈이 있어야 한다. 위에 그린 면이 아래 글자를 가리면(창, 설명 풍선) 겹친 것으로 보지 않고, 통째로 가려진 글자는 보지 않는다.
    /// </summary>
    internal static class TextLayoutCheck
    {
        public static void AssertClean(PixelPainter painter, IEnumerable<DrawnBox> targets, IEnumerable<DrawnBox> wallCaps, string state)
        {
            var problems = Problems(painter, targets, wallCaps);
            Assert.IsEmpty(problems, state + ": " + string.Join(" / ", problems));
        }

        public static List<string> Problems(PixelPainter painter, IEnumerable<DrawnBox> targets, IEnumerable<DrawnBox> wallCaps)
        {
            var problems = new List<string>();
            var solids = painter.Solids;
            // 위에 그린 창이 통째로 가린 글자는 보이지 않으므로 보지 않는다.
            var texts = painter.Texts.Where(t => !string.IsNullOrWhiteSpace(t.Text) && t.Box.width > 0 && t.Box.height > 0 && !Covered(t.Box, solids, t, null)).ToList();

            for (var i = 0; i < texts.Count; i++)
            {
                for (var j = i + 1; j < texts.Count; j++)
                {
                    var (lower, upper) = texts[j].Above(texts[i]) ? (texts[i], texts[j]) : (texts[j], texts[i]);
                    var overlap = Intersect(Grow(lower.Box, 1), upper.Box);
                    if (overlap == null) continue;
                    if (Covered(overlap.Value, solids, lower, upper)) continue;
                    problems.Add($"\"{lower.Text}\" {lower.Box} 와 \"{upper.Text}\" {upper.Box} 가 붙거나 겹친다");
                }
            }

            foreach (var text in texts)
            {
                foreach (var target in targets.Where(t => t.Text != null))
                {
                    var overlap = Intersect(target.Box, text.Box);
                    if (Contains(target.Box, text.Box) || overlap == null) continue;
                    // 누를 자리보다 나중에 깐 판(설명 풍선) 위의 글자는 그 자리를 가린다.
                    if (text.Above(target) && Covered(overlap.Value, solids, target, text)) continue;
                    problems.Add($"\"{text.Text}\" {text.Box} 가 누를 자리 {target.Text} {target.Box} 에 걸친다");
                }

                foreach (var cap in wallCaps)
                {
                    if (cap.Above(text)) continue;
                    var overlap = Intersect(cap.Box, text.Box);
                    if (overlap == null || Covered(overlap.Value, solids, cap, text)) continue;
                    problems.Add($"\"{text.Text}\" {text.Box} 가 바탕 없이 벽 윗면 줄 {cap.Box} 에 걸친다");
                }
            }

            return problems;
        }

        private static RectInt Grow(RectInt r, int by) => new RectInt(r.x - by, r.y - by, r.width + by * 2, r.height + by * 2);

        private static bool Contains(RectInt outer, RectInt inner) =>
            inner.xMin >= outer.xMin && inner.yMin >= outer.yMin && inner.xMax <= outer.xMax && inner.yMax <= outer.yMax;

        private static RectInt? Intersect(RectInt a, RectInt b)
        {
            var x0 = Mathf.Max(a.xMin, b.xMin);
            var y0 = Mathf.Max(a.yMin, b.yMin);
            var x1 = Mathf.Min(a.xMax, b.xMax);
            var y1 = Mathf.Min(a.yMax, b.yMax);
            return x1 > x0 && y1 > y0 ? new RectInt(x0, y0, x1 - x0, y1 - y0) : (RectInt?)null;
        }

        /// <summary>area 의 모든 픽셀을 below 보다 위, above 보다 아래(above 가 null 이면 맨 위까지)에 그린 면이 덮는다.</summary>
        private static bool Covered(RectInt area, IReadOnlyList<DrawnBox> solids, DrawnBox below, DrawnBox? above)
        {
            var between = solids.Where(s => s.Above(below) && (above == null || above.Value.Above(s)) && Intersect(s.Box, area) != null).Select(s => s.Box).ToList();
            if (between.Count == 0) return false;
            for (var y = area.yMin; y < area.yMax; y++)
            {
                for (var x = area.xMin; x < area.xMax; x++)
                {
                    var p = new Vector2Int(x, y);
                    if (!between.Any(s => s.Contains(p))) return false;
                }
            }

            return true;
        }
    }
}
