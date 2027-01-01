using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using DungeonGO2.Battle;
using DungeonGO2.Battle.Data;
using DungeonGO2.Battle.Playback;
using DungeonGO2.Battle.View.Screen;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;
using EventType = DungeonGO2.Battle.EventType;
using Screen = DungeonGO2.Battle.View.Screen.BattleScreen;

namespace DungeonGO2.Tests.PlayMode.BattleScreen
{
    /// <summary>
    /// 전투 화면 씬을 실제 프레임으로 켜고, 화면의 버튼 자리를 눌러 한 판을 끝낸다.
    /// 같은 입력을 규칙에만 넣은 판과 결과가 같은지, 배속과 건너뛰기가 결과를 바꾸지 않는지,
    /// 여러 해상도에서 캔버스가 정수배로 또렷하게 같은 자리에 그려지는지 본다.
    /// DUNGEONGO2_CAPTURE_DIR 이 있으면 상태별 화면을 PNG 로 남긴다.
    /// </summary>
    public class BattleScreenPlayTests
    {
        private const string Scene = "BattleScreen";
        private const int MaxFrames = 20000;

        private Screen _screen;
        private Scene _previousScene;
        private Scene _scene;
        private float _captureDeltaTime;
        /// <summary>영상용으로 기록할 때만 채운다: 몇 번째 프레임에 캔버스 어디를 눌렀나.</summary>
        private List<(int Frame, Vector2Int At)> _taps;
        private int _frame;

        /// <summary>한 판 안에서 넣은 입력. Step 은 그 전에 부른 규칙 진행 횟수다.</summary>
        private sealed class Input
        {
            public int Step;
            public string Kind;
            public int Value;

            public override string ToString() => $"{Step}:{Kind}:{Value}";
        }

        /// <summary>BattleScreen 씬을 덧붙여 읽고 활성 씬으로 둔다. 전투 화면은 이 씬 안에서만 찾는다.</summary>
        [UnitySetUp]
        public IEnumerator SetUp()
        {
            _previousScene = SceneManager.GetActiveScene();
            var before = SceneManager.sceneCount;
            yield return SceneManager.LoadSceneAsync(Scene, LoadSceneMode.Additive);
            _scene = SceneManager.GetSceneAt(before);
            Assert.AreEqual(Scene, _scene.name);
            SceneManager.SetActiveScene(_scene);
            yield return null;
            _screen = _scene.GetRootGameObjects().Select(root => root.GetComponentInChildren<Screen>(true)).FirstOrDefault(found => found != null);
            Assert.IsNotNull(_screen, "씬에 전투 화면이 있다");
            _captureDeltaTime = Time.captureDeltaTime;
            Time.captureDeltaTime = 0.05f;
        }

        /// <summary>원래 활성 씬으로 돌리고 BattleScreen 씬을 내린다. 남겨 두면 뒤에 도는 테스트의 카메라에 전투 화면이 찍힌다.</summary>
        [UnityTearDown]
        public IEnumerator TearDown()
        {
            Time.captureDeltaTime = _captureDeltaTime;
            if (_previousScene.IsValid() && _previousScene.isLoaded) SceneManager.SetActiveScene(_previousScene);
            if (_scene.IsValid() && _scene.isLoaded) yield return SceneManager.UnloadSceneAsync(_scene);
        }

        // ---------------------------------------------------------------- 누르기

        /// <summary>그려진 버튼 자리. 판 고르기 줄만 번호로 가른다.</summary>
        private HudTarget Target(HudButton button, int index = 0)
        {
            var found = _screen.Hud.Targets.Where(target => target.Button == button && target.UnitId == null && (button != HudButton.Pick || target.Index == index)).ToArray();
            Assert.IsNotEmpty(found, $"{button} {index} 버튼이 그려져 있지 않다");
            return found[0];
        }

        private bool Has(HudButton button) => _screen.Hud.Targets.Any(target => target.Button == button && target.UnitId == null);

        private void Tap(RectInt rect)
        {
            var at = new Vector2Int(rect.x + rect.width / 2, rect.y + rect.height / 2);
            _taps?.Add((_frame, at));
            _screen.PointerDown(at);
            _screen.PointerUp(at);
        }

        private void Tap(HudButton button, int index = 0) => Tap(Target(button, index).Rect);

        /// <summary>판 고르기에서 index 번째 판을 누른다.</summary>
        private IEnumerator Pick(int index)
        {
            Assert.IsTrue(_screen.Picking, "판 고르기가 떠 있다");
            yield return null;
            Tap(HudButton.Pick, index);
            yield return null;
            Assert.IsFalse(_screen.Picking);
            Assert.IsNotNull(_screen.Battle);
        }

        private int BattleIndex(string name) => Array.FindIndex(_screen.battles, battle => battle.name == name);

        private static int AutoTurns(BattleState state) =>
            state.Events.Count(e => e.Type == EventType.ActionChosen && e.ActorId == 0 && ((ActionChosenPayload)e.Payload).ChosenBy == Chooser.AutoBattle);

