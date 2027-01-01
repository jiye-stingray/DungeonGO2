using UnityEngine;

namespace DungeonGO2.Battle.View.Screen
{
    /// <summary>전투 화면이 칠하는 색. 모두 0x72 DungeonTileset II 의 66색 안이다(docs/art/style.md "색상표").</summary>
    public static class Palette
    {
        public static readonly Color32 Outline = Hex(0x222222);
        public static readonly Color32 Stone1 = Hex(0x483b3a);
        public static readonly Color32 Stone2 = Hex(0x775c55);
        public static readonly Color32 Stone3 = Hex(0xaa8d7a);
        public static readonly Color32 Stone4 = Hex(0xd3bfa9);
        public static readonly Color32 White = Hex(0xfdf7ed);
        public static readonly Color32 Gold = Hex(0xfacb3e);
        public static readonly Color32 Orange = Hex(0xee8e2e);
        public static readonly Color32 Rust = Hex(0xc56025);
        public static readonly Color32 Red = Hex(0xda4e38);
        public static readonly Color32 DarkRed = Hex(0x9f294e);
        public static readonly Color32 Plum = Hex(0x5f2d56);
        public static readonly Color32 Blue = Hex(0x5698cc);
        public static readonly Color32 Teal = Hex(0x72d6ce);
        public static readonly Color32 Navy = Hex(0x243f4c);
        public static readonly Color32 Steel = Hex(0x417089);
        public static readonly Color32 Lime = Hex(0x97da3f);
        public static readonly Color32 Mist = Hex(0xb6cbcf);
        public static readonly Color32 Purple = Hex(0x5956bd);
        /// <summary>결과 창 뒤 막. 화면 전체를 어둡게 하는 반투명은 style.md 가 허락한 예외다.</summary>
        public static readonly Color32 Dim = new Color32(0x22, 0x22, 0x22, 170);

        public static Color32 Hex(int rgb) => new Color32((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb, 255);
    }
}
