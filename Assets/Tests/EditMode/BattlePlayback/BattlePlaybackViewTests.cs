using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using DungeonGO2.Battle;
using DungeonGO2.Battle.Playback;
using DungeonGO2.Battle.View;
using NUnit.Framework;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using static DungeonGO2.Tests.EditMode.Battle.BattleTestKit;

namespace DungeonGO2.Tests.EditMode.BattlePlayback
{
    /// <summary>
    /// 데모 씬의 재생 화면을 시간을 직접 넣어 돌린다. 화면 캡처는 그래픽 장치가 있을 때만 하고,
    /// DUNGEONGO2_CAPTURE_DIR 이 있으면 그 폴더에 PNG 로 남긴다.
    /// </summary>
    public class BattlePlaybackViewTests
    {
        private const string ScenePath = "Assets/Scenes/BattlePlaybackDemo.unity";
        private const double Frame = 1.0 / 60;

        private BattlePlaybackDirector _director;
        private PlaybackScript _script;

        [SetUp]
        public void SetUp()
        {
            EditorSceneManager.OpenScene(ScenePath);
            _director = UnityEngine.Object.FindAnyObjectByType<BattlePlaybackDirector>();
            Assert.IsNotNull(_director, "데모 씬에 재생 감독이 있다");
            _director.tickOnUpdate = false;
            _script = BattleRecorder.Record(DamageBattle(), new TemporaryBattleRules());
            _director.Play(_script);
        }

