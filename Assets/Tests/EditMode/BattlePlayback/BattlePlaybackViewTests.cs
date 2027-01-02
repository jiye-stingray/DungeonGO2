using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using DungeonGO2.Battle;
using DungeonGO2.Battle.Data;
using DungeonGO2.Battle.Playback;
using DungeonGO2.Battle.View;
using NUnit.Framework;
using UnityEditor;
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
                Assert.AreEqual(unit.IsAlive, _director.ViewOf(unit.UnitId).Visible, "unit " + unit.UnitId);
                Assert.AreEqual(unit.ToString(), _director.Cursor.Model[unit.UnitId].ToString());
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

        private int GroupWith(Func<PlaybackCue, bool> match) => GroupWith(_script, match);

        private static int GroupWith(PlaybackScript script, Func<PlaybackCue, bool> match) =>
            script.Groups.Select((group, i) => (group, i)).First(item => item.group.Cues.Any(match)).i;

        private static string Cues(PlaybackScript script) =>
            string.Join("\n", script.Groups.Select(group => string.Join(" | ", group.Cues.Select(cue => cue.Kind + " " + cue.Seq + " u" + cue.UnitId))));

        [Test]
        public void Layout_WithoutEnemySpots_StandsEnemiesBesideThePlayer()
        {
            var holder = new GameObject("layout");
            try
            {
                var layout = holder.AddComponent<BattleStageLayout>();
                layout.enemiesPx = new Vector2Int[0];
                Assert.AreEqual(layout.playerPx + new Vector2Int(16, 0), layout.HomeOf(Side.Enemy, 0));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(holder);
            }
        }

        [Test]
        public void Demo_PlaysTheBattleJsonOfTheTests()
        {
            var demo = UnityEngine.Object.FindAnyObjectByType<BattleDemo>();
            Assert.IsNotNull(demo, "데모 씬에 판을 읽는 곳이 있다");
            Assert.AreSame(_director, demo.director);
            Assert.AreEqual("damage-battle", demo.battle.name);

            var reader = new BattleDataReader(demo.skills.bytes, demo.statuses.bytes, demo.battleConfig.bytes);
            var script = BattleRecorder.Record(reader.Battle(demo.battle.bytes, demo.seed), new TemporaryBattleRules());

            Assert.AreEqual(Cues(_script), Cues(script), "데모의 판은 테스트가 파일에서 읽은 판과 같다");
            CollectionAssert.AreEqual(_script.Final.Select(unit => unit.ToString()), script.Final.Select(unit => unit.ToString()));
        }

        [Test]
        public void ShieldGain_GathersTheShieldAndShowsTheAmount()
        {
            var group = GroupWith(cue => cue.Kind == CueKind.ShieldGain && cue.Applied > 0);
            var gain = _script.Groups[group].Cues.First(cue => cue.Kind == CueKind.ShieldGain);
            TickTo(_director.Cursor.StartMs(group) + 10);

            var number = _director.transform.Find("Stage/Number " + gain.Applied);
            Assert.IsNotNull(number, "얻은 쉴드가 뜬다");
            CollectionAssert.Contains(_director.art.smallTeal, number.GetComponentsInChildren<SpriteRenderer>()[0].sprite);
            var effect = _director.transform.Find("Stage/Shield Gain").GetComponentInChildren<SpriteRenderer>();
            Assert.AreSame(_director.art.shieldBreakEffect.Last(), effect.sprite, "깨질 때의 마지막 조각부터 모인다");
            Assert.IsFalse(_director.ViewOf(gain.UnitId.Value).Flashing, "쉴드를 얻을 때는 번쩍이지 않는다");
        }

        /// <summary>상한에 막혀 더해진 쉴드가 없으면 얻는 이펙트도 숫자도 없다.</summary>
        [Test]
        public void ShieldGain_ThatAddsNothing_ShowsNothing()
        {
            var guard = Active(1, TargetType.Self, "guard", new ShieldEffect(maxHpPercent: 100), new ShieldEffect(maxHpPercent: 10));
            var script = BattleRecorder.Record(Setup(Player(1000, 100, 10, new DungeonGO2.Tests.EditMode.Battle.EnergySetup(3, 3, 0, 0), guard), Enemy(0)), new TemporaryBattleRules());
            var group = GroupWith(script, cue => cue.Kind == CueKind.ShieldGain && cue.Applied == 0);
            _script = script;
            _director.Play(script);
            TickTo(_director.Cursor.StartMs(group) + 10);

            Assert.AreEqual(1, script.Groups[group].Cues.Count);
            Assert.IsNull(_director.transform.Find("Stage/Shield Gain"), "얻는 이펙트가 없다");
            Assert.AreEqual(0, FloatingCount());
        }

        [Test]
        public void Lunge_ReachesTheTargetWhenTheHitStarts()
        {
            var settings = UnityEngine.Object.Instantiate(_director.settings);
            settings.lungeMs = 500;
            settings.lungeImpactMs = 150;
            _director.settings = settings;
            try
            {
                _director.Play(_script);
                var group = GroupWith(cue => cue.Kind == CueKind.Lunge && cue.UnitId == 0);
                var player = _director.ViewOf(0);
                TickTo(_director.Cursor.StartMs(group) + _director.Cursor.DurationMs(group) - 1);

                Assert.AreEqual(150, _director.Cursor.DurationMs(group));
                Assert.AreEqual(player.Home.x + settings.lungePx, PixelSnap.ToPixel(player.transform.localPosition).x, "피격이 시작하는 때 상대에 닿아 있다");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(settings);
            }
        }

        [Test]
        public void Camera_UsesThePixelsPerUnitOfTheScreen()
        {
            var pixelPerfect = new SerializedObject(Camera.main.GetComponents<MonoBehaviour>().Single(c => c.GetType().Name == "PixelPerfectCamera"));
            Assert.AreEqual(PixelSnap.PixelsPerUnit, pixelPerfect.FindProperty("m_AssetsPPU").intValue, "화면 좌표와 카메라가 같은 PPU 를 쓴다");
        }

        [Test]
        public void Heal_ShowsAGreenNumber()
        {
            var (script, _) = BattlePlaybackScriptTests.SkillBattleWithActions();
            _script = script;
            _director.Play(script);
            var group = GroupWith(cue => cue.Kind == CueKind.Heal && cue.Applied > 0);
            var heal = script.Groups[group].Cues.First(cue => cue.Kind == CueKind.Heal);
            TickTo(_director.Cursor.StartMs(group) + 10);

            var number = _director.transform.Find("Stage/Number " + heal.Applied);
            Assert.IsNotNull(number, "회복한 양이 뜬다");
            CollectionAssert.Contains(_director.art.smallGreen, number.GetComponentsInChildren<SpriteRenderer>()[0].sprite);
            Assert.AreEqual(heal.HpAfter, _director.Cursor.Model[heal.UnitId.Value].Hp);
        }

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
            // 죽는 유닛은 사망 연출로 이어지므로 살아남는 타격을 본다.
            bool Survived(PlaybackCue cue) => cue.Kind == CueKind.Hit && cue.HpDamage > 0 && !cue.IsCrit && cue.UnitId != 0 && cue.HpAfter > 0;
            var group = GroupWith(Survived);
            var hit = _script.Groups[group].Cues.First(Survived);
            TickTo(_director.Cursor.StartMs(group) + 10);

            Assert.IsTrue(_director.ViewOf(hit.UnitId.Value).Flashing);
            var number = _director.transform.Find("Stage/Number " + hit.HpDamage);
            Assert.IsNotNull(number, "피해 숫자가 뜬다");

            TickTo(_director.Cursor.StartMs(group) + _director.Cursor.DurationMs(group) + 1);
            Assert.IsFalse(_director.ViewOf(hit.UnitId.Value).Flashing);
        }

        [Test]
        public void Lunge_MovesTowardTheTargetAndBack()
        {
            var group = GroupWith(cue => cue.Kind == CueKind.Lunge && cue.UnitId == 0);
            var view = _director.ViewOf(0);
            var home = view.transform.localPosition;
            TickTo(_director.Cursor.StartMs(group) + _director.settings.lungeMs / 2.0);

            Assert.Greater(view.transform.localPosition.x, home.x, "플레이어는 오른쪽 적에게 돌진한다");
            Assert.Greater(_director.Cursor.PositionMs, _director.Cursor.StartMs(group + 1), "닿은 뒤 피격이 시작돼도 돌진은 이어진다");
            TickTo(_director.Cursor.StartMs(group) + _director.settings.lungeMs + 1);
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
            while (_director.Cursor.PositionMs < end) { _director.Tick(0.01); seen.Add(_director.ViewOf(unitId).Visible); }

            CollectionAssert.AreEquivalent(new[] { true, false }, seen);
            Assert.IsFalse(_director.ViewOf(unitId).Visible);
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
        public void ManySlots_StandApartOnTheFloor()
        {
            var setup = Setup(Player(), Enemy(10), Enemy(0), Enemy(7), Enemy(3), Enemy(25));
            _director.Play(BattleRecorder.Record(setup, new TemporaryBattleRules()));
            var homes = _director.Views.Select(view => view.Home).ToArray();
            var floor = _director.layout.floorTiles * 8;

            CollectionAssert.AllItemsAreUnique(homes);
            foreach (var home in homes)
            {
                Assert.LessOrEqual(Mathf.Abs(home.x), floor.x, home.ToString());
                Assert.LessOrEqual(Mathf.Abs(home.y), floor.y, home.ToString());
            }

            var order = _director.Script.Start.Where(unit => unit.Side == Side.Enemy).OrderBy(unit => unit.SlotIndex).Select(unit => _director.ViewOf(unit.UnitId).Home);
            CollectionAssert.AreEqual(_director.layout.enemiesPx, order, "슬롯 번호가 작은 적부터 자리에 선다");
        }

        [Test]
        public void SettingsAsset_HasEveryTime()
        {
            var settings = AssetDatabase.LoadAssetAtPath<BattlePlaybackSettings>("Assets/Data/BattlePlayback/BattlePlaybackSettings.asset");
            Assert.AreSame(settings, _director.settings, "데모가 설정 에셋을 쓴다");
            var timing = settings.ToTiming();

            foreach (CueKind kind in Enum.GetValues(typeof(CueKind)))
            {
                if (kind == CueKind.HpSet) Assert.AreEqual(0, timing.Of(kind));
                else Assert.Greater(timing.Of(kind), 0, kind.ToString());
            }

            Assert.That(timing.LungeImpactMs, Is.InRange(1, timing.LungeMs));
            Assert.Greater(settings.frameFps, 0);
            Assert.Greater(settings.blinkMs, 0);
            Assert.Greater(settings.effectFrameMs, 0);
        }

        /// <summary>타일셋 원본 시트와 아틀라스의 불투명 픽셀 색. 팩 전체가 66색이다.</summary>
        private static HashSet<Color32> PackPalette()
        {
            var palette = new HashSet<Color32>();
            const string pack = "Assets/Art/External/0x72_DungeonTilesetII/";
            foreach (var file in new[] { "0x72_DungeonTilesetII_v1.7.png", "atlas_floor-16x16.png", "atlas_walls_low-16x16.png", "atlas_walls_high-16x32.png" })
            {
                var texture = new Texture2D(2, 2);
                Assert.IsTrue(texture.LoadImage(File.ReadAllBytes(pack + file)), file);
                palette.UnionWith(texture.GetPixels32().Where(pixel => pixel.a == 255));
                UnityEngine.Object.DestroyImmediate(texture);
            }

            return palette;
        }

        /// <summary>쉴드 깨짐과 겹치지 않는 치명타 묶음. 두 장면이 같은 그림이 되지 않는다.</summary>
        private int CritWithoutShieldBreak() => _script.Groups.Select((group, i) => (group, i))
            .First(item => item.group.Cues.Any(cue => cue.Kind == CueKind.Hit && cue.IsCrit && cue.HpDamage > 0)
                           && item.group.Cues.All(cue => cue.Kind != CueKind.ShieldBreak)).i;

        [Test]
        public void Capture_KeyMomentsAndFrames()
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null) Assert.Ignore("그래픽 장치가 없어 화면을 그리지 않는다");
            var dir = Environment.GetEnvironmentVariable("DUNGEONGO2_CAPTURE_DIR");
            if (string.IsNullOrWhiteSpace(dir)) dir = null;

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
                    ("1-attack", GroupWith(cue => cue.Kind == CueKind.Lunge && cue.UnitId == 0), 0.99),
                    ("2-crit", CritWithoutShieldBreak(), 0.3),
                    ("3-shield-break", GroupWith(cue => cue.Kind == CueKind.ShieldBreak), 0.25),
                    ("4-miss", GroupWith(cue => cue.Kind == CueKind.Miss), 0.3),
                    ("5-death", GroupWith(cue => cue.Kind == CueKind.Death), 0.05),
                    ("7-shield-gain", GroupWith(cue => cue.Kind == CueKind.ShieldGain), 0.3)
                };

                var palette = PackPalette();
                Assert.AreEqual(66, palette.Count, "팩의 색 수");
                void Check(string name, Texture2D shot)
                {
                    var colors = new HashSet<Color32>(shot.GetPixels32());
                    var outside = colors.Where(color => color.a != 255 || !palette.Contains(color)).Take(5).ToArray();
                    CollectionAssert.IsEmpty(outside, name + ": 팩 밖의 색이나 반투명");
                    Assert.Greater(colors.Count, 6, name + ": 화면에 그림이 그려졌다");
                }

                Assert.AreEqual(moments.Length, moments.Select(moment => moment.Group).Distinct().Count(), "장면마다 다른 묶음이다");
                foreach (var (name, group, at) in moments.OrderBy(moment => moment.Group))
                {
                    TickTo(_director.Cursor.StartMs(group) + _director.Cursor.DurationMs(group) * at);
                    Check(name, Shot(name));
                }

                _director.Skip();
                Check("6-end", Shot("6-end"));

                var (healing, _) = BattlePlaybackScriptTests.SkillBattleWithActions();
                _script = healing;
                _director.Play(healing);
                var heal = GroupWith(cue => cue.Kind == CueKind.Heal && cue.Applied > 0);
                TickTo(_director.Cursor.StartMs(heal) + _director.Cursor.DurationMs(heal) * 0.3);
                Check("8-heal", Shot("8-heal"));
                _script = BattleRecorder.Record(DamageBattle(), new TemporaryBattleRules());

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