        /// <summary>
        /// 사람이 하듯 화면을 눌러 한 판을 끝낸다. 내 턴이면 살아 있는 적을 돌아가며 탭하고, 에너지가 모자란 스킬을 먼저 눌러 알림을 보고,
        /// 쓸 수 있는 스킬과 일반 공격을 번갈아 낸다. 세 번째 내 턴에 자동전투를 켜고, 자동으로 두 턴이 지나면 끈다.
        /// skipEveryPart 면 직접 조작 중 재생이 시작될 때마다 전장을 눌러 건너뛴다.
        /// </summary>
        private IEnumerator PlayByTaps(List<Input> inputs, bool skipEveryPart, Action onFrame = null)
        {
            var live = _screen.Battle;
            var turn = 0;
            var autoOff = false;
            for (var frame = 0; frame < MaxFrames && _screen.Result == null; frame++)
            {
                if (_screen.AwaitingInput)
                {
                    turn++;
                    if (turn == 3)
                    {
                        Tap(HudButton.Auto);
                        Assert.IsTrue(live.State.AutoBattle, "자동 버튼으로 켠다");
                        inputs.Add(new Input { Step = live.Steps, Kind = "auto", Value = 1 });
                    }
                    else
                    {
                        Choose(live, turn, inputs);
                    }
                }
                else if (live.State.AutoBattle && !autoOff && AutoTurns(live.State) >= 2)
                {
                    autoOff = true;
                    Tap(HudButton.Auto);
                    Assert.IsFalse(live.State.AutoBattle, "자동 버튼으로 끈다");
                    inputs.Add(new Input { Step = live.Steps, Kind = "auto", Value = 0 });
                }
                else if (skipEveryPart && _screen.Playing && !live.State.AutoBattle)
                {
                    // 전장 위 빈 벽 자리. 버튼도 유닛도 아니다. 자동전투 중의 건너뛰기는 입력이 필요할 때까지 넘기므로 끄기 전에는 누르지 않는다.
                    Tap(new RectInt(88, 28, 4, 4));
                }

                onFrame?.Invoke();
                yield return null;
            }

            Assert.IsNotNull(_screen.Result, "결과 창이 뜬다");
        }

        private void Choose(LiveBattle live, int turn, List<Input> inputs)
        {
            var enemyTargets = _screen.Hud.Targets.Where(target => target.UnitId.HasValue && target.UnitId != 0).ToArray();
            Assert.IsNotEmpty(enemyTargets, "살아 있는 적을 누를 수 있다");
            var tap = enemyTargets[turn % enemyTargets.Length];
            Tap(tap.Rect);
            Assert.AreEqual(tap.UnitId, live.State.Focus.UnitId, "누른 적에게 마커가 간다");
            Assert.AreEqual(tap.UnitId, _screen.Tracker.Current.FocusId, "화면의 마커도 행동을 내기 전에 옮겨진다");
            inputs.Add(new Input { Step = live.Steps, Kind = "focus", Value = tap.UnitId.Value });

            var slots = live.State.Slots.InstanceIds;
            var unaffordable = Enumerable.Range(0, slots.Count).Where(i => slots[i].HasValue && !live.CanUse(slots[i].Value)).ToArray();
            if (unaffordable.Length > 0)
            {
                var steps = live.Steps;
                Tap(HudButton.Skill0 + unaffordable[0]);
                Assert.IsNotNull(_screen.Toast, "에너지가 모자라면 알림이 뜬다");
                Assert.IsTrue(_screen.AwaitingInput, "알림 뒤에도 입력을 기다린다");
                Assert.AreEqual(steps, live.Steps, "규칙은 나아가지 않았다");
            }

            var usable = Enumerable.Range(0, slots.Count).Where(i => slots[i].HasValue && live.CanUse(slots[i].Value)).ToArray();
            if (turn % 2 == 0 && usable.Length > 0)
            {
                var slot = usable[turn / 2 % usable.Length];
                var id = slots[slot].Value;
                var steps = live.Steps;
                Tap(HudButton.Skill0 + slot);
                Assert.AreEqual(steps + 1, live.Steps, "스킬을 누르면 한 턴 나아간다");
                inputs.Add(new Input { Step = steps, Kind = "skill", Value = id });
            }
            else
            {
                var steps = live.Steps;
                Tap(HudButton.Attack);
                Assert.AreEqual(steps + 1, live.Steps, "공격을 누르면 한 턴 나아간다");
                inputs.Add(new Input { Step = steps, Kind = "basic", Value = 0 });
            }
        }

