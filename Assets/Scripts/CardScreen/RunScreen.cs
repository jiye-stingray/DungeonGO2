using System;
using System.Linq;
using DungeonGO2.Battle;
using DungeonGO2.Battle.View;
using DungeonGO2.Battle.View.Screen;
using DungeonGO2.Run;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering.Universal;

namespace DungeonGO2.CardScreen
{
    /// <summary>
    /// 시험 런 하나를 화면에서 처음부터 끝까지: 판(RunBattleHost) → 이기면 카드 화면 → 다음 판(HP 를 이어 감) → 마지막 판이나 패배 뒤 런 결과.
    /// 런 규칙은 <see cref="RunSession"/> 의 창구로만 부른다. 같은 런 시드와 같은 선택이면 화면 없이 돌린 런과 결과가 같다.
    /// </summary>
    public sealed class RunScreen : MonoBehaviour
    {
        public CardScreenArt art;
        public CardScreenSettings settings;
        public RunBattleHost battleHost;
        [Tooltip("그림 렌더러의 재질. 전투 화면과 같은 것")]
        public Material spriteMaterial;
        [Tooltip("전투 화면과 같은 씬이면 비워 둔다. 전투 화면이 카메라를 맞춘다")]
        public Camera screenCamera;
        public PixelPerfectCamera pixelPerfect;

        [Header("데이터")]
        public TextAsset skills;
        public TextAsset statuses;
        public TextAsset battleConfig;
        public TextAsset augments;
        public TextAsset augmentTexts;
        [Tooltip("런 순서 파일(trial-run.json)")]
        public TextAsset runPlan;
        [Tooltip("런 순서 파일이 부르는 판 파일. 이름(확장자 뺀)으로 찾는다")]
        public TextAsset[] battles = new TextAsset[0];
        public int runSeed = 918273;

        private RunData _data;
        private AugmentTexts _texts;
        private CardScreenPainter _painter;
        private ScreenFit _fit;
        private bool _fitPinned;
        private Vector2Int _lastScreen;
        private Rect _lastSafe;
        private CardTarget? _down;
        private bool _subscribed;

        /// <summary>카드 화면의 연출 시간(초). 기본은 Time.unscaledTime 이고, 캡처처럼 한 순간을 멈춰 볼 때 바꾼다.</summary>
        public Func<float> Clock { get; set; } = () => Time.unscaledTime;

        public RunSession Run { get; private set; }
        public AugmentTexts Texts => _texts;
        /// <summary>떠 있는 카드 화면. 판을 싸우는 중이나 런이 끝났으면 null 이다.</summary>
        public CardFlow Flow { get; private set; }
        /// <summary>끝난 런의 결과 창. 런이 끝나지 않았으면 null 이다.</summary>
        public RunResultView RunResult { get; private set; }
        public CardScreenPainter Painter => _painter;
        public ScreenFit Fit => _fit;
        /// <summary>판을 싸우는 중이다.</summary>
        public bool InBattle => Run != null && Run.Phase == RunPhase.Battle && Flow == null;
        /// <summary>판이 시작될 때(몇 번째 판인지, 0 부터).</summary>
        public event Action<int> BattleStarted;
        public event Action<RunResultView> RunEnded;

        private void Start()
        {
            _data = RunData.Read(new RunFiles
            {
                Config = battleConfig.bytes,
                Statuses = statuses.bytes,
                Skills = new[] { skills.bytes },
                Augments = augments.bytes,
                Run = runPlan.bytes,
                Battle = name => battles.FirstOrDefault(battle => battle.name + ".json" == name || battle.name == name)?.bytes
            });
            _texts = AugmentTexts.Read(augmentTexts.bytes, _data.Catalog);
            var root = new GameObject("Card Canvas");
            root.transform.SetParent(transform, false);
            root.transform.localPosition = PixelSnap.ToWorld(new Vector2Int(-ScreenLayout.Width / 2, ScreenLayout.Height / 2));
            _painter = new CardScreenPainter(root.transform, art, spriteMaterial);
            battleHost.Finished += OnBattleFinished;
            _subscribed = true;
            StartRun(runSeed);
        }

        private void OnDestroy()
        {
            if (_subscribed && battleHost != null) battleHost.Finished -= OnBattleFinished;
            _painter?.Dispose();
        }

        /// <summary>새 런을 그 시드로 시작한다.</summary>
        public void StartRun(int seed)
        {
            runSeed = seed;
            Run = new RunSession(_data, seed);
            Flow = null;
            RunResult = null;
            NextBattle();
        }

        private void NextBattle()
        {
            Flow = null;
            _down = null;
            var index = Run.State.BattleIndex;
            battleHost.Play(Run.PrepareBattle());
            BattleStarted?.Invoke(index);
        }

