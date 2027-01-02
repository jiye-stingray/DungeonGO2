using System;
using System.Collections;
using System.IO;
using System.Linq;
using DungeonGO2.AdventureScreen;
using DungeonGO2.Battle.View.Screen;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;
using Screen = DungeonGO2.Battle.View.Screen.BattleScreen;
#if UNITY_EDITOR
using UnityEditor;
#endif

namespace DungeonGO2.Tests.PlayMode.AdventureScreen
{
    /// <summary>
    /// 전투 화면의 유물 줄(위 막대 아래 벽 위 한 줄). 얻은 순서로 칸을 놓고, 누르면 설명 창이 열리며, 그 유물의 패시브가 발동하면 칸이 반짝인다.
    /// 유물 칸을 누르는 것은 행동이 아니고, 창이 열린 동안의 탭은 창을 닫기만 한다.
    /// </summary>
    public sealed class BattleRelicStripPlayTests
    {
        private const string Scene = "BattleScreen";
        private const int MaxFrames = 20000;

        private Screen _screen;
        private Scene _previousScene;
        private Scene _scene;
        private float _captureDeltaTime;
        private AdventureSamples _samples;

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            _previousScene = SceneManager.GetActiveScene();
            var before = SceneManager.sceneCount;
            yield return SceneManager.LoadSceneAsync(Scene, LoadSceneMode.Additive);
            _scene = SceneManager.GetSceneAt(before);
            SceneManager.SetActiveScene(_scene);
            yield return null;
            _screen = _scene.GetRootGameObjects().Select(root => root.GetComponentInChildren<Screen>(true)).FirstOrDefault(found => found != null);
            Assert.IsNotNull(_screen, "씬에 전투 화면이 있다");
            _captureDeltaTime = Time.captureDeltaTime;
            Time.captureDeltaTime = 0.05f;
#if UNITY_EDITOR
            _samples = new AdventureSamples(AssetDatabase.LoadAssetAtPath<AdventureScreenArt>("Assets/Data/AdventureScreen/AdventureScreenArt.asset"));
#endif
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            Time.captureDeltaTime = _captureDeltaTime;
            if (_previousScene.IsValid() && _previousScene.isLoaded) SceneManager.SetActiveScene(_previousScene);
            if (_scene.IsValid() && _scene.isLoaded) yield return SceneManager.UnloadSceneAsync(_scene);
        }

        private IEnumerator Pick(string battle)
        {
            var index = Array.FindIndex(_screen.battles, asset => asset.name == battle);
            yield return null;
            Tap(_screen.Hud.Targets.First(target => target.Button == HudButton.Pick && target.Index == index).Rect);
            yield return null;
            for (var frame = 0; frame < MaxFrames && !_screen.AwaitingInput; frame++) yield return null;
            Assert.IsTrue(_screen.AwaitingInput, "내 입력을 기다린다");
        }

        private void Tap(RectInt rect)
        {
            var at = new Vector2Int(rect.x + rect.width / 2, rect.y + rect.height / 2);
            _screen.PointerDown(at);
            _screen.PointerUp(at);
        }

        private HudTarget Target(HudButton button, int index = 0) =>
            _screen.Hud.Targets.First(target => target.Button == button && target.UnitId == null && (button != HudButton.Relic || target.Index == index));