        /// <summary>같은 입력을 규칙에만 넣는다. 화면도 LiveBattle 도 거치지 않는다.</summary>
        private BattleState RulesOnly(int battleIndex, IReadOnlyList<Input> inputs)
        {
            var reader = new BattleDataReader(_screen.skills.bytes, _screen.statuses.bytes, _screen.battleConfig.bytes);
            var setup = reader.Battle(_screen.battles[battleIndex].bytes, _screen.seed);
            setup.AutoBattle = false;
            var battle = new BattleSimulation(setup, new TemporaryBattleRules());
            var steps = 0;
            var next = 0;
            while (true)
            {
                for (; next < inputs.Count && inputs[next].Step == steps; next++)
                {
                    var input = inputs[next];
                    switch (input.Kind)
                    {
                        case "focus": Assert.IsTrue(battle.SetFocus(input.Value), input.ToString()); break;
                        case "skill": Assert.IsTrue(battle.SubmitAction(ActionType.Skill, input.Value), input.ToString()); break;
                        case "basic": Assert.IsTrue(battle.SubmitAction(ActionType.BasicAttack), input.ToString()); break;
                        case "auto": Assert.IsTrue(battle.SetAutoBattle(input.Value == 1), input.ToString()); break;
                        default: throw new ArgumentException(input.Kind);
                    }
                }

                if (battle.Step() == StepResult.Ended) break;
                steps++;
                Assert.Less(steps, 10000, "전투가 끝나지 않는다. 입력 기록이 빠졌을 수 있다");
            }

            Assert.AreEqual(inputs.Count, next, "남은 입력이 있다");
            return battle.State;
        }

        private IEnumerator SetSpeedByTaps(int speed)
        {
            for (var i = 0; i < 5 && _screen.Speed != speed; i++)
            {
                Tap(HudButton.Speed);
                yield return null;
            }

            Assert.AreEqual(speed, _screen.Speed);
        }

        private void AssertScreenShowsTheEnd()
        {
            var state = _screen.Battle.State;
            Assert.AreEqual(state.Result, _screen.Result.Result);
            Assert.IsTrue(_screen.director.IsFinished, "재생이 끝났다");
            foreach (var unit in state.Units)
            {
                var shown = _screen.director.Cursor.Model[unit.UnitId];
                Assert.AreEqual(unit.CurrentHp, shown.Hp, "unit " + unit.UnitId + " HP");
                Assert.AreEqual(unit.Shield, shown.Shield, "unit " + unit.UnitId + " 쉴드");
                Assert.AreEqual(unit.IsAlive, shown.IsAlive, "unit " + unit.UnitId);
                Assert.AreEqual(unit.Energy, _screen.Tracker.Current.Units[unit.UnitId].Energy, "unit " + unit.UnitId + " 에너지");
            }

            Assert.AreEqual(state.Round, _screen.Tracker.Current.Round, "라운드");
        }

        // ---------------------------------------------------------------- 테스트

        [UnityTest]
        public IEnumerator Buttons_PlayABattleToTheEndLikeTheRulesAlone(
            [Values("sample-battle", "skill-battle", "boss-battle", "status-battle", "pet-five-battle")] string battle)
        {
            var index = BattleIndex(battle);
            Assert.GreaterOrEqual(index, 0, battle);
            yield return Pick(index);
            yield return SetSpeedByTaps(_screen.Battle.SpeedOptions.Max());

            var inputs = new List<Input>();
            yield return PlayByTaps(inputs, skipEveryPart: false);
            AssertScreenShowsTheEnd();
            Assert.That(inputs.Any(input => input.Kind == "basic"), "직접 낸 행동이 있다");
            Assert.That(inputs.Any(input => input.Kind == "auto" && input.Value == 1), "중간에 자동전투를 켰다");
            Assert.That(inputs.Any(input => input.Kind == "auto" && input.Value == 0), "다시 껐다");

            var rules = RulesOnly(index, inputs);
            Assert.AreEqual(BattleLogText.Write(rules), BattleLogText.Write(_screen.Battle.State), string.Join(" ", inputs));
        }

        [UnityTest]
        public IEnumerator SpeedAndSkip_DoNotChangeTheBattle()
        {
            var index = BattleIndex("skill-battle");
            yield return Pick(index);
            yield return SetSpeedByTaps(1);
            var slow = new List<Input>();
            yield return PlayByTaps(slow, skipEveryPart: false);
            var slowLog = BattleLogText.Write(_screen.Battle.State);
            AssertScreenShowsTheEnd();

            Tap(HudButton.Continue);
            yield return null;
            yield return Pick(index);
            Assert.IsNull(_screen.Result, "같은 판을 처음부터");
            Assert.LessOrEqual(_screen.Tracker.Current.Round, 1, "새 판의 처음이다");
            Assert.AreEqual(1, _screen.Speed, "배속은 다음 판에도 이어진다(01 규칙 7-4)");
            yield return SetSpeedByTaps(_screen.Battle.SpeedOptions.Max());
            var fast = new List<Input>();
            yield return PlayByTaps(fast, skipEveryPart: true);
            AssertScreenShowsTheEnd();

            Assert.AreEqual(string.Join(" ", slow), string.Join(" ", fast), "같은 순서로 누르면 같은 자리에서 같은 입력이 된다");
            Assert.AreEqual(slowLog, BattleLogText.Write(_screen.Battle.State));
        }

