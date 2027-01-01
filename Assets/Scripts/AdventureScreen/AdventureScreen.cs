using System;
using DungeonGO2.Battle.View;
using DungeonGO2.Battle.View.Screen;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering.Universal;

namespace DungeonGO2.AdventureScreen
{
    /// <summary>
    /// 모험 화면 하나를 띄우고 누름을 받는다. 무엇을 띄울지는 밖(모험 진행)이 <see cref="Show"/> 로 정하고, 고른 것은 <see cref="Picked"/> 로 알린다.
    /// 화면은 규칙을 부르지 않고 값을 다시 계산하지 않는다. 한 화면 안의 상태(단련 목록, 확인 창, 설명 창, 건너뛰기 한 번)만 <see cref="AdventureUi"/> 가 가진다.
    /// </summary>
    public sealed class AdventureScreen : MonoBehaviour
    {
        public AdventureScreenArt art;
        [Tooltip("그림 렌더러의 재질. 전투 화면과 같은 것")]
        public Material spriteMaterial;
        [Tooltip("전투 화면과 같은 씬이면 비워 둔다. 전투 화면이 카메라를 맞춘다")]
        public Camera screenCamera;
        public PixelPerfectCamera pixelPerfect;
        public AdventureTimings timings = new AdventureTimings();

        private AdventurePainter _painter;
        private AdventureUi _ui;
        private ScreenFit _fit;
        private bool _fitPinned;
        private Vector2Int _lastScreen;
        private Rect _lastSafe;
        private AdventureTarget? _down;
        private string _warning;

        /// <summary>기기 화면의 크기와 안전 영역. 기본은 지금 기기 화면이고, 시험이 폰을 돌린 것처럼 바꾼다.</summary>
        public Func<(Vector2Int Size, Rect Safe)> Device { get; set; } =
            () => (new Vector2Int(UnityEngine.Screen.width, UnityEngine.Screen.height), UnityEngine.Screen.safeArea);

        /// <summary>연출 시간(초). 기본은 Time.unscaledTime 이고, 캡처처럼 한 순간을 멈춰 볼 때 바꾼다.</summary>
        public Func<float> Clock { get; set; } = () => Time.unscaledTime;

        public AdventurePainter Painter => _painter;
        public AdventureUi Ui => _ui;
        public ScreenFit Fit => _fit;
        public AdventureView View => _ui?.View;

        /// <summary>
        /// 저장 실패 띠의 글. 없으면 null. 화면을 감춘 동안(전투, 카드 화면)에도 띠만 그린다. 띠는 누름을 막지 않는다.
        /// </summary>
        public string Warning
        {
            get => _warning;
            set
            {
                if (_warning == value) return;
                _warning = value;
                Prepare();
                if (enabled) Draw();
                else _painter.DrawWarning(value, CurrentFit);
            }
        }

        /// <summary>고른 것. 누른 칸을 한 프레임 밝힌 뒤(문은 열린 뒤, 유물은 "획득!" 뒤) 알린다.</summary>
        public event Action<AdventurePick> Picked;

        private void Awake()
        {
            Prepare();
        }

        private void Prepare()
        {
            if (_painter != null) return;
            var root = new GameObject("Adventure Canvas");
            root.transform.SetParent(transform, false);
            root.transform.localPosition = PixelSnap.ToWorld(new Vector2Int(-ScreenLayout.Width / 2, ScreenLayout.Height / 2));
            _painter = new AdventurePainter(root.transform, art, spriteMaterial);
            _ui = new AdventureUi(timings);
        }

        private void OnDestroy() => _painter?.Dispose();

        /// <summary>새 화면을 띄운다. 입력 막기가 다시 시작된다.</summary>
        public void Show(AdventureView view)
        {
            Prepare();
            enabled = true;
            _down = null;
            _ui.Show(view, Clock());
            Draw();
        }

        /// <summary>화면을 지운다(전투 화면이 보일 때).</summary>
        public void Hide()
        {
            Prepare();
            _down = null;
            _painter.DrawWarning(_warning, CurrentFit);
            enabled = false;
        }

        private void OnEnable()
        {
            if (_ui?.View != null) Draw();
        }

        private void Update()
        {
            if (_ui?.View == null) return;
            ApplyFit();
            var pick = _ui.Update(Clock());
            if (pick.HasValue)
            {
                Picked?.Invoke(pick.Value);
                if (!enabled) return;
            }

            HandleInput();
            Draw();
        }

