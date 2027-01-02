using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using DungeonGO2.Adventure;
using DungeonGO2.AdventureScreen;
using DungeonGO2.Battle.View.Screen;
using DungeonGO2.CardScreen;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace DungeonGO2.Tests.PlayMode.AdventureScreen
{
    /// <summary>
    /// 게임의 첫 씬(AdventureGame)을 그대로 읽어, 사람이 하는 순서대로 모험 하나를 시작 화면부터 결과까지 한다. 판은 전투 화면에서 자동전투·3배속으로 한다.
    /// 방 종류마다 처음 본 화면의 누를 자리가 기기 크기마다 보이는 캔버스 안에 있는지 보고,
    /// DUNGEONGO2_CAPTURE_DIR 이 있으면 그 화면을 1080x1920 PNG 로 남긴다. 몬스터는 시험용 데이터(모두 약함)다.
    /// </summary>
    public sealed class AdventureGameScenePlayTests
    {
        private const string SceneName = "AdventureGame";
        private const int MaxFrames = 60000;
        private const int Seed = 918273;

        private Scene _previousScene;
        private Scene _scene;
        private AdventureGame _game;
        private DungeonGO2.AdventureScreen.AdventureScreen _screen;
        private DungeonGO2.Battle.View.Screen.BattleScreen _battle;
        private MemoryStorage _storage;
        private float _clock;
        private float _captureDeltaTime;
        private readonly HashSet<RoomKind> _seen = new HashSet<RoomKind>();
        private readonly List<string> _captured = new List<string>();

        private static readonly (string Name, int Width, int Height, int InsetTop, int InsetBottom)[] Devices =
        {
            ("1080x1920", 1080, 1920, 0, 0),
            ("540x960", 540, 960, 0, 0),
            ("1170x2532", 1170, 2532, 141, 102)
        };

        private static string CaptureDir
        {
            get
            {
                var dir = Environment.GetEnvironmentVariable("DUNGEONGO2_CAPTURE_DIR");
                return string.IsNullOrWhiteSpace(dir) ? null : dir;
            }
        }

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            _storage = new MemoryStorage();
            _clock = 0;
            _seen.Clear();
            _captured.Clear();
            _previousScene = SceneManager.GetActiveScene();
            var before = SceneManager.sceneCount;
            SceneManager.sceneLoaded += Configure;
            try
            {
                yield return SceneManager.LoadSceneAsync(SceneName, LoadSceneMode.Additive);
            }
            finally
            {
                SceneManager.sceneLoaded -= Configure;
            }

            _scene = SceneManager.GetSceneAt(before);
            Assert.AreEqual(SceneName, _scene.name);
            SceneManager.SetActiveScene(_scene);
            _battle = _scene.GetRootGameObjects().Select(root => root.GetComponentInChildren<DungeonGO2.Battle.View.Screen.BattleScreen>(true)).First(found => found != null);
            _captureDeltaTime = Time.captureDeltaTime;
            Time.captureDeltaTime = 0.05f;
            yield return null;
            Assert.IsNotNull(_game, "씬에 게임이 있다");
            Assert.IsTrue(_game.ShowingStart, "켜면 시작 화면이다");
        }

        /// <summary>씬을 읽은 직후, 게임이 시작하기 전에 저장소·시드·시험용 몬스터·시계를 넣는다.</summary>
        private void Configure(Scene scene, LoadSceneMode mode)
        {
            if (scene.name != SceneName) return;
            _game = scene.GetRootGameObjects().Select(root => root.GetComponentInChildren<AdventureGame>(true)).First(found => found != null);
            _screen = _game.screen;
            _game.Storage = _storage;
            _game.NewSeed = () => Seed;
            _game.EditFiles = files => AdventureGameKit.TestMonsters(files, strongBoss: false);
            _screen.Clock = () => _clock;
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            Time.captureDeltaTime = _captureDeltaTime;
            if (_previousScene.IsValid() && _previousScene.isLoaded) SceneManager.SetActiveScene(_previousScene);
            if (_scene.IsValid() && _scene.isLoaded) yield return SceneManager.UnloadSceneAsync(_scene);
        }

        // ---------------------------------------------------------------- 누르기

        private static Vector2Int Center(RectInt rect) => new Vector2Int(rect.x + rect.width / 2, rect.y + rect.height / 2);

        private AdventureTarget Target(AdventureButton button, int index = -1)
        {
            var found = _screen.Painter.Targets.Where(target => target.Button == button && (index < 0 || target.Index == index)).ToArray();
            Assert.IsNotEmpty(found, $"{button} {index} 자리가 그려져 있지 않다 ({_screen.View?.GetType().Name})");
            return found[0];
        }

        private void Tap(AdventureButton button, int index = -1) => _screen.Tap(Center(Target(button, index).Rect));

        private IEnumerator Frames(float seconds = 0f, int frames = 2)
        {
            _clock += seconds;
            for (var i = 0; i < frames; i++) yield return null;
        }

        private IEnumerator PastBlock() => Frames(_screen.timings.InputBlockSeconds + 0.01f);

        private bool TapHud(HudButton button)
        {
            var found = _battle.Hud.Targets.Where(target => target.Button == button && target.UnitId == null).ToArray();
            if (found.Length == 0) return false;
            var at = Center(found[0].Rect);
            _battle.PointerDown(at);
            _battle.PointerUp(at);
            return true;
        }

        // ---------------------------------------------------------------- 캡처

        private Texture2D Render(int width, int height, int insetTop, int insetBottom)
        {
            var safe = new Rect(0, insetBottom, width, height - insetTop - insetBottom);
            _battle.FitTo(width, height, safe);
            _screen.FitTo(width, height, safe);
            var camera = _battle.screenCamera;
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

        /// <summary>그 상태를 처음 볼 때 한 번: 기기 크기마다 누를 자리가 보이는 캔버스 안에 있는지 보고, 1080x1920 으로 찍는다.</summary>
        private void Capture(string state)
        {
            if (_captured.Contains(state)) return;
            _captured.Add(state);
            foreach (var device in Devices)
            {
                var image = Render(device.Width, device.Height, device.InsetTop, device.InsetBottom);
                var visible = _screen.Fit.VisibleCanvas;
                foreach (var rect in VisibleTargets())
                {
                    Assert.IsTrue(rect.xMin >= visible.xMin && rect.yMin >= visible.yMin && rect.xMax <= visible.xMax && rect.yMax <= visible.yMax,
                        $"{state} {device.Name}: 누를 자리 {rect} 가 보이는 캔버스 {visible} 밖이다");
                }

                if (CaptureDir != null && device.Name == "1080x1920")
                {
                    Directory.CreateDirectory(CaptureDir);
                    File.WriteAllBytes(Path.Combine(CaptureDir, $"walk_{_captured.Count:00}_{state}.png"), image.EncodeToPNG());
                }

                Object.Destroy(image);
            }
        }

        private IEnumerable<RectInt> VisibleTargets()
        {
            if (_game.Flow != null) return _game.CardPainter.Targets.Select(target => target.Rect);
            if (_game.InBattle) return _battle.Hud.Targets.Where(target => target.UnitId == null).Select(target => target.Rect);
            return _screen.Painter.Targets.Select(target => target.Rect);
        }

        // ---------------------------------------------------------------- 한 모험

        private int PickDoor(CrossroadView view)
        {
            var order = new[] { DoorKind.Event, DoorKind.Treasure, DoorKind.Rest, DoorKind.Elite, DoorKind.Battle, DoorKind.Boss };
            var kinds = view.Doors.Select(door => door.Kind).ToList();
            foreach (var kind in order)
            {
                var i = kinds.IndexOf(kind);
                if (i >= 0 && !_seen.Contains((RoomKind)Enum.Parse(typeof(RoomKind), kind.ToString()))) return i;
            }

            return 0;
        }

        private IEnumerator Battle()
        {
            var kind = _game.Adventure.Room.Kind;
            _seen.Add(kind);
            var room = _game.Adventure.Rooms.Count;
            var captured = false;
            for (var frame = 0; frame < MaxFrames && _game.InBattle && _game.Adventure.Rooms.Count == room; frame++)
            {
                _clock += 0.05f;
                yield return null;
                if (_battle.Battle == null) continue;
                if (!_battle.AutoBattleSetting && TapHud(HudButton.Auto)) continue;
                if (_battle.Speed < 3 && TapHud(HudButton.Speed)) continue;
                if (!captured && _battle.Result == null && frame > 3)
                {
                    Capture(kind == RoomKind.Boss ? "boss_battle" : kind == RoomKind.Elite ? "elite_battle" : "battle");
                    captured = true;
                }

                if (_battle.Result != null) TapHud(HudButton.Continue);
            }

            Assert.IsFalse(_game.InBattle && _game.Adventure.Rooms.Count == room, "판이 끝났다");
        }

        private IEnumerator Cards()
        {
            var flow = _game.Flow;
            for (var i = 0; i < 400 && !flow.InputOpen; i++)
            {
                _clock += 0.05f;
                yield return null;
            }

            Capture(flow.Elite ? "cards_elite" : "cards");
            var card = _game.CardPainter.Targets.First(target => target.Button == CardButton.Card && target.Index == 0);
            _game.CardTap(Center(card.Rect));
            yield return null;
            if (flow.Stage == CardStage.Replace)
            {
                yield return null;
                Capture("replace");
                var slot = _game.CardPainter.Targets.Where(target => target.Button == CardButton.Slot).Select(target => target.Index).First(flow.Run.CanReplace);
                _game.CardTap(Center(_game.CardPainter.Targets.First(target => target.Button == CardButton.Slot && target.Index == slot).Rect));
                yield return null;
                _game.CardTap(Center(_game.CardPainter.Targets.First(target => target.Button == CardButton.Replace).Rect));
            }

            for (var i = 0; i < 400 && _game.Flow == flow; i++)
            {
                _clock += 0.05f;
                yield return null;
            }
        }

        [UnityTest]
        public IEnumerator Plays_one_adventure_in_the_scene_like_a_person()
        {
            yield return PastBlock();
            Capture("start");
            Tap(AdventureButton.NewRun);
            yield return Frames(1f, 3);
            for (var step = 0; step < 400; step++)
            {
                if (_game.InBattle)
                {
                    yield return Battle();
                    continue;
                }

                if (_game.Flow != null)
                {
                    yield return Cards();
                    continue;
                }

                yield return PastBlock();
                var a = _game.Adventure;
                switch (_screen.View)
                {
                    case CrossroadView cross:
                        Capture("crossroad");
                        var door = PickDoor(cross);
                        _seen.Add((RoomKind)Enum.Parse(typeof(RoomKind), cross.Doors[door].Kind.ToString()));
                        Tap(AdventureButton.Door, door);
                        break;
                    case EventView ev when ev.Result != null:
                        Capture("event_result");
                        Tap(AdventureButton.Continue);
                        break;
                    case EventView ev:
                        Capture("event");
                        Tap(AdventureButton.Option, Enumerable.Range(0, ev.Options.Count).First(i => ev.Options[i].Enabled));
                        break;
                    case CampView camp when camp.IsRest:
                        Capture("rest");
                        if (camp.Second.Enabled)
                        {
                            Tap(AdventureButton.Second);
                            yield return PastBlock();
                            Capture("train");
                            Tap(AdventureButton.TrainRow, Target(AdventureButton.TrainRow).Index);
                        }
                        else Tap(AdventureButton.First);

                        break;
                    case CampView _:
                        Capture("treasure");
                        Tap(AdventureButton.First);
                        break;
                    case RelicPickView _:
                        Capture("relic");
                        Tap(AdventureButton.RelicCard, 0);
                        break;
                    case AdventureResultView result:
                        Capture("result");
                        Assert.IsTrue(result.Won, AdventureGameKit.Describe(a));
                        Assert.AreEqual(15, result.RoomsGone);
                        Tap(AdventureButton.Home);
                        yield return Frames(1f, 3);
                        Assert.IsTrue(_game.ShowingStart, "결과를 닫으면 시작 화면이다");
                        Assert.IsNull(_game.Saved.Run, "모험을 비운다");
                        CollectionAssert.IsSupersetOf(_captured, new[] { "start", "battle", "cards", "crossroad", "elite_battle", "relic", "boss_battle", "result" });
                        Debug.Log("captured: " + string.Join(", ", _captured));
                        yield break;
                }

                yield return Frames(1f, 3);
            }

            Assert.Fail("모험이 끝나지 않았다");
        }
    }
}