        [UnityTest]
        public IEnumerator TapsDuringPlaybackOrEnemyTurn_DoNotChooseAnything()
        {
            yield return Pick(BattleIndex("sample-battle"));
            for (var frame = 0; frame < 200 && !_screen.AwaitingInput; frame++) yield return null;
            Assert.IsTrue(_screen.AwaitingInput);
            var steps = _screen.Battle.Steps;
            Tap(HudButton.Attack);
            Assert.AreEqual(steps + 1, _screen.Battle.Steps);
            Assert.IsTrue(_screen.Playing, "낸 행동을 재생한다");

            var focus = _screen.Battle.State.Focus.UnitId;
            var other = _screen.Battle.State.Units.Last(unit => unit.Side == Side.Enemy && unit.IsAlive).UnitId;
            Assert.IsFalse(_screen.TapEnemy(other), "재생 중에는 마커를 옮기지 않는다");
            Assert.AreEqual(focus, _screen.Battle.State.Focus.UnitId);
            Assert.IsFalse(_screen.PressAttack(), "재생 중에는 공격을 받지 않는다");
            var enemy = _screen.Hud.Targets.First(target => target.UnitId == other);
            var position = _screen.director.Cursor.PositionMs;
            Tap(enemy.Rect);
            Assert.IsFalse(_screen.director.IsFinished, "적을 눌러도 건너뛰지 않는다(건너뛰기는 빈 전장)");
            Assert.AreEqual(position, _screen.director.Cursor.PositionMs);
            Tap(new RectInt(ScreenLayout.PlayerFeet.x - 1, ScreenLayout.PlayerFeet.y - 8, 2, 2));
            Assert.IsFalse(_screen.director.IsFinished, "플레이어 그림을 눌러도 건너뛰지 않는다");
            Assert.AreEqual(position, _screen.director.Cursor.PositionMs);
            Assert.AreEqual(steps + 1, _screen.Battle.Steps);
        }

        [UnityTest]
        public IEnumerator Defeat_ShowsTheDefeatWindowAndRetryStartsOver()
        {
            yield return Pick(AddLosingBattle());
            yield return SetSpeedByTaps(_screen.Battle.SpeedOptions.Max());
            Tap(HudButton.Auto);
            for (var frame = 0; frame < MaxFrames && _screen.Result == null; frame++)
            {
                if (_screen.Playing) Tap(new RectInt(88, 28, 4, 4));
                yield return null;
            }

            Assert.AreEqual(Result.Lose, _screen.Result?.Result);
            yield return null;
            Assert.IsTrue(Has(HudButton.Retry) && Has(HudButton.Exit), "패배 창에 다시와 나가기가 있다");
            Tap(HudButton.Retry);
            yield return null;
            Assert.IsNull(_screen.Result, "다시를 누르면 같은 판을 처음부터");
            Assert.LessOrEqual(_screen.Battle.Steps, 1, "새 판이다(자동전투라 한 프레임에 한 턴까지 나아갔을 수 있다)");
            for (var frame = 0; frame < MaxFrames && _screen.Result == null; frame++)
            {
                if (_screen.Playing) Tap(new RectInt(88, 28, 4, 4));
                yield return null;
            }

            Assert.AreEqual(Result.Lose, _screen.Result?.Result, "자동전투가 이어져 같은 판이 다시 끝난다");
            yield return null;
            Tap(HudButton.Exit);
            yield return null;
            Assert.IsTrue(_screen.Picking, "나가기는 판 고르기로 간다");
        }

        /// <summary>플레이어 HP 를 낮춘 보스 판을 판 목록 끝에 더한다. 테스트에서만 쓰는 판이고, 데이터 폴더의 판은 그대로다.</summary>
        private int AddLosingBattle()
        {
            var boss = _screen.battles.First(battle => battle.name == "boss-battle").text;
            var weak = boss.Replace("\"hp\": 1000, \"atk\": 100", "\"hp\": 90, \"atk\": 10");
            Assert.AreNotEqual(boss, weak, "플레이어 스탯 줄을 찾았다");
            var losing = new TextAsset(weak) { name = "losing-boss-battle" };
            _screen.battles = _screen.battles.Append(losing).ToArray();
            return _screen.battles.Length - 1;
        }

        // ---------------------------------------------------------------- 해상도와 캡처

        private static readonly (string Name, int Width, int Height, int InsetTop, int InsetBottom)[] Devices =
        {
            ("1080x1920", 1080, 1920, 0, 0),
            ("720x1280", 720, 1280, 0, 0),
            ("1170x2532", 1170, 2532, 141, 102),
            ("1536x2048", 1536, 2048, 0, 0)
        };

        private static string CaptureDir
        {
            get
            {
                var dir = Environment.GetEnvironmentVariable("DUNGEONGO2_CAPTURE_DIR");
                return string.IsNullOrWhiteSpace(dir) ? null : dir;
            }
        }