        private void OnBattleFinished(Result result, int hpLeft)
        {
            if (!InBattle) return;
            Run.FinishBattle(result, hpLeft);
            battleHost.Hide();
            if (Run.IsOver)
            {
                RunResult = RunResultView.Of(Run, art);
                RunEnded?.Invoke(RunResult);
                return;
            }

            Flow = new CardFlow(Run, _texts, settings.ToTimings(), Clock());
        }

        private void Update()
        {
            ApplyFit();
            if (Flow != null)
            {
                Flow.Update(Clock());
                HandleInput();
                if (Flow.Done)
                {
                    NextBattle();
                    _painter.Clear();
                    return;
                }
            }
            else if (RunResult != null)
            {
                HandleInput();
            }

            Draw();
        }

        private void Draw()
        {
            var fit = _fit.Zoom > 0 ? _fit : ScreenFit.For(ScreenLayout.Width, ScreenLayout.Height, new Rect(0, 0, ScreenLayout.Width, ScreenLayout.Height));
            var pressed = _down?.Button ?? CardButton.None;
            if (Flow != null) _painter.Draw(Flow, fit, pressed);
            else if (RunResult != null) _painter.DrawRunResult(RunResult, fit, pressed == CardButton.Restart);
            else _painter.Clear();
        }

        // ---------------------------------------------------------------- 입력

        private void HandleInput()
        {
            var pointer = Pointer.current;
            if (pointer == null) return;
            if (pointer.press.wasPressedThisFrame) PointerDown(ToCanvas(pointer.position.ReadValue()));
            if (pointer.press.wasReleasedThisFrame) PointerUp(ToCanvas(pointer.position.ReadValue()));
        }

        /// <summary>누름. 손을 뗄 때 같은 것 위면 눌린다(전투 화면과 같다).</summary>
        public void PointerDown(Vector2Int canvas) => _down = _painter.HitTest(canvas);

        public void PointerUp(Vector2Int canvas)
        {
            var down = _down;
            _down = null;
            var up = _painter.HitTest(canvas);
            if (!down.HasValue || !up.HasValue || down.Value.Button != up.Value.Button || down.Value.Index != up.Value.Index) return;
            Activate(up.Value);
        }

        /// <summary>캔버스의 한 점을 눌렀다 뗀다.</summary>
        public void Tap(Vector2Int canvas)
        {
            PointerDown(canvas);
            PointerUp(canvas);
        }

        private void Activate(CardTarget target)
        {
            if (RunResult != null)
            {
                if (target.Button == CardButton.Restart) StartRun(runSeed + 1);
                return;
            }

            if (Flow == null) return;
            switch (target.Button)
            {
                case CardButton.Card: Flow.TapCard(target.Index); break;
                case CardButton.Skip: Flow.TapSkip(); break;
                case CardButton.Slot: Flow.TapSlot(target.Index); break;
                case CardButton.Cancel: Flow.TapCancel(); break;
                case CardButton.Replace: Flow.TapReplace(); break;
            }
        }

        // ---------------------------------------------------------------- 화면 맞추기

        /// <summary>기기 화면 대신 주어진 크기와 안전 영역에 맞춰 바로 다시 그린다(캡처와 시험). 전투 화면의 FitTo 와 같다.</summary>
        public void FitTo(int width, int height, Rect safeArea)
        {
            _fitPinned = true;
            ApplyFit(new Vector2Int(width, height), safeArea);
            Draw();
        }

        private void ApplyFit()
        {
            if (_fitPinned) return;
            ApplyFit(new Vector2Int(UnityEngine.Screen.width, UnityEngine.Screen.height), UnityEngine.Screen.safeArea);
        }

        private void ApplyFit(Vector2Int size, Rect safe)
        {
            if (size == _lastScreen && safe == _lastSafe && _fit.Zoom > 0) return;
            _lastScreen = size;
            _lastSafe = safe;
            _fit = ScreenFit.For(size.x, size.y, safe);

            if (pixelPerfect != null)
            {
                var natural = Math.Max(1, Math.Min(size.x / ScreenLayout.Width, size.y / ScreenLayout.Height));
                pixelPerfect.refResolutionX = ScreenLayout.Width;
                pixelPerfect.refResolutionY = _fit.Zoom == natural ? ScreenLayout.Height : size.y / _fit.Zoom;
            }

            if (screenCamera != null)
            {
                var position = screenCamera.transform.localPosition;
                screenCamera.transform.localPosition = new Vector3(0, _fit.ShiftPx / (float)PixelSnap.PixelsPerUnit, position.z);
            }
        }

        /// <summary>기기 화면의 점(왼쪽 아래가 0)을 캔버스의 원본 px 로.</summary>
        public Vector2Int ToCanvas(Vector2 screenPoint)
        {
            var origin = _fit.CanvasOrigin;
            var fromTop = _fit.ScreenHeight - screenPoint.y;
            return new Vector2Int(Mathf.FloorToInt((screenPoint.x - origin.x) / _fit.Zoom), Mathf.FloorToInt((fromTop - origin.y) / _fit.Zoom));
        }
    }
}
