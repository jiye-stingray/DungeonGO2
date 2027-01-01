using System;
using System.Collections.Generic;
using UnityEngine;

namespace DungeonGO2.Battle.View.Screen
{
    /// <summary>전장 한 칸의 타일. width 가 16 보다 작으면 캔버스 오른쪽 끝이라 왼쪽만 찍는다.</summary>
    public readonly struct FieldTile
    {
        public FieldTile(Sprite sprite, int x, int y, int width)
        {
            Sprite = sprite;
            X = x;
            Y = y;
            Width = width;
        }

        public Sprite Sprite { get; }
        public int X { get; }
        public int Y { get; }
        public int Width { get; }
    }

    /// <summary>
    /// 전장의 벽 두 줄과 바닥을 어디에 어떤 타일로 까는가. 전투 화면과 그 위에 뜨는 카드 화면이 같은 전장을 그린다.
    /// 캔버스 밖 위아래(긴 화면)도 바닥을 깔고, 양옆은 카메라 배경(#222222)이다.
    /// </summary>
    public static class BattleField
    {
        /// <summary>그릴 차례대로의 타일. 벽 맨 윗줄은 벽과 벽 윗면 두 장이 겹친다.</summary>
        public static IEnumerable<FieldTile> Tiles(BattleScreenArt art, RectInt visible)
        {
            var field = ScreenLayout.Field;
            var top = Mathf.Min(field.y, FloorRow(visible.yMin));
            var bottom = Mathf.Max(field.yMax, visible.yMax);
            for (var y = top; y < bottom; y += 16)
            {
                for (var x = 0; x < ScreenLayout.Width; x += 16)
                {
                    var width = Mathf.Min(16, ScreenLayout.Width - x);
                    var row = (y - field.y) / 16;
                    if (y == field.y)
                    {
                        yield return new FieldTile(art.wallMid, x, y, width);
                        yield return new FieldTile(art.wallTopMid, x, y, width);
                    }
                    else if (row == 1)
                    {
                        var column = x / 16;
                        yield return new FieldTile(column == 2 || column == 8 ? art.wallBanner : column == 5 ? art.wallHole : art.wallMid, x, y, width);
                    }
                    else
                    {
                        yield return new FieldTile(FloorAt(art, x / 16, row), x, y, width);
                    }
                }
            }
        }

        private static int FloorRow(int y) => ScreenLayout.Field.y + (int)Math.Floor((y - ScreenLayout.Field.y) / 16.0) * 16;

        /// <summary>대부분 첫 타일이고 일곱 칸에 하나쯤 다른 타일이 섞인다. 자리마다 정해져 있다. 모험 화면의 바닥도 같은 규칙으로 깐다.</summary>
        public static Sprite FloorAt(BattleScreenArt art, int column, int row)
        {
            var floors = art.floors;
            if (floors.Length == 0) return null;
            var hash = ((column * 73856093) ^ (row * 19349663)) & 0x7fffffff;
            return hash % 13 < 6 || floors.Length == 1 ? floors[0] : floors[1 + hash / 13 % (floors.Length - 1)];
        }
    }
}