        private Texture2D Render(int width, int height, int insetTop = 0, int insetBottom = 0)
        {
            _screen.FitTo(width, height, new Rect(0, insetBottom, width, height - insetTop - insetBottom));
            var camera = _screen.screenCamera;
            var target = new RenderTexture(width, height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB) { filterMode = FilterMode.Point };
            var image = new Texture2D(width, height, TextureFormat.RGBA32, false);
            var previous = RenderTexture.active;
            try
            {
                camera.targetTexture = target;
                camera.Render();
                RenderTexture.active = target;
                image.ReadPixels(new Rect(0, 0, width, height), 0, 0);
                image.Apply();
            }
            finally
            {
                camera.targetTexture = null;
                RenderTexture.active = previous;
                Object.Destroy(target);
            }

            return image;
        }

        private static void Save(Texture2D image, string name)
        {
            var dir = CaptureDir;
            if (dir == null) return;
            var path = Path.Combine(dir, name + ".png");
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllBytes(path, image.EncodeToPNG());
        }

        /// <summary>기기 해상도 화면의 캔버스 자리를 배율 칸마다 잘라, 칸 안이 한 색이고 원본 크기 화면과 같은지 본다.</summary>
        private static void AssertCrispCopyOfTheCanvas(Texture2D device, Texture2D canvas, ScreenFit fit, string name)
        {
            var zoom = fit.Zoom;
            var origin = fit.CanvasOrigin;
            var d = device.GetPixels32();
            var c = canvas.GetPixels32();
            var mismatches = 0;
            var first = "";
            for (var y = 0; y < ScreenLayout.Height; y++)
            {
                for (var x = 0; x < ScreenLayout.Width; x++)
                {
                    var expected = c[(ScreenLayout.Height - 1 - y) * ScreenLayout.Width + x];
                    for (var dy = 0; dy < zoom; dy++)
                    {
                        for (var dx = 0; dx < zoom; dx++)
                        {
                            var px = origin.x + x * zoom + dx;
                            var py = device.height - 1 - (origin.y + y * zoom + dy);
                            var actual = d[py * device.width + px];
                            if (actual.Equals(expected)) continue;
                            if (mismatches++ == 0) first = $"canvas ({x},{y}) device ({px},{origin.y + y * zoom + dy}) {actual} != {expected}";
                        }
                    }
                }
            }

            Assert.AreEqual(0, mismatches, $"{name} {fit}: 원본 화면과 다른 기기 픽셀. 첫 번째: {first}");
        }

        private static HashSet<Color32> _packPalette;

        /// <summary>타일셋 원본 시트와 아틀라스의 불투명 픽셀 색. 팩 전체가 66색이다.</summary>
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

        /// <summary>팩의 색 안인지. 팝업 뒤 막은 style.md 의 예외라 결과 창 장면은 보지 않는다.</summary>
        private static void AssertPalette(Texture2D canvas, string name)
        {
            var allowed = PackPalette();
            var outside = canvas.GetPixels32().Where(pixel => pixel.a != 255 || !allowed.Contains(pixel)).Distinct().Take(5).ToArray();
            CollectionAssert.IsEmpty(outside, name + ": 색상표 밖의 색");
        }

        private IEnumerator WaitForInput()
        {
            for (var frame = 0; frame < MaxFrames && !_screen.AwaitingInput && _screen.Result == null; frame++) yield return null;
            Assert.IsTrue(_screen.AwaitingInput, "내 입력을 기다린다");
        }

        [UnityTest]
        public IEnumerator EveryResolution_DrawsTheCanvasAtOneIntegerZoomInTheSafeArea()
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null) Assert.Ignore("그래픽 장치가 없어 화면을 그리지 않는다");
            yield return Pick(BattleIndex("skill-battle"));
            yield return WaitForInput();

            var canvas = Render(ScreenLayout.Width, ScreenLayout.Height);
            AssertPalette(canvas, "canvas");
            Save(canvas, "canvas/normal-5-enemies");
            foreach (var (name, width, height, top, bottom) in Devices)
            {
                var device = Render(width, height, top, bottom);
                AssertCrispCopyOfTheCanvas(device, canvas, _screen.Fit, name);
                Save(device, $"devices/{name}");
                Object.Destroy(device);
            }

