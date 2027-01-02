using System;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace DungeonGO2.Battle.View.Screen
{
    /// <summary>
    /// 180×320 캔버스를 그리는 카메라를 기기 화면에 맞춘다. 전투 화면과 런 화면이 같은 카메라를 같은 계산으로 맞춘다.
    /// </summary>
    public static class ScreenCamera
    {
        /// <summary>
        /// 화면 맞춤(<paramref name="fit"/>)대로 픽셀 퍼펙트 기준 해상도와 카메라 높이를 바꾼다.
        /// 배율이 화면을 가득 채우는 배율보다 작으면(안전 영역 때문에) 기준 높이를 늘려 같은 배율이 되게 한다.
        /// </summary>
        public static void Apply(ScreenFit fit, Vector2Int size, Camera camera, PixelPerfectCamera pixelPerfect)
        {
            if (pixelPerfect != null)
            {
                var natural = Math.Max(1, Math.Min(size.x / ScreenLayout.Width, size.y / ScreenLayout.Height));
                pixelPerfect.refResolutionX = ScreenLayout.Width;
                pixelPerfect.refResolutionY = fit.Zoom == natural ? ScreenLayout.Height : size.y / fit.Zoom;
            }

            if (camera != null)
            {
                var position = camera.transform.localPosition;
                camera.transform.localPosition = new Vector3(0, fit.ShiftPx / (float)PixelSnap.PixelsPerUnit, position.z);
            }
        }
    }
}