        [TearDown]
        public void TearDown()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene);
        }

        private void AssertShowsTheEnd()
        {
            Assert.IsTrue(_director.IsFinished);
            foreach (var unit in _script.Final)
            {
                Assert.AreEqual(unit.IsAlive, _director.Views[unit.UnitId].Visible, "unit " + unit.UnitId);
                Assert.IsTrue(unit.SameState(_director.Cursor.Model.Units[unit.UnitId]), unit.ToString());
            }

            Assert.AreEqual(0, FloatingCount(), "숫자와 이펙트가 남지 않는다");
        }

        private int FloatingCount()
        {
            var stage = _director.transform.Find("Stage");
            return stage.Cast<Transform>().Count(child => child.name != "Floor" && child.GetComponent<UnitView>() == null);
        }

        private void TickTo(double positionMs)
        {
            while (_director.Cursor.PositionMs < positionMs && !_director.IsFinished)
            {
                _director.Tick(Math.Min(Frame, (positionMs - _director.Cursor.PositionMs) / 1000.0 / _director.Cursor.Speed));
            }
        }

        private int GroupWith(Func<PlaybackCue, bool> match) => _script.Groups.Select((group, i) => (group, i)).First(item => item.group.Cues.Any(match)).i;

        [Test]
        public void PlayToTheEnd_ShowsTheBattleResult()
        {
            Assert.IsTrue(_director.SetSpeed(3));
            var frames = 0;
            while (!_director.IsFinished && frames++ < 100000) _director.Tick(Frame);

            AssertShowsTheEnd();
            Assert.AreEqual(Result.Win, _script.Result);
        }

        [TestCase(0.0)]
        [TestCase(0.13)]
        [TestCase(0.5)]
        [TestCase(0.97)]
        public void Skip_ShowsTheBattleResult(double at)
        {
            TickTo(_director.Cursor.TotalMs * at);
            var finished = 0;
            _director.Finished += () => finished++;
            _director.Skip();

            AssertShowsTheEnd();
            Assert.AreEqual(1, finished);
            _director.Skip();
            _director.Tick(1);
            Assert.AreEqual(1, finished);
        }

        [Test]
        public void Everything_StaysOnThePixelGrid()
        {
            Assert.IsTrue(_director.SetSpeed(2));
            var checkedFrames = 0;
            while (!_director.IsFinished)
            {
                _director.Tick(Frame * 0.77);
                if (checkedFrames++ % 7 != 0) continue;

                foreach (var renderer in _director.GetComponentsInChildren<SpriteRenderer>())
                {
                    var p = renderer.transform.position * PixelSnap.PixelsPerUnit;
                    Assert.AreEqual(Mathf.Round(p.x), p.x, 1e-3, renderer.name);
                    Assert.AreEqual(Mathf.Round(p.y), p.y, 1e-3, renderer.name);
                    Assert.AreEqual(Vector3.one, renderer.transform.lossyScale, renderer.name);
                    Assert.AreEqual(Quaternion.identity, renderer.transform.rotation, renderer.name);
                }
            }
        }

        [Test]
        public void Hit_FlashesAndShowsTheDamage()
        {
            var group = GroupWith(cue => cue.Kind == CueKind.Hit && cue.HpDamage > 0 && !cue.IsCrit && cue.UnitId != 0);
            var hit = _script.Groups[group].Cues.First(cue => cue.Kind == CueKind.Hit);
            TickTo(_director.Cursor.StartMs(group) + 10);

            Assert.IsTrue(_director.Views[hit.UnitId.Value].Flashing);
            var number = _director.transform.Find("Stage/Number " + hit.HpDamage);
            Assert.IsNotNull(number, "피해 숫자가 뜬다");

            TickTo(_director.Cursor.StartMs(group) + _director.Cursor.DurationMs(group) + 1);
            Assert.IsFalse(_director.Views[hit.UnitId.Value].Flashing);
        }

        [Test]
        public void Lunge_MovesTowardTheTargetAndBack()
        {
            var group = GroupWith(cue => cue.Kind == CueKind.Lunge && cue.UnitId == 0);
            var view = _director.Views[0];
            var home = view.transform.localPosition;
            TickTo(_director.Cursor.StartMs(group) + _director.settings.lungeMs / 2.0);

            Assert.Greater(view.transform.localPosition.x, home.x, "플레이어는 오른쪽 적에게 돌진한다");
            TickTo(_director.Cursor.StartMs(group) + _director.Cursor.DurationMs(group) + 1);
            Assert.AreEqual(home, view.transform.localPosition);
        }

        [Test]
        public void Death_BlinksThenHides()
        {
            var group = GroupWith(cue => cue.Kind == CueKind.Death);
            var unitId = _script.Groups[group].Cues[0].UnitId.Value;
            var seen = new HashSet<bool>();
            var end = _director.Cursor.StartMs(group) + _director.Cursor.DurationMs(group);
            TickTo(_director.Cursor.StartMs(group));
            while (_director.Cursor.PositionMs < end) { _director.Tick(0.01); seen.Add(_director.Views[unitId].Visible); }

            CollectionAssert.AreEquivalent(new[] { true, false }, seen);
            Assert.IsFalse(_director.Views[unitId].Visible);
        }

        [Test]
        public void Crit_UsesTheBigNumbers()
        {
            var group = GroupWith(cue => cue.Kind == CueKind.Hit && cue.IsCrit && cue.HpDamage > 0);
            var hit = _script.Groups[group].Cues.First(cue => cue.IsCrit);
            TickTo(_director.Cursor.StartMs(group) + 10);

            var number = _director.transform.Find("Stage/Number " + hit.HpDamage);
            var first = number.GetComponentsInChildren<SpriteRenderer>()[0].sprite;
            CollectionAssert.Contains(_director.art.bigYellow, first);
        }

        [Test]
        public void Capture_KeyMomentsAndFrames()
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null) Assert.Ignore("그래픽 장치가 없어 화면을 그리지 않는다");
            var dir = Environment.GetEnvironmentVariable("DUNGEONGO2_CAPTURE_DIR");

            var camera = Camera.main;
            var target = new RenderTexture(180, 320, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB) { filterMode = FilterMode.Point };
            var image = new Texture2D(180, 320, TextureFormat.RGBA32, false);
            try
            {
                Texture2D Shot(string name)
                {
                    camera.targetTexture = target;
                    camera.Render();
                    camera.targetTexture = null;
                    var previous = RenderTexture.active;
                    RenderTexture.active = target;
                    image.ReadPixels(new Rect(0, 0, 180, 320), 0, 0);
                    image.Apply();
                    RenderTexture.active = previous;
                    if (dir != null)
                    {
                        var path = Path.Combine(dir, name + ".png");
                        Directory.CreateDirectory(Path.GetDirectoryName(path));
                        File.WriteAllBytes(path, image.EncodeToPNG());
                    }

                    return image;
                }

                var moments = new (string Name, int Group, double At)[]
                {
                    ("1-attack", GroupWith(cue => cue.Kind == CueKind.Lunge && cue.UnitId == 0), 0.45),
                    ("2-crit", GroupWith(cue => cue.Kind == CueKind.Hit && cue.IsCrit && cue.HpDamage > 0), 0.3),
                    ("3-shield-break", GroupWith(cue => cue.Kind == CueKind.ShieldBreak), 0.25),
                    ("4-miss", GroupWith(cue => cue.Kind == CueKind.Miss), 0.3),
                    ("5-death", GroupWith(cue => cue.Kind == CueKind.Death), 0.05)
                };

                var colors = new HashSet<Color32>();
                foreach (var (name, group, at) in moments.OrderBy(moment => moment.Group))
                {
                    TickTo(_director.Cursor.StartMs(group) + _director.Cursor.DurationMs(group) * at);
                    colors.UnionWith(Shot(name).GetPixels32());
                }

                _director.Skip();
                colors.UnionWith(Shot("6-end").GetPixels32());
                Assert.Greater(colors.Count, 8, "화면에 그림이 그려졌다");

                if (dir == null || Environment.GetEnvironmentVariable("DUNGEONGO2_CAPTURE_FRAMES") == null) return;
                _director.Play(_script);
                // 1배속 20초를 30fps 로 찍고, 건너뛰기를 누른 뒤 1초를 더 찍는다.
                var frame = 0;
                while (!_director.IsFinished && frame < 30 * 20)
                {
                    Shot($"frames/frame_{frame++:D5}");
                    _director.Tick(1.0 / 30);
                }

                _director.Skip();
                for (var i = 0; i < 30; i++) Shot($"frames/frame_{frame++:D5}");
            }
            finally
            {
                camera.targetTexture = null;
                UnityEngine.Object.DestroyImmediate(target);
                UnityEngine.Object.DestroyImmediate(image);
            }
        }
    }
}
