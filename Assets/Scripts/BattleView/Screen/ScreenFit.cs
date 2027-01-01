using System;
using UnityEngine;

namespace DungeonGO2.Battle.View.Screen
{
    /// <summary>
    /// 기기 화면에 180×320 캔버스를 놓는 법. 배율은 정수 하나이고(style.md "한 화면에 배율 하나"), 가장 큰 배율에서
    /// 캔버스 윗변이 안전 영역 위쪽 안에, 캔버스 맨 아래 20px 빈칸이 홈 표시줄을 덮도록 위아래로 옮긴다.
    /// 그래도 안 되면 배율을 하나 줄인다. 남는 위아래는 바닥 타일, 양옆은 #222222 가 보인다.
    /// </summary>
    public readonly struct ScreenFit
    {
        private ScreenFit(int zoom, int shiftPx, int screenWidth, int screenHeight)
        {
            Zoom = zoom;
            ShiftPx = shiftPx;
            ScreenWidth = screenWidth;
            ScreenHeight = screenHeight;
        }

        /// <summary>원본 1px 이 기기 몇 px 인가.</summary>
        public int Zoom { get; }
        /// <summary>가운데에서 캔버스를 아래로 옮긴 원본 px. 음수면 위로 옮겼다.</summary>
        public int ShiftPx { get; }
        public int ScreenWidth { get; }
        public int ScreenHeight { get; }

        /// <summary>캔버스 왼쪽 위의 기기 px(위에서부터 잰다). 가운데 놓을 때의 나머지는 버린다.</summary>
        public Vector2Int CanvasOrigin => new Vector2Int((ScreenWidth - ScreenLayout.Width * Zoom) / 2,
            (ScreenHeight - ScreenLayout.Height * Zoom) / 2 + ShiftPx * Zoom);

        /// <summary>화면에 보이는 캔버스 범위(원본 px). 캔버스보다 넓으면 음수나 180·320 을 넘는다.</summary>
        public RectInt VisibleCanvas
        {
            get
            {
                var origin = CanvasOrigin;
                var left = -Ceil(origin.x, Zoom);
                var top = -Ceil(origin.y, Zoom);
                var right = ScreenLayout.Width + Ceil(ScreenWidth - origin.x - ScreenLayout.Width * Zoom, Zoom);
                var bottom = ScreenLayout.Height + Ceil(ScreenHeight - origin.y - ScreenLayout.Height * Zoom, Zoom);
                return new RectInt(left, top, right - left, bottom - top);
            }
        }

        /// <param name="safeArea">유니티 Screen.safeArea 와 같이 왼쪽 아래가 0 인 기기 px.</param>
        public static ScreenFit For(int screenWidth, int screenHeight, Rect safeArea)
        {
            if (screenWidth <= 0 || screenHeight <= 0) throw new ArgumentOutOfRangeException(nameof(screenWidth), "화면 크기가 0 이하다");

            var safeTop = Mathf.Max(0, screenHeight - Mathf.CeilToInt(safeArea.yMax));
            var safeBottom = Mathf.Max(0, Mathf.FloorToInt(safeArea.yMin));
            var safeLeft = Mathf.Max(0, Mathf.FloorToInt(safeArea.xMin));
            var safeRight = Mathf.Max(0, screenWidth - Mathf.CeilToInt(safeArea.xMax));
            var largest = Mathf.Max(1, Mathf.Min(screenWidth / ScreenLayout.Width, screenHeight / ScreenLayout.Height));

            for (var zoom = largest; zoom >= 1; zoom--)
            {
                var canvasWidth = ScreenLayout.Width * zoom;
                var canvasHeight = ScreenLayout.Height * zoom;
                var left = (screenWidth - canvasWidth) / 2;
                if (left < safeLeft || screenWidth - left - canvasWidth < safeRight) continue;

                var centered = (screenHeight - canvasHeight) / 2;
                // 윗변은 안전 영역 안, 캔버스 아래 빈칸까지 합한 아래 여백은 홈 표시줄보다 커야 한다.
                var minShift = Ceil(safeTop - centered, zoom);
                var maxShift = Floor(screenHeight - canvasHeight + ScreenLayout.SafeBottom * zoom - safeBottom - centered, zoom);
                if (minShift > maxShift) continue;

                var shift = Mathf.Clamp(0, minShift, maxShift);
                return new ScreenFit(zoom, shift, screenWidth, screenHeight);
            }

            return new ScreenFit(1, 0, screenWidth, screenHeight);
        }

        private static int Ceil(int value, int by) => (int)Math.Ceiling(value / (double)by);

        private static int Floor(int value, int by) => (int)Math.Floor(value / (double)by);

        /// <summary>
        /// 기기 화면의 점(왼쪽 아래가 0)을 캔버스의 원본 px 로. 픽셀 퍼펙트 카메라가 작은 화면에 그려 키우므로
        /// 카메라의 변환 대신 이 자리로 잰다.
        /// </summary>
        public Vector2Int ToCanvas(Vector2 screenPoint)
        {
            var origin = CanvasOrigin;
            var fromTop = ScreenHeight - screenPoint.y;
            return new Vector2Int(Mathf.FloorToInt((screenPoint.x - origin.x) / Zoom), Mathf.FloorToInt((fromTop - origin.y) / Zoom));
        }

        public override string ToString() => $"zoom={Zoom} shift={ShiftPx} origin={CanvasOrigin} visible={VisibleCanvas}";
    }
}
