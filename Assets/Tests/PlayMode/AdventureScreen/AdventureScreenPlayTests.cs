using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using DungeonGO2.AdventureScreen;
using DungeonGO2.Battle.View;
using DungeonGO2.Battle.View.Screen;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;
#if UNITY_EDITOR
using UnityEditor;
#endif

namespace DungeonGO2.Tests.PlayMode.AdventureScreen
{
    /// <summary>
    /// 모험 화면을 실제 프레임으로 켜고 손으로 채운 값(<see cref="AdventureSamples"/>)으로 화면 여덟 가지를 띄운다.
    /// 모든 자리가 보이는 캔버스 안에 있는지, 팩 색만 쓰는지, 한 번 누르면 고르는지, 입력을 막는 동안 누른 것은 떼어도 고르지 않는지 본다.
    /// DUNGEONGO2_CAPTURE_DIR 이 있으면 시안 상태별 PNG 를 기기 크기마다 남긴다.
    /// </summary>
    public sealed class AdventureScreenPlayTests
    {
        private GameObject _root;
        private Camera _camera;
        private DungeonGO2.AdventureScreen.AdventureScreen _screen;
        private AdventureSamples _samples;
        private float _clock;
        private readonly List<AdventurePick> _picks = new List<AdventurePick>();

        private static readonly (string Name, int Width, int Height, int InsetTop, int InsetBottom)[] Devices =
        {
            ("1080x1920", 1080, 1920, 0, 0),
            ("540x960", 540, 960, 0, 0),
            ("1170x2532", 1170, 2532, 141, 102)
        };

        private static T Load<T>(string path) where T : Object
        {
#if UNITY_EDITOR
            var asset = AssetDatabase.LoadAssetAtPath<T>(path);
            Assert.IsNotNull(asset, path);
            return asset;
#else
            throw new InvalidOperationException("the adventure screen tests read assets in the editor");
#endif
        }

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            _root = new GameObject("Adventure Screen Test");
            _root.SetActive(false);
            _screen = _root.AddComponent<DungeonGO2.AdventureScreen.AdventureScreen>();
            _screen.art = Load<AdventureScreenArt>("Assets/Data/AdventureScreen/AdventureScreenArt.asset");
            _screen.spriteMaterial = Load<BattlePlaybackArt>("Assets/Data/BattlePlayback/BattlePlaybackArt.asset").spriteMaterial;
            _screen.Clock = () => _clock;
            _screen.Picked += pick => _picks.Add(pick);
            _samples = new AdventureSamples(_screen.art);

            _camera = new GameObject("Adventure Screen Camera").AddComponent<Camera>();
            _camera.orthographic = true;
            _camera.clearFlags = CameraClearFlags.SolidColor;
            _camera.backgroundColor = Palette.Outline;
            _camera.transform.position = new Vector3(0, 0, -10);
            _root.SetActive(true);
            _clock = 0;
            _picks.Clear();
            yield return null;
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            if (_root != null) Object.Destroy(_root);
            if (_camera != null) Object.Destroy(_camera.gameObject);
            yield return null;
        }

        // ---------------------------------------------------------------- 도우미

        private IEnumerator Show(string name)
        {
            _screen.Show(_samples.Make(name));
            yield return PastBlock();
        }

        /// <summary>입력 막기가 끝날 때까지 시계를 돌린다.</summary>
        private IEnumerator PastBlock()
        {
            _clock += _screen.timings.InputBlockSeconds + 0.01f;
            yield return null;
        }

        private AdventureTarget Target(AdventureButton button, int index = -1)
        {
            var found = _screen.Painter.Targets.Where(target => target.Button == button && (index < 0 || target.Index == index)).ToArray();
            Assert.IsNotEmpty(found, $"{button} {index} 자리가 그려져 있지 않다");
            return found[0];
        }

        private static Vector2Int Center(RectInt rect) => new Vector2Int(rect.x + rect.width / 2, rect.y + rect.height / 2);

        private void Tap(AdventureButton button, int index = -1) => _screen.Tap(Center(Target(button, index).Rect));

        /// <summary>고른 것이 나올 때까지 몇 프레임 돌린다(문짝 0.25초, 유물 0.6초 포함).</summary>
        private IEnumerator Frames(float seconds = 0f, int frames = 3)
        {
            _clock += seconds;
            for (var i = 0; i < frames; i++) yield return null;
        }