            Object.Destroy(canvas);
        }

        [UnityTest]
        public IEnumerator Capture_EachState()
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null) Assert.Ignore("그래픽 장치가 없어 화면을 그리지 않는다");

            void Shot(string name, bool palette = true)
            {
                var canvas = Render(ScreenLayout.Width, ScreenLayout.Height);
                if (palette) AssertPalette(canvas, name);
                Save(canvas, "canvas/" + name);
                Object.Destroy(canvas);
                var device = Render(1080, 1920);
                Save(device, "1080x1920/" + name);
                Object.Destroy(device);
            }

            Shot("0-picker", palette: false);
            yield return Pick(BattleIndex("skill-battle"));
            yield return WaitForInput();
            Shot("1-normal");

            var live = _screen.Battle;
            var slots = live.State.Slots.InstanceIds;
            var broke = Enumerable.Range(0, slots.Count).FirstOrDefault(i => slots[i].HasValue && !live.CanUse(slots[i].Value));
            Assert.IsFalse(live.CanUse(slots[broke].Value), "처음 에너지로 못 쓰는 스킬이 있다");
            Tap(HudButton.Skill0 + broke);
            yield return null;
            Shot("2-no-energy");

            // 치명타와 쉴드 깨짐이 보이는 순간을 찾는다. 재생이 시작된 묶음에 그 동작이 있으면 조금 뒤에 찍는다.
            var wanted = new Dictionary<string, Func<PlaybackCueView, bool>>
            {
                ["4-crit"] = cue => cue.Crit,
                ["5-shield-break"] = cue => cue.ShieldBreak
            };
            var pending = new Queue<string>();
            void OnGroup(PlaybackGroup group)
            {
                foreach (var item in wanted.ToArray())
                {
                    if (group.Cues.Any(cue => item.Value(new PlaybackCueView(cue))))
                    {
                        pending.Enqueue(item.Key);
                        wanted.Remove(item.Key);
                    }
                }
            }

            Tap(HudButton.Auto);
            yield return null;
            Shot("3-auto");
            yield return SetSpeedByTaps(_screen.Battle.SpeedOptions.Max());
            for (var frame = 0; frame < MaxFrames && _screen.Result == null; frame++)
            {
                if (_screen.Playing) _screen.Skip();
                yield return null;
            }

            yield return null;
            Assert.AreEqual(Result.Win, _screen.Result.Result);
            Shot("6-victory", palette: false);

            // 치명타와 쉴드 깨짐은 쉴드가 있는 판에서 찾는다. 자동전투와 배속은 앞 판의 것을 잇는다.
            Tap(HudButton.Continue);
            yield return null;
            _screen.director.GroupStarted += OnGroup;
            yield return Pick(BattleIndex("damage-battle"));
            Assert.IsTrue(_screen.Battle.State.AutoBattle, "자동전투가 다음 판에도 이어진다");
            yield return SetSpeedByTaps(1);
            for (var frame = 0; frame < MaxFrames && _screen.Result == null && (wanted.Count > 0 || pending.Count > 0); frame++)
            {
                if (pending.Count > 0)
                {
                    Time.captureDeltaTime = 1f / 30;
                    for (var i = 0; i < 6; i++) yield return null;
                    Shot(pending.Dequeue(), palette: false);
                    Time.captureDeltaTime = 0.05f;
                }

                yield return null;
            }

            _screen.director.GroupStarted -= OnGroup;
            CollectionAssert.IsEmpty(wanted.Keys, "찾지 못한 장면");
            for (var frame = 0; frame < MaxFrames && _screen.Result == null; frame++)
            {
                if (_screen.Playing) _screen.Skip();
                yield return null;
            }

            yield return null;
            Tap(HudButton.Continue);
            yield return null;
            yield return Pick(AddLosingBattle());
            for (var frame = 0; frame < MaxFrames && _screen.Result == null; frame++)
            {
                if (_screen.Playing) _screen.Skip();
                yield return null;
            }

            yield return null;
            Assert.AreEqual(Result.Lose, _screen.Result.Result);
            Shot("7-defeat", palette: false);
        }

        /// <summary>
        /// 밖에서 만든 판(런이 준비한 판 등)을 넘겨 시작한다. 판 고르기를 거치지 않고, 끝나면 Ended 가 알리며 플레이어의 남은 HP 를 읽을 수 있다.
        /// 다시 하기는 같은 판을 처음부터 하고, 계속을 누르면 판 고르기 대신 Closed 가 알린다.
        /// </summary>
        [UnityTest]
        public IEnumerator StartBattleWithASetupMaker_EndsThroughEventsWithoutThePicker()
        {
            var reader = new BattleDataReader(_screen.skills.bytes, _screen.statuses.bytes, _screen.battleConfig.bytes);
            var bytes = _screen.battles[BattleIndex("pet-boss-battle")].bytes;
            var made = 0;
            BattleSetup MakeSetup()
            {
                made++;
                var setup = reader.Battle(bytes, 918273);
                setup.Player.StartHp = 700;
                return setup;
            }

            ResultView ended = null;
            ResultView closed = null;
            var closedCount = 0;
            _screen.Ended += view => ended = view;
            _screen.Closed += view =>
            {
                closed = view;
                closedCount++;
            };

            _screen.StartBattle(MakeSetup);
            yield return null;
            Assert.IsFalse(_screen.Picking);
            Assert.AreEqual(700, _screen.Battle.State.Units[0].CurrentHp, "넘긴 판의 시작 HP 로 시작한다");
            Assert.AreEqual(3, _screen.director.CompanionViews.Count(), "넘긴 판의 펫이 선다");

            Tap(HudButton.Auto);
            yield return SetSpeedByTaps(_screen.Battle.SpeedOptions.Max());
            for (var frame = 0; frame < MaxFrames && _screen.Result == null; frame++)
            {
                if (_screen.Playing) _screen.Skip();
                yield return null;
            }

            yield return null;
            Assert.IsNotNull(ended, "Ended 가 알렸다");
            Assert.AreEqual(Result.Win, ended.Result);
            var first = BattleLogText.Write(_screen.Battle.State);
            Assert.Greater(_screen.Battle.State.Units[0].CurrentHp, 0, "남은 HP 를 읽는다");

            _screen.Retry();
            yield return null;
            Assert.AreEqual(2, made, "다시 하기는 판을 새로 만든다");
            Assert.IsNull(_screen.Result, "다시 하기는 같은 판을 처음부터");
            Assert.AreEqual(700, _screen.Battle.State.Units[0].CurrentHp);
            for (var frame = 0; frame < MaxFrames && _screen.Result == null; frame++)
            {
                if (_screen.Playing) _screen.Skip();
                yield return null;
            }

            yield return null;
            Assert.AreEqual(first, BattleLogText.Write(_screen.Battle.State), "같은 판이라 같은 결과다");
            Tap(HudButton.Continue);
            yield return null;
            Tap(HudButton.Continue);
            yield return null;
            Assert.IsNotNull(closed, "계속을 누르면 Closed 가 알린다");
            Assert.AreEqual(1, closedCount, "Closed 는 판마다 한 번이다");

            // 거절되는 판으로 새로 시작하면 화면은 앞 판 그대로다. 같은 결과를 다시 알리지 않고, 다시 하기는 앞 판의 만들기를 쓴다.
            Assert.Catch<ArgumentException>(() => _screen.StartBattle(() =>
            {
                var bad = reader.Battle(bytes, 918273);
                bad.Companions[0].Slot = 7;
                return bad;
            }));
            // 규칙은 받지만 화면에 자리가 없는 판(보스 둘)도 같다.
            var noRoom = Assert.Catch<ArgumentException>(() => _screen.StartBattle(() =>
            {
                var twoBosses = reader.Battle(bytes, 918273);
                foreach (var enemy in twoBosses.Enemies.Where(enemy => enemy.UnitType != UnitType.Boss))
                {
                    enemy.UnitType = UnitType.Boss;
                    enemy.InitialEnergy = 0;
                }

                return twoBosses;
            }));
            StringAssert.Contains("화면에 자리가 없다", noRoom.Message);
            Assert.AreSame(closed, _screen.Result);
            Tap(HudButton.Continue);
            yield return null;
            Assert.AreEqual(1, closedCount, "거절된 판은 앞 판의 알림 상태를 바꾸지 않는다");
            _screen.Retry();
            yield return null;
            Assert.AreEqual(3, made, "다시 하기는 앞 판의 만들기를 쓴다");
            Assert.IsFalse(_screen.Picking, "밖에서 시작한 판은 판 고르기를 열지 않는다");
        }

        /// <summary>
        /// 펫 셋이 플레이어 왼쪽 칸 자리에 서고, 타겟이 되지 않으며, 패시브 칸이 다음 발동까지 남은 라운드를 보이고,
        /// 배틀 스킬이 그 펫 자리에서 돌진해 나간다. 그래픽 장치가 있으면 처음과 돌진 순간을 찍는다.
        /// </summary>
        [UnityTest]
        public IEnumerator Pets_StandBesideThePlayerCountDownAndLungeFromTheirSpot([Values("pet-five-battle", "pet-boss-battle")] string battle)
        {
            var draws = SystemInfo.graphicsDeviceType != GraphicsDeviceType.Null;
            void Shot(string name)
            {
                if (!draws) return;
                var canvas = Render(ScreenLayout.Width, ScreenLayout.Height);
                AssertPalette(canvas, name);
                Save(canvas, "pets/" + name);
                Object.Destroy(canvas);
            }

            var index = BattleIndex(battle);
            Assert.GreaterOrEqual(index, 0, battle);
            yield return Pick(index);
            yield return WaitForInput();

            var pets = _screen.director.CompanionViews.ToArray();
            Assert.AreEqual(3, pets.Length, "펫 셋이 선다");
            var companions = _screen.Battle.State.Companions.OrderBy(companion => companion.CompanionId).ToArray();
            for (var i = 0; i < pets.Length; i++)
            {
                Assert.AreEqual(ScreenLayout.ToWorldPx(ScreenLayout.PetFeet(companions[i].Slot)), pets[i].Home, $"칸 {companions[i].Slot} 의 자리");
                Assert.IsTrue(pets[i].Visible);
                Assert.IsNotNull(pets[i].CurrentSprite);
            }

            Assert.AreEqual(3, pets.Select(pet => pet.CurrentSprite.texture).Distinct().Count(), "펫마다 그림이 다르다");
            Assert.IsFalse(_screen.Hud.Targets.Any(target => target.UnitId.HasValue && target.UnitId.Value < 0), "펫은 누를 수 있는 대상이 아니다");

            var expected = new Dictionary<string, int> { ["pet_freya_battle"] = 2, ["pet_moss_battle"] = 3, ["pet_pebble_battle"] = 3 };
            var petPassives = _screen.LastScene.Passives.Where(passive => passive.FromPet).ToArray();
            Assert.AreEqual(3, petPassives.Length);
            foreach (var passive in petPassives)
            {
                Assert.IsNotNull(passive.PetSprite, passive.SkillId);
                Assert.AreEqual(expected[passive.SkillId], passive.RoundsLeft, passive.SkillId + " 의 남은 라운드");
            }

            Shot(battle + "-start");

            var lunged = new HashSet<int>();
            var pending = false;
            void OnGroup(PlaybackGroup group)
            {
                foreach (var cue in group.Cues.Where(cue => cue.Kind == CueKind.Lunge && cue.CompanionId.HasValue))
                {
                    if (lunged.Add(cue.CompanionId.Value)) pending = true;
                }
            }

            _screen.director.GroupStarted += OnGroup;
            Tap(HudButton.Auto);
            yield return null;
            yield return SetSpeedByTaps(1);
            var moved = new HashSet<int>();
            var shot = false;
            for (var frame = 0; frame < MaxFrames && _screen.Result == null && moved.Count < 3; frame++)
            {
                if (pending)
                {
                    pending = false;
                    Time.captureDeltaTime = 1f / 30;
                    for (var i = 0; i < 8; i++)
                    {
                        yield return null;
                        var away = false;
                        for (var p = 0; p < pets.Length; p++)
                        {
                            if ((Vector2)pets[p].transform.localPosition == (Vector2)DungeonGO2.Battle.View.PixelSnap.ToWorld(pets[p].Home)) continue;
                            moved.Add(p);
                            away = true;
                        }

                        if (away && !shot)
                        {
                            Shot(battle + "-lunge");
                            shot = true;
                        }
                    }

                    Time.captureDeltaTime = 0.05f;
                }

                yield return null;
            }

            _screen.director.GroupStarted -= OnGroup;
            Assert.AreEqual(3, lunged.Count, "펫 셋이 모두 배틀 스킬을 썼다");
            Assert.AreEqual(3, moved.Count, "펫 셋이 모두 제자리에서 움직였다");
            for (var frame = 0; frame < MaxFrames && _screen.Result == null; frame++)
            {
                if (_screen.Playing) _screen.Skip();
                yield return null;
            }

            yield return null;
            Assert.AreEqual(Result.Win, _screen.Result.Result);
        }

        /// <summary>
        /// 버튼으로 한 판을 하는 모습을 30fps 프레임으로 남긴다. DUNGEONGO2_CAPTURE_FRAMES 가 있을 때만 돈다.
        /// 누른 자리는 frames/taps.txt 에 "프레임 x y" 로 적는다(영상에서 누른 곳을 표시하는 데 쓴다).
        /// </summary>
        [UnityTest]
        public IEnumerator Record_ManualPlayFrames()
        {
            if (CaptureDir == null || Environment.GetEnvironmentVariable("DUNGEONGO2_CAPTURE_FRAMES") == null) Assert.Ignore("프레임 기록을 켜지 않았다");
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null) Assert.Ignore("그래픽 장치가 없어 화면을 그리지 않는다");
            Time.captureDeltaTime = 1f / 30;
            _taps = new List<(int, Vector2Int)>();
            _frame = 0;

            void Frame()
            {
                var canvas = Render(ScreenLayout.Width, ScreenLayout.Height);
                Save(canvas, $"frames/frame_{_frame++:D5}");
                Object.Destroy(canvas);
            }

            for (var i = 0; i < 20; i++)
            {
                Frame();
                yield return null;
            }

            yield return Pick(BattleIndex("sample-battle"));
            var inputs = new List<Input>();
            yield return PlayByTaps(inputs, skipEveryPart: false, onFrame: Frame);
            for (var i = 0; i < 60; i++)
            {
                Frame();
                yield return null;
            }

            File.WriteAllLines(Path.Combine(CaptureDir, "frames", "taps.txt"), _taps.Select(tap => $"{tap.Frame} {tap.At.x} {tap.At.y}"));
            Assert.Greater(_taps.Count, 3);
        }

        /// <summary>동작 하나가 치명타 피격인지, 쉴드 깨짐인지.</summary>
        private readonly struct PlaybackCueView
        {
            public PlaybackCueView(PlaybackCue cue)
            {
                Crit = cue.Kind == CueKind.Hit && cue.IsCrit && cue.HpDamage > 0;
                ShieldBreak = cue.Kind == CueKind.ShieldBreak;
            }

            public bool Crit { get; }
            public bool ShieldBreak { get; }
        }
    }
}