        private void Shot(string name)
        {
            var dir = Environment.GetEnvironmentVariable("DUNGEONGO2_CAPTURE_DIR");
            foreach (var (device, width, height) in new[] { ("canvas", 180, 320), ("1080x1920", 1080, 1920), ("540x960", 540, 960) })
            {
                _screen.FitTo(width, height, new Rect(0, 0, width, height));
                if (string.IsNullOrWhiteSpace(dir)) continue;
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
                    var path = Path.Combine(dir, "adventure", device, name + ".png");
                    Directory.CreateDirectory(Path.GetDirectoryName(path));
                    File.WriteAllBytes(path, image.EncodeToPNG());
                }
                finally
                {
                    camera.targetTexture = null;
                    RenderTexture.active = previous;
                    Object.Destroy(target);
                    Object.Destroy(image);
                }
            }
        }

        [UnityTest]
        public IEnumerator Strip_ShowsRelicsInOrderAndTheTooltipClosesWithoutActing()
        {
            _screen.SetRelics(_samples.BattleRelics(6));
            yield return Pick("skill-battle");
            var scene = _screen.LastScene;
            Assert.AreEqual(6, scene.Relics.Count);
            for (var i = 0; i < 6; i++)
            {
                var rect = Target(HudButton.Relic, i).Rect;
                Assert.AreEqual(2 + 19 * i, rect.x, "칸은 x = 2 + 19·i");
                Assert.AreEqual(26, rect.y);
            }

            if (SystemInfo.graphicsDeviceType != GraphicsDeviceType.Null) Shot("battle_strip");

            var steps = _screen.Battle.Steps;
            Tap(Target(HudButton.Relic, 2).Rect);
            yield return null;
            Assert.AreEqual(2, _screen.OpenRelic, "유물 칸을 누르면 설명 창이 열린다");
            Assert.IsTrue(_screen.AwaitingInput, "유물 칸을 누르는 것은 행동이 아니다");
            Assert.AreEqual(steps, _screen.Battle.Steps);
            if (SystemInfo.graphicsDeviceType != GraphicsDeviceType.Null) Shot("battle_open");

            var auto = _screen.AutoBattle;
            var speed = _screen.Speed;
            foreach (var key in new[] { Key.Q, Key.Digit1, Key.A, Key.Space, Key.S })
            {
                if (_screen.OpenRelic != 2) Tap(Target(HudButton.Relic, 2).Rect);
                yield return null;
                Assert.AreEqual(2, _screen.OpenRelic);
                _screen.PressKey(key);
                yield return null;
                Assert.AreEqual(-1, _screen.OpenRelic, $"창이 열린 동안의 {key} 키는 창을 닫는다");
                Assert.AreEqual(steps, _screen.Battle.Steps, $"창을 닫는 {key} 키는 행동을 내지 않는다");
                Assert.AreEqual(auto, _screen.AutoBattle, $"창을 닫는 {key} 키는 자동전투를 바꾸지 않는다");
                Assert.AreEqual(speed, _screen.Speed, $"창을 닫는 {key} 키는 배속을 바꾸지 않는다");
                Assert.IsTrue(_screen.AwaitingInput);
            }

            Tap(Target(HudButton.Relic, 2).Rect);
            yield return null;
            _screen.PressKeys(new[] { Key.Space, Key.Q, Key.Digit1 });
            yield return null;
            Assert.AreEqual(-1, _screen.OpenRelic, "한 프레임에 여러 키를 눌러도 창만 닫는다");
            Assert.AreEqual(steps, _screen.Battle.Steps, "창을 닫은 프레임의 다른 키는 행동을 내지 않는다");
            Assert.AreEqual(speed, _screen.Speed, "창을 닫은 프레임의 다른 키는 배속을 바꾸지 않는다");

            Tap(Target(HudButton.Relic, 2).Rect);
            yield return null;
            var attack = Target(HudButton.Attack).Rect;
            var center = new Vector2Int(attack.x + attack.width / 2, attack.y + attack.height / 2);
            _screen.PointerDown(center);
            _screen.PressKey(Key.Space);
            _screen.PointerUp(center);
            yield return null;
            Assert.AreEqual(-1, _screen.OpenRelic);
            Assert.AreEqual(steps, _screen.Battle.Steps, "창이 열린 때 누른 버튼은 창이 그 사이 닫혀도 떼어서 누르지 않는다");
            Assert.AreEqual(speed, _screen.Speed);

            Tap(Target(HudButton.Relic, 2).Rect);
            yield return null;
            _screen.InputFrame(new[] { Key.Space }, center, null);
            _screen.InputFrame(new Key[0], null, center);
            yield return null;
            Assert.AreEqual(-1, _screen.OpenRelic);
            Assert.AreEqual(steps, _screen.Battle.Steps, "창을 닫는 키와 같은 프레임에 누른 버튼은 떼어도 누르지 않는다");
            Assert.AreEqual(speed, _screen.Speed);

            Tap(Target(HudButton.Relic, 2).Rect);
            yield return null;
            var cell = Target(HudButton.Relic, 2).Rect;
            var cellCenter = new Vector2Int(cell.x + cell.width / 2, cell.y + cell.height / 2);
            _screen.InputFrame(new Key[0], cellCenter, null);
            _screen.InputFrame(new[] { Key.Space }, null, null);
            _screen.InputFrame(new Key[0], null, cellCenter);
            yield return null;
            Assert.AreEqual(-1, _screen.OpenRelic, "열린 칸을 누른 채 키로 창을 닫고 떼면 창이 다시 열리지 않는다");
            Assert.AreEqual(speed, _screen.Speed);

            Tap(Target(HudButton.Relic, 2).Rect);
            yield return null;
            Tap(Target(HudButton.Attack).Rect);
            yield return null;
            Assert.AreEqual(-1, _screen.OpenRelic, "창이 열린 동안의 탭은 창을 닫는다");
            Assert.AreEqual(steps, _screen.Battle.Steps, "창을 닫는 탭은 일반 공격을 내지 않는다");
            Assert.IsTrue(_screen.AwaitingInput);

            _screen.FlashRelic(1);
            yield return null;
            CollectionAssert.AreEqual(new[] { 1 }, _screen.LastScene.RelicLit.ToArray(), "발동한 칸이 반짝인다");
            if (SystemInfo.graphicsDeviceType != GraphicsDeviceType.Null) Shot("battle_flash");

            _screen.SetRelics(_samples.BattleRelics(2));
            yield return null;
            if (SystemInfo.graphicsDeviceType != GraphicsDeviceType.Null) Shot("battle_few");
            Assert.AreEqual(2, _screen.LastScene.Relics.Count);
        }

        /// <summary>
        /// 유물이 붙인 패시브가 전투에서 발동하면 그 유물 칸이 반짝이고, 그 패시브는 아래 판의 패시브 줄에 따로 놓지 않는다.
        /// 유물 패시브 대신 이 판의 반격(passive_counter)을 유물의 것으로 삼아 본다.
        /// </summary>
        [UnityTest]
        public IEnumerator RelicPassive_LightsItsCellWhenItTriggers()
        {
            var relic = _samples.Relic("thorn");
            relic.PassiveSkillIds = new[] { "passive_counter" };
            _screen.SetRelics(new[] { _samples.Relic("heart"), relic });
            yield return Pick("skill-battle");
            Assert.IsFalse(_screen.LastScene.Passives.Any(passive => passive.SkillId == "passive_counter"), "유물의 패시브는 아래 판 패시브 줄에 없다");

            _screen.ToggleAuto();
            var lit = false;
            for (var frame = 0; frame < MaxFrames && _screen.Result == null && !lit; frame++)
            {
                yield return null;
                lit = _screen.LastScene.RelicLit.Contains(1);
                Assert.IsFalse(_screen.LastScene.RelicLit.Contains(0), "발동하지 않은 유물은 반짝이지 않는다");
            }

            Assert.IsTrue(lit, "반격이 발동할 때 가시 갑옷 칸이 반짝였다");
        }
    }
}