        private static string CaptureDir
        {
            get
            {
                var dir = Environment.GetEnvironmentVariable("DUNGEONGO2_CAPTURE_DIR");
                return string.IsNullOrWhiteSpace(dir) ? null : dir;
            }
        }

        private Texture2D Render(int width, int height, int insetTop, int insetBottom)
        {
            _screen.FitTo(width, height, new Rect(0, insetBottom, width, height - insetTop - insetBottom));
            var fit = _screen.Fit;
            _camera.orthographicSize = height / (float)fit.Zoom / 2f / PixelSnap.PixelsPerUnit;
            _camera.transform.position = new Vector3(0, fit.ShiftPx / (float)PixelSnap.PixelsPerUnit, -10);
            var target = new RenderTexture(width, height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB) { filterMode = FilterMode.Point };
            var image = new Texture2D(width, height, TextureFormat.RGBA32, false);
            var previous = RenderTexture.active;
            try
            {
                _camera.targetTexture = target;
                _camera.Render();
                RenderTexture.active = target;
                image.ReadPixels(new Rect(0, 0, width, height), 0, 0);
                image.Apply();
            }
            finally
            {
                _camera.targetTexture = null;
                RenderTexture.active = previous;
                Object.Destroy(target);
            }

            return image;
        }

        private static HashSet<Color32> _packPalette;

        /// <summary>타일셋 원본 시트와 아틀라스의 불투명 픽셀 색(팩 66색).</summary>
        private static HashSet<Color32> PackPalette()
        {
            if (_packPalette != null) return _packPalette;
            var palette = new HashSet<Color32>();
            const string pack = "Assets/Art/External/0x72_DungeonTilesetII/";
            foreach (var file in new[] { "0x72_DungeonTilesetII_v1.7.png", "atlas_floor-16x16.png", "atlas_walls_low-16x16.png", "atlas_walls_high-16x32.png" })
            {
                var texture = new Texture2D(2, 2);
                Assert.IsTrue(texture.LoadImage(File.ReadAllBytes(pack + file)), file);
                palette.UnionWith(texture.GetPixels32().Where(pixel => pixel.a == 255));
                Object.Destroy(texture);
            }

            return _packPalette = palette;
        }

        /// <summary>
        /// 기기 크기마다 모든 누를 자리가 보이는 캔버스 안인지 보고, 원본 캔버스가 팩 색만 쓰는지 본다. 찍는 폴더가 있으면 PNG 를 남긴다.
        /// </summary>
        private void Shoot(string state)
        {
            var canvas = Render(ScreenLayout.Width, ScreenLayout.Height, 0, 0);
            var allowed = PackPalette();
            var outside = canvas.GetPixels32().Where(pixel => pixel.a != 255 || !allowed.Contains(pixel)).Distinct().Take(5).ToArray();
            CollectionAssert.IsEmpty(outside, state + ": 색상표 밖의 색");
            Save(canvas, "canvas", state);
            Object.Destroy(canvas);

            foreach (var (name, width, height, top, bottom) in Devices)
            {
                var image = Render(width, height, top, bottom);
                var visible = _screen.Fit.VisibleCanvas;
                foreach (var target in _screen.Painter.Targets)
                {
                    Assert.IsTrue(target.Rect.xMin >= visible.xMin && target.Rect.xMax <= visible.xMax && target.Rect.yMin >= visible.yMin && target.Rect.yMax <= visible.yMax,
                        $"{state} {name}: {target.Button} {target.Rect} 가 보이는 캔버스 {visible} 밖이다");
                    Assert.IsTrue(target.Rect.yMax <= ScreenLayout.Height - ScreenLayout.SafeBottom || target.Button == AdventureButton.None,
                        $"{state}: {target.Button} {target.Rect} 가 맨 아래 20px 에 걸친다");
                }

                Save(image, name, state);
                Object.Destroy(image);
            }
        }

        private static void Save(Texture2D image, string folder, string state)
        {
            var dir = CaptureDir;
            if (dir == null) return;
            var path = Path.Combine(dir, "adventure", folder, state + ".png");
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllBytes(path, image.EncodeToPNG());
        }

        // ---------------------------------------------------------------- 시험

