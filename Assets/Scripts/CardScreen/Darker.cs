using System.Collections.Generic;
using DungeonGO2.Battle.View.Screen;
using UnityEngine;

namespace DungeonGO2.CardScreen
{
    /// <summary>
    /// 팩 색상표 안에서 한 단계 어두운 색. 시안의 design_art.DARKER 와 셰이더 SpriteDarker 의 표와 같다. 표에 없는 색은 #483b3a 다.
    /// 면과 글자는 이 표로 색을 바꿔 칠하고, 그림은 셰이더로 그린다.
    /// </summary>
    public static class Darker
    {
        private static readonly Dictionary<int, int> Table = new Dictionary<int, int>
        {
            [0xfdf7ed] = 0xd3bfa9, [0xd3bfa9] = 0xaa8d7a, [0xaa8d7a] = 0x775c55, [0x775c55] = 0x483b3a, [0x483b3a] = 0x222222,
            [0xfacb3e] = 0xee8e2e, [0xee8e2e] = 0xc56025, [0xc56025] = 0x8f4029, [0x8f4029] = 0x62232f, [0x62232f] = 0x222222,
            [0xda4e38] = 0x9f294e, [0x9f294e] = 0x5f2d56, [0x5f2d56] = 0x222222,
            [0x97da3f] = 0x4ba747, [0x4ba747] = 0x3d734f, [0x3d734f] = 0x314152, [0x314152] = 0x222222,
            [0x72d6ce] = 0x5698cc, [0x5698cc] = 0x417089, [0x417089] = 0x243f4c, [0x243f4c] = 0x222222, [0x55a894] = 0x417089,
            [0x5956bd] = 0x1f1833, [0xb6cbcf] = 0x7b8994, [0x7b8994] = 0x414859, [0xdc4a7b] = 0x9f294e,
            [0xfccba3] = 0xd8a57d, [0xc38d70] = 0xb58057, [0xb58057] = 0x8a503e, [0xffad3b] = 0xee8e2e,
            [0x222222] = 0x222222, [0x2a2a3a] = 0x222222
        };

        public static Color32 Of(Color32 color)
        {
            var rgb = (color.r << 16) | (color.g << 8) | color.b;
            var darker = Palette.Hex(Table.TryGetValue(rgb, out var found) ? found : 0x483b3a);
            darker.a = color.a;
            return darker;
        }

        public static Color32 If(bool dim, Color32 color) => dim ? Of(color) : color;
    }
}