        private void Draw()
        {
            if (_ui?.View == null) return;
            _painter.Draw(_ui, CurrentFit, _down, Clock(), _warning);
            _ui.MarkDrawn();
        }

        private ScreenFit CurrentFit => _fit.Zoom > 0 ? _fit : ScreenFit.For(ScreenLayout.Width, ScreenLayout.Height, new Rect(0, 0, ScreenLayout.Width, ScreenLayout.Height));

        // ---------------------------------------------------------------- 입력

        private void HandleInput()
        {
            var pointer = Pointer.current;
            if (pointer == null) return;
            if (pointer.press.wasPressedThisFrame) PointerDown(ToCanvas(pointer.position.ReadValue()));
            if (pointer.press.wasReleasedThisFrame) PointerUp(ToCanvas(pointer.position.ReadValue()));
        }

        /// <summary>
        /// 누름. 손을 뗄 때 같은 것 위면 눌린다. 누름을 받지 않는 동안(화면이 바뀐 뒤 0.3초, 고른 것을 내놓기 전) 누른 것은 기억하지 않아,
        /// 막기가 끝난 뒤 떼어도 고르지 않는다. 설명 창이 열려 있으면 어디를 눌러도 닫는 탭이다.
        /// </summary>
        public void PointerDown(Vector2Int canvas)
        {
            if (_ui == null || !_ui.AcceptsInput(Clock()))
            {
                _down = null;
                return;
            }

            _down = _painter.HitTest(canvas) ?? (_ui.Tooltip != TooltipSource.None ? new AdventureTarget(new RectInt(canvas, Vector2Int.one), AdventureButton.None) : (AdventureTarget?)null);
        }

        public void PointerUp(Vector2Int canvas)
        {
            var down = _down;
            _down = null;
            if (!down.HasValue) return;
            var up = _painter.HitTest(canvas) ?? new AdventureTarget(new RectInt(canvas, Vector2Int.one), AdventureButton.None);
            if (down.Value.Button == AdventureButton.None || !down.Value.Same(up))
            {
                // 설명 창이 열린 동안 빈 곳을 누르거나 누른 채 벗어나면 창만 닫는다.
                if (_ui.Tooltip != TooltipSource.None) _ui.Activate(new AdventureTarget(new RectInt(canvas, Vector2Int.one), AdventureButton.None), Clock());
                return;
            }

            _ui.Activate(up, Clock());
            Draw();
        }

        /// <summary>캔버스의 한 점을 눌렀다 뗀다.</summary>
        public void Tap(Vector2Int canvas)
        {
            PointerDown(canvas);
            PointerUp(canvas);
        }

        // ---------------------------------------------------------------- 화면 맞추기

        /// <summary>기기 화면 대신 주어진 크기와 안전 영역에 맞춰 바로 다시 그린다(캡처와 시험). 전투 화면의 FitTo 와 같다.</summary>
        public void FitTo(int width, int height, Rect safeArea)
        {
            _fitPinned = true;
            ApplyFit(new Vector2Int(width, height), safeArea);
            if (enabled) Draw();
            else _painter.DrawWarning(_warning, CurrentFit);
        }

        /// <summary>감춘 동안(카드 화면)에도 기기 화면이 바뀌면(폰을 돌리면) 맞춤과 카메라를 따라 바꾼다. 카드 화면의 터치도 이 맞춤으로 옮긴다.</summary>
        public void KeepFit() => ApplyFit();

        private void ApplyFit()
        {
            if (_fitPinned) return;
            var device = Device();
            ApplyFit(device.Size, device.Safe);
        }

        private void ApplyFit(Vector2Int size, Rect safe)
        {
            if (size == _lastScreen && safe == _lastSafe && _fit.Zoom > 0) return;
            _lastScreen = size;
            _lastSafe = safe;
            _fit = ScreenFit.For(size.x, size.y, safe);
            ScreenCamera.Apply(_fit, size, screenCamera, pixelPerfect);
        }

        /// <summary>기기 화면의 점(왼쪽 아래가 0)을 캔버스의 원본 px 로.</summary>
        public Vector2Int ToCanvas(Vector2 screenPoint) => _fit.ToCanvas(screenPoint);
    }
}