        /// <summary>시안의 상태를 모두 띄워 찍는다.</summary>
        [UnityTest]
        public IEnumerator Capture_the_design_states()
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null) Assert.Ignore("그래픽 장치가 없어 화면을 그리지 않는다");
            yield return EveryState(Shoot);
        }

        /// <summary>모든 모험 화면의 모든 상태에서 글자끼리 겹치거나 누를 자리에 걸치지 않고, 벽 윗면 줄 위의 글자에는 바탕이 있다.</summary>
        [UnityTest]
        public IEnumerator Text_boxes_do_not_touch_on_any_adventure_screen()
        {
            var checkedStates = 0;
            yield return EveryState(state =>
            {
                TextLayoutCheck.AssertClean(_screen.Painter.Painter,
                    _screen.Painter.TargetBoxes,
                    _screen.Painter.WallCaps, state);
                checkedStates++;
            });
            Assert.Greater(checkedStates, AdventureSamples.Names.Length, "모든 견본과 눌러서 만든 상태를 봤다");
        }

        /// <summary>시안의 상태를 모두 띄운다. 한 화면 안의 상태(단련 목록, 고른 직후, 건너뛰기 한 번, 포기 확인, 설명 창)는 눌러서 만든다. 상태마다 at 을 부른다.</summary>
        private IEnumerator EveryState(Action<string> at)
        {
            foreach (var name in AdventureSamples.Names)
            {
                yield return Show(name);
                at(name);
            }

            yield return Show("rest_main");
            Tap(AdventureButton.Second);
            Assert.IsTrue(_screen.Ui.TrainOpen, "단련을 누르면 목록이 열린다");
            yield return PastBlock();
            at("rest_train");

            yield return Show("rest_many");
            Tap(AdventureButton.Second);
            yield return PastBlock();
            at("rest_train_many");
            Tap(AdventureButton.TrainNext);
            yield return PastBlock();
            at("rest_train_many_2");

            yield return Show("relic_two");
            Tap(AdventureButton.Skip);
            yield return Frames();
            at("relic_skip_armed");

            yield return Show("relic_two");
            Tap(AdventureButton.RelicCard, 0);
            yield return null;
            Assert.AreEqual(0, _screen.Ui.PickedRelic, "유물을 한 번 누르면 고른다");
            at("relic_picked");

            yield return Show("start_run");
            Tap(AdventureButton.NewRun);
            Assert.IsTrue(_screen.Ui.ConfirmOpen, "진행 중인 모험이 있으면 새로 시작은 확인 창을 띄운다");
            yield return PastBlock();
            at("start_confirm");

            yield return Show("start_challenge");
            Tap(AdventureButton.ChallengePicker);
            Assert.IsTrue(_screen.Ui.ChallengeListOpen, "도전 단계 자리를 누르면 단계 창이 열린다");
            yield return PastBlock();
            at("start_challenge_list");
            Tap(AdventureButton.ChallengeRow, 3);
            yield return null;
            Assert.AreEqual(3, _screen.Ui.Challenge, "열린 줄을 누르면 그 단계를 고른다");
            at("start_challenge_list_3");
            Tap(AdventureButton.ChallengeDone);
            yield return PastBlock();
            at("start_challenge_3");

            yield return Show("start_challenge_five");
            Tap(AdventureButton.ChallengePicker);
            yield return PastBlock();
            at("start_challenge_five_list");
            Tap(AdventureButton.ChallengeRow, 5);
            yield return null;
            Assert.AreEqual(5, _screen.Ui.Challenge, "4단계를 깼으면 5단계 줄도 열려 고를 수 있다");
            at("start_challenge_five_list_5");

            yield return Show("cross_a_3");
            Tap(AdventureButton.BarRelic, 1);
            yield return null;
            at("cross_a_3_relic_open");

            yield return Show("result_win");
            Tap(AdventureButton.ResultRelic, 2);
            yield return null;
            at("result_win_relic_open");
        }

        /// <summary>화면마다 그 화면의 누를 자리를 한 번 누르면 바로 고르거나(확인 단계 없음) 그 화면 안의 상태가 바뀐다.</summary>
        [UnityTest]
        public IEnumerator OneTap_PicksRightAway()
        {
            var cases = new (string Sample, AdventureButton Button, int Index, AdventurePick? Pick, float Wait)[]
            {
                ("cross_a_3", AdventureButton.Door, 1, new AdventurePick(PickKind.Door, 1), 0.25f),
                ("event_box", AdventureButton.Option, 0, new AdventurePick(PickKind.Option, 0), 0f),
                ("event_box_result", AdventureButton.Continue, -1, new AdventurePick(PickKind.Continue), 0f),
                ("rest_main", AdventureButton.First, -1, new AdventurePick(PickKind.RestHeal), 0f),
                ("treasure", AdventureButton.First, -1, new AdventurePick(PickKind.TakeCoins), 0f),
                ("treasure", AdventureButton.Second, -1, new AdventurePick(PickKind.TakeHeal), 0f),
                ("relic_two", AdventureButton.RelicCard, 1, new AdventurePick(PickKind.Relic, 1), 0.6f),
                ("result_lose", AdventureButton.Home, -1, new AdventurePick(PickKind.Home), 0f),
                ("start_run", AdventureButton.ContinueRun, -1, new AdventurePick(PickKind.ContinueRun), 0f),
                ("start_norun", AdventureButton.NewRun, -1, new AdventurePick(PickKind.NewRun, 0), 0f)
            };
            foreach (var c in cases)
            {
                _picks.Clear();
                yield return Show(c.Sample);
                Tap(c.Button, c.Index);
                if (c.Wait > 0)
                {
                    yield return Frames();
                    CollectionAssert.IsEmpty(_picks, $"{c.Sample}: 문짝이 열리거나 획득을 보이는 동안은 아직 넘기지 않는다");
                }

                yield return Frames(c.Wait);
                CollectionAssert.AreEqual(new[] { c.Pick.Value }, _picks, c.Sample);
            }

            _picks.Clear();
            yield return Show("rest_main");
            Tap(AdventureButton.Second);
            yield return PastBlock();
            Tap(AdventureButton.TrainRow, 2);
            yield return Frames();
            CollectionAssert.AreEqual(new[] { new AdventurePick(PickKind.Train, 2) }, _picks, "단련 목록의 줄을 누르면 바로 단련한다");

            _picks.Clear();
            yield return Show("relic_one");
            Tap(AdventureButton.Skip);
            yield return Frames(0.5f);
            CollectionAssert.IsEmpty(_picks, "건너뛰기는 한 번으로 넘기지 않는다");
            Tap(AdventureButton.Skip);
            yield return Frames();
            CollectionAssert.AreEqual(new[] { new AdventurePick(PickKind.SkipRelic) }, _picks, "2초 안에 두 번 누르면 유물 없이 넘긴다");

            _picks.Clear();
            yield return Show("start_prev");
            Tap(AdventureButton.NewRun);
            yield return PastBlock();
            Tap(AdventureButton.ConfirmGiveUp);
            yield return Frames();
            CollectionAssert.AreEqual(new[] { new AdventurePick(PickKind.NewRun, 0) }, _picks, "확인 창에서 포기하고 시작");

            _picks.Clear();
            yield return Show("start_challenge");
            Tap(AdventureButton.ChallengePicker);
            yield return PastBlock();
            Tap(AdventureButton.ChallengeRow, 2);
            yield return null;
            CollectionAssert.IsEmpty(_picks, "단계 줄을 누르면 단계만 바뀌고 모험은 아직 시작하지 않는다");
            Tap(AdventureButton.ChallengeDone);
            yield return PastBlock();
            Tap(AdventureButton.NewRun);
            yield return PastBlock();
            Tap(AdventureButton.ConfirmGiveUp);
            yield return Frames();
            CollectionAssert.AreEqual(new[] { new AdventurePick(PickKind.NewRun, 2) }, _picks, "새로 시작은 고른 단계로 시작한다");
        }

        /// <summary>깬 적이 없으면 도전 단계 자리에 누를 자리가 없고, 단계 창에서 잠긴 줄도 누를 자리가 없다.</summary>
        [UnityTest]
        public IEnumerator LockedChallenges_DoNotReact()
        {
            yield return Show("start_locked");
            Assert.IsFalse(_screen.Painter.Targets.Any(target => target.Button == AdventureButton.ChallengePicker), "깬 적이 없으면 단계 자리를 누를 수 없다");
            _screen.Tap(Center(AdventurePainter.ChallengePickerAlone));
            yield return Frames(1f);
            Assert.IsFalse(_screen.Ui.ChallengeListOpen, "잠긴 자리를 눌러도 창이 열리지 않는다");
            CollectionAssert.IsEmpty(_picks);

            yield return Show("start_challenge");
            Tap(AdventureButton.ChallengePicker);
            yield return PastBlock();
            var rows = _screen.Painter.Targets.Where(target => target.Button == AdventureButton.ChallengeRow).Select(target => target.Index).ToArray();
            CollectionAssert.AreEqual(new[] { 0, 1, 2, 3, 4 }, rows, "열린 줄(보통 ~ 깬 단계 + 1)만 누를 수 있다");
            Assert.IsFalse(_screen.Painter.Targets.Any(target => target.Button == AdventureButton.NewRun || target.Button == AdventureButton.ContinueRun), "창이 열린 동안 뒤의 버튼은 누를 수 없다");
            _screen.Tap(Center(AdventurePainter.ChallengeRowRect(5)));
            yield return Frames(1f);
            Assert.AreEqual(0, _screen.Ui.Challenge, "잠긴 줄을 눌러도 단계가 바뀌지 않는다");
            CollectionAssert.IsEmpty(_picks);
        }

        /// <summary>고를 수 없는 선택지·큰 선택지·단련 줄은 누를 자리가 없어 눌러도 반응이 없다.</summary>
        [UnityTest]
        public IEnumerator DisabledChoices_DoNotReact()
        {
            yield return Show("event_altar_low");
            var off = AdventurePainter.ChoiceRect(0);
            Assert.IsFalse(_screen.Painter.Targets.Any(target => target.Button == AdventureButton.Option && target.Index == 0), "HP 가 모자란 선택지는 누를 자리가 없다");
            _screen.Tap(Center(off));
            yield return Frames(1f);
            CollectionAssert.IsEmpty(_picks);

            yield return Show("rest_none");
            _screen.Tap(Center(AdventurePainter.SecondChoice));
            yield return Frames(1f);
            Assert.IsFalse(_screen.Ui.TrainOpen, "단련할 카드가 없으면 목록이 열리지 않는다");
            CollectionAssert.IsEmpty(_picks);

            yield return Show("rest_main");
            Tap(AdventureButton.Second);
            yield return PastBlock();
            _screen.Tap(Center(AdventurePainter.TrainRect(3)));
            yield return Frames(1f);
            CollectionAssert.IsEmpty(_picks, "이미 진화한 카드는 단련할 수 없다");
        }

        /// <summary>
        /// 모든 새 화면(단련 목록과 포기 확인 창 포함)에서 입력을 막는 동안 누른 것은, 막기가 끝난 뒤 떼어도 고르지 않고 화면 안의 상태도 바꾸지 않는다.
        /// </summary>
        [UnityTest]
        public IEnumerator PressDuringTheBlock_DoesNotPickOnRelease()
        {
            IEnumerator Check(string label, Func<IEnumerator> open)
            {
                yield return open();
                var targets = _screen.Painter.Targets.ToArray();
                Assert.IsNotEmpty(targets, label + ": 누를 자리가 있다");
                foreach (var target in targets)
                {
                    yield return open();
                    Assert.IsFalse(_screen.Ui.AcceptsInput(_clock), label + ": 막 뜬 화면은 누름을 받지 않는다");
                    var before = (_screen.Ui.TrainOpen, _screen.Ui.ConfirmOpen, _screen.Ui.ChallengeListOpen, _screen.Ui.Challenge, _screen.Ui.Tooltip, _screen.Ui.SkipArmedAt, _screen.Ui.NoticeClosed, _screen.Ui.Chosen);
                    _screen.PointerDown(Center(target.Rect));
                    _clock += _screen.timings.InputBlockSeconds + 0.05f;
                    yield return null;
                    _screen.PointerUp(Center(target.Rect));
                    yield return Frames(1f);
                    CollectionAssert.IsEmpty(_picks, $"{label}: 막는 동안 누른 {target.Button} {target.Index} 를 떼도 고르지 않는다");
                    Assert.AreEqual(before, (_screen.Ui.TrainOpen, _screen.Ui.ConfirmOpen, _screen.Ui.ChallengeListOpen, _screen.Ui.Challenge, _screen.Ui.Tooltip, _screen.Ui.SkipArmedAt, _screen.Ui.NoticeClosed, _screen.Ui.Chosen),
                        $"{label}: 막는 동안 누른 {target.Button} {target.Index} 가 화면 상태를 바꾸지 않는다");
                }
            }

            foreach (var name in AdventureSamples.Names)
            {
                yield return Check(name, () => ShowNow(name));
            }

            yield return Check("rest_train", () => OpenThen("rest_main", AdventureButton.Second));
            yield return Check("start_confirm", () => OpenThen("start_run", AdventureButton.NewRun));
            yield return Check("start_challenge_list", () => OpenThen("start_challenge", AdventureButton.ChallengePicker));
        }

        /// <summary>화면을 띄우고 막기가 끝나기 전의 한 프레임.</summary>
        private IEnumerator ShowNow(string name)
        {
            _picks.Clear();
            _screen.Show(_samples.Make(name));
            yield return null;
        }

        /// <summary>화면을 띄워 한 자리를 눌러 그 화면 안의 새 화면(단련 목록, 확인 창)을 막 연 프레임.</summary>
        private IEnumerator OpenThen(string name, AdventureButton button)
        {
            yield return Show(name);
            Tap(button);
            _picks.Clear();
            yield return null;
        }

        /// <summary>단련할 카드가 한 화면에 다 들지 않아도 모든 줄을 누를 수 있고, 줄이 뒤로 버튼이나 화면 밖으로 나가지 않는다.</summary>
        [UnityTest]
        public IEnumerator ManyTrainRows_StayOnScreenAndAllCanBeReached()
        {
            yield return Show("rest_many");
            Tap(AdventureButton.Second);
            yield return PastBlock();
            var view = (CampView)_screen.View;
            var seen = new HashSet<int>();
            for (var page = 0; page < 4 && seen.Count < view.TrainRows.Count(row => row.Enabled); page++)
            {
                yield return Frames();
                foreach (var target in _screen.Painter.Targets.Where(target => target.Button == AdventureButton.TrainRow))
                {
                    Assert.IsTrue(target.Rect.yMax <= AdventurePainter.BackButton.y, $"단련 줄 {target.Index} 가 뒤로 버튼과 겹친다 ({target.Rect})");
                    Assert.IsTrue(target.Rect.yMax <= ScreenLayout.Height, $"단련 줄 {target.Index} 가 화면 밖이다");
                    seen.Add(target.Index);
                }

                if (!_screen.Painter.Targets.Any(target => target.Button == AdventureButton.TrainNext)) break;
                Tap(AdventureButton.TrainNext);
                yield return PastBlock();
            }

            var enabled = Enumerable.Range(0, view.TrainRows.Count).Where(i => view.TrainRows[i].Enabled).ToArray();
            CollectionAssert.AreEquivalent(enabled, seen, "고를 수 있는 단련 줄을 모두 누를 수 있다");
            Tap(AdventureButton.TrainRow, enabled.Last());
            yield return Frames(0.1f);
            Assert.AreEqual(new AdventurePick(PickKind.Train, enabled.Last()), _picks.Last(), "다음 쪽의 줄을 누르면 그 줄의 순서로 고른다");
        }

        /// <summary>설명 창이 열린 동안의 탭은 창을 닫기만 하고 다른 것을 고르지 않는다.</summary>
        [UnityTest]
        public IEnumerator TooltipTap_OnlyClosesTheTooltip()
        {
            yield return Show("cross_a_3");
            Tap(AdventureButton.BarRelic, 0);
            Assert.AreEqual(TooltipSource.BarRelic, _screen.Ui.Tooltip);
            yield return null;
            Tap(AdventureButton.Door, 0);
            yield return Frames(1f);
            Assert.AreEqual(TooltipSource.None, _screen.Ui.Tooltip, "다른 곳을 누르면 닫힌다");
            CollectionAssert.IsEmpty(_picks, "닫는 탭은 문을 고르지 않는다");

            Tap(AdventureButton.BarRelic, 1);
            yield return null;
            Tap(AdventureButton.BarRelic, 1);
            Assert.AreEqual(TooltipSource.None, _screen.Ui.Tooltip, "같은 칸을 다시 누르면 닫힌다");

            Tap(AdventureButton.BarRelic, 0);
            yield return null;
            _screen.Tap(new Vector2Int(90, 300));
            Assert.AreEqual(TooltipSource.None, _screen.Ui.Tooltip, "빈 곳을 눌러도 닫힌다");

            yield return Show("start_prev");
            Assert.IsTrue(_screen.Painter.Targets.Any(target => target.Button == AdventureButton.Notice), "저장 알림 띠가 있다");
            Tap(AdventureButton.Notice);
            yield return null;
            Assert.IsFalse(_screen.Painter.Targets.Any(target => target.Button == AdventureButton.Notice), "누르면 띠가 닫힌다");
            CollectionAssert.IsEmpty(_picks, "띠를 닫는 탭은 아무것도 고르지 않는다");
        }
    }
}
