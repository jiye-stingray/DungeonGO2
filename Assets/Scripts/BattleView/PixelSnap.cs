using UnityEngine;

namespace DungeonGO2.Battle.View
{
    /// <summary>원본 픽셀 격자. 그림은 16px 이 1 유닛이고, 위치는 언제나 1px 의 배수다.</summary>
    public static class PixelSnap
    {
        public const int PixelsPerUnit = 16;

        public static Vector3 ToWorld(Vector2Int pixel, float z = 0f)
        {
            return new Vector3(pixel.x / (float)PixelsPerUnit, pixel.y / (float)PixelsPerUnit, z);
        }

        public static Vector2Int ToPixel(Vector3 world)
        {
            return new Vector2Int(Mathf.RoundToInt(world.x * PixelsPerUnit), Mathf.RoundToInt(world.y * PixelsPerUnit));
        }

        public static int Height(Sprite sprite) => sprite == null ? 0 : Mathf.RoundToInt(sprite.rect.height);

        public static int Width(Sprite sprite) => sprite == null ? 0 : Mathf.RoundToInt(sprite.rect.width);
    }
}
