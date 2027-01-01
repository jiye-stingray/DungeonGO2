using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using DungeonGO2.Battle;
using DungeonGO2.Battle.View.Screen;
using DungeonGO2.CardScreen;
using DungeonGO2.Run;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;
using BattleScreenView = DungeonGO2.Battle.View.Screen.BattleScreen;

namespace DungeonGO2.Tests.PlayMode.CardScreen
{
    /// <summary>
    /// RunScreen 씬을 켜고 시험 런을 전투 화면과 카드 화면으로 끝까지 한다. 판은 자동전투를 누르고 건너뛰어 끝내고,
    /// 결과 창의 "계속"과 카드 자리를 누른다. 같은 선택과 판 결과를 RunSession 에만 넣은 런과 판마다 같은지 본다.
    /// </summary>
    public sealed class RunScenePlayTests
    {
        private const string Scene = "RunScreen";
        /// <summary>
        /// 기다리는 한도는 실제 시간이다. 카드 화면의 입력 막기와 연출은 실제 시간으로 흐르므로, 프레임 수로 기다리면 프레임이 빠른 곳에서 먼저 바닥난다.
        /// </summary>
        private const float TimeoutSeconds = 120f;

        private RunScreen _run;
        private BattleScreenView _battle;
        private readonly List<(Result Result, int Hp)> _reported = new List<(Result, int)>();
        private readonly List<string> _battleLines = new List<string>();

        private RunData _data;
        private Scene _previousScene;
        private Scene _scene;

        private static float Deadline() => Time.realtimeSinceStartup + TimeoutSeconds;

        /// <summary>RunScreen 씬을 덧붙여 읽고 활성 씬으로 둔다. 테스트가 만드는 오브젝트도 그 씬에 생긴다.</summary>
        [UnitySetUp]
        public IEnumerator SetUp()
        {
            _previousScene = SceneManager.GetActiveScene();
            var before = SceneManager.sceneCount;
            yield return SceneManager.LoadSceneAsync(Scene, LoadSceneMode.Additive);
            _scene = SceneManager.GetSceneAt(before);
            Assert.AreEqual(Scene, _scene.name);
            SceneManager.SetActiveScene(_scene);
            // 앞 테스트가 남긴 씬에도 전투 화면이 있을 수 있어 이 씬 안에서만 찾는다.
            _run = _scene.GetRootGameObjects().Select(root => root.GetComponentInChildren<RunScreen>(true)).FirstOrDefault(found => found != null);
            _battle = _scene.GetRootGameObjects().Select(root => root.GetComponentInChildren<BattleScreenView>(true)).FirstOrDefault(found => found != null);
            Assert.IsNotNull(_run, "씬에 런 화면이 있다");
            Assert.IsNotNull(_battle, "씬에 전투 화면이 있다");
        }

        /// <summary>원래 활성 씬으로 돌리고 RunScreen 씬을 내린다. 남겨 두면 뒤에 도는 테스트의 카메라에 런 화면이 찍힌다.</summary>
        [UnityTearDown]
        public IEnumerator TearDown()
        {
            if (_previousScene.IsValid() && _previousScene.isLoaded) SceneManager.SetActiveScene(_previousScene);
            if (_scene.IsValid() && _scene.isLoaded) yield return SceneManager.UnloadSceneAsync(_scene);
        }

        /// <summary>씬의 런이 시작된 뒤 그 시드로 새 런을 연다. 판마다 런을 적는 기록과 판 결과 기록을 건다.</summary>
        private IEnumerator Begin(int seed, RunData data = null)
        {
            _data = data ?? RunScreenAssets.Data;
            yield return null;
            Assert.IsNotNull(_run.Run, "씬이 런을 시작했다");
            _run.battleHost.Finished += (result, hp) => _reported.Add((result, hp));
            _run.BattleStarted += _ => _battleLines.Add(Describe(_run.Run));
            _reported.Clear();
            _battleLines.Clear();
            _run.StartRun(_data, seed);
            yield return null;
            Assert.AreEqual(seed, _run.Run.State.RunSeed);
        }

        private static string Describe(RunSession run) =>
            $"{run.Phase} battle={run.State.BattleIndex} hp={run.State.Hp}/{run.State.MaxHp} picks=" +
            string.Join(",", run.Picks.Select(pick => $"{pick.OfferIndex}:{pick.AugmentId}:{pick.Level}:{pick.ReplacedAugmentId}")) + " owned=" +
            string.Join(",", run.Owned.Select(card => $"{card.AugmentId}:{card.Level}:{card.SlotIndex}"));

        private static void TapCenter(RectInt rect, Action<Vector2Int> down, Action<Vector2Int> up)
        {
            var at = new Vector2Int(rect.x + rect.width / 2, rect.y + rect.height / 2);
            down(at);
            up(at);
        }

        private void TapHud(HudButton button)
        {
            var target = _battle.Hud.Targets.First(found => found.Button == button && found.UnitId == null);
            TapCenter(target.Rect, _battle.PointerDown, _battle.PointerUp);
        }

        private bool HudHas(HudButton button) => _battle.Hud.Targets.Any(found => found.Button == button && found.UnitId == null);

        private void TapCard(CardButton button, int index = -1)
        {
            var target = _run.Painter.Targets.First(found => found.Button == button && (index < 0 || found.Index == index));
            TapCenter(target.Rect, _run.PointerDown, _run.PointerUp);
        }

        /// <summary>전투 화면의 판을 자동전투와 건너뛰기로 끝내고 결과 창의 "계속"을 누른다. 진 판에는 "다시"가 없다.</summary>
        private IEnumerator PlayBattle()
        {
            for (var deadline = Deadline(); Time.realtimeSinceStartup < deadline && (_battle.Battle == null || !HudHas(HudButton.Auto) && _battle.Result == null);) yield return null;
            if (!_battle.Battle.State.AutoBattle && _battle.Result == null) TapHud(HudButton.Auto);
            for (var deadline = Deadline(); Time.realtimeSinceStartup < deadline && _battle.Result == null;)
            {
                if (_battle.Playing) _battle.Skip();
                yield return null;
            }

            Assert.IsNotNull(_battle.Result, "판이 끝났다");
            yield return null;
            Assert.IsFalse(HudHas(HudButton.Retry), "런 도중에는 진 판을 다시 할 수 없다");
            Assert.IsTrue(HudHas(HudButton.Continue), "결과 창에는 계속 하나다");
            TapHud(HudButton.Continue);
            yield return null;
        }

        private IEnumerator UntilOfferOrEnd()
        {
            for (var deadline = Deadline(); Time.realtimeSinceStartup < deadline;)
            {
                if (_run.Flow != null && _run.Flow.InputOpen || _run.RunResult != null) yield break;
                yield return null;
            }

            Assert.Fail("카드 화면도 런 결과도 뜨지 않았다");
        }

        /// <summary>
        /// 런 하나를 화면으로 끝까지 한다. 고르는 방법은 RunPlans 의 진화 방법(같은 스킬을 거듭 골라 진화)이다. 교체가 뜨면 첫 런 칸을 버린다.
        /// 고른 선택을 돌려준다.
        /// </summary>
        private IEnumerator PlayRun(List<RunChoice> choices, Action afterPick = null)
        {
            while (_run.RunResult == null)
            {
                Assert.IsTrue(_run.InBattle, "판 차례다");
                Assert.IsTrue(_battle.enabled, "판 동안 전투 화면이 켜져 있다");
                yield return PlayBattle();
                yield return UntilOfferOrEnd();
                if (_run.RunResult != null) break;

                Assert.IsFalse(_battle.enabled, "카드 화면이 뜨면 전투 화면은 입력을 받지 않는다");
                var step = RunPlans.Next(_run.Run, RunGoal.Evolve, true);
                TapCard(CardButton.Card, step.Index);
                choices.Add(RunChoice.Pick(step.Index));
                if (_run.Flow.Stage == CardStage.Replace)
                {
                    yield return null;
                    var slot = _run.Run.Choices().First(choice => choice.Kind == RunChoiceKind.Replace).Index;
                    TapCard(CardButton.Slot, slot);
                    TapCard(CardButton.Replace);
                    choices.Add(RunChoice.Replace(slot));
                }

                for (var deadline = Deadline(); Time.realtimeSinceStartup < deadline && _run.Flow != null;) yield return null;
                afterPick?.Invoke();
            }
        }

        /// <summary>
        /// 같은 시드와 선택을 RunSession 에만 넣은 런. 판은 전투 화면 없이 자동전투로 따로 돌리고, 그 결과가 전투 화면이 런에 넘긴 결과와 판마다 같은지 본다.
        /// </summary>
        private List<string> Bare(int seed, IEnumerable<RunChoice> picked)
        {
            var run = new RunSession(_data, seed);
            var choices = new Queue<RunChoice>(picked);
            var battles = new Queue<(Result Result, int Hp)>(_reported);
            var lines = new List<string>();
            while (!run.IsOver)
            {
                if (run.Phase == RunPhase.Battle)
                {
                    lines.Add(Describe(run));
                    var shown = battles.Dequeue();
                    var (result, hp) = HeadlessBattleHost.RunAutoBattle(run.PrepareBattle());
                    Assert.AreEqual(result, shown.Result, $"{run.State.BattleIndex + 1}번째 판: 전투 화면의 승패가 자동전투만 돌린 판과 같다");
                    if (result == Result.Win) Assert.AreEqual(hp, shown.Hp, $"{run.State.BattleIndex + 1}번째 판: 남은 HP 가 같다");
                    run.FinishBattle(result, hp);
                }
                else Assert.IsTrue(run.Submit(choices.Dequeue()));
            }

            Assert.IsEmpty(choices);
            Assert.IsEmpty(battles);
            lines.Add(Describe(run));
            return lines;
        }

        /// <summary>자동전투로만 돌린 런이 지거나 이기는 첫 시드. 화면의 자동전투도 같은 규칙이라 같은 결과가 나와야 한다.</summary>
        /// <summary>펫이 있는 시험 런은 늘 이긴다. 지는 런은 펫을 뺀 시험 런에서 찾는다.</summary>
        private static RunData DataThat(bool wins) => wins ? RunScreenAssets.Data : RunScreenAssets.WithoutPets;

        private static int SeedThat(bool wins) => SeedWhere(DataThat(wins), run => (run.Phase == RunPhase.Won) == wins, evolvedBattles => true);

        /// <summary>자동전투로만 돌린 런이 끝을 만족하고, 진화한 카드로 싸운 판 수가 evolvedBattles 를 만족하는 첫 시드.</summary>
        private static int SeedWhere(RunData data, Func<RunSession, bool> end, Func<int, bool> evolvedBattles)
        {
            for (var seed = 1; seed <= 500; seed++)
            {
                var run = new RunSession(data, seed);
                var withEvolved = 0;
                while (!run.IsOver)
                {
                    if (run.Phase == RunPhase.Battle)
                    {
                        if (run.Owned.Any(run.IsEvolved)) withEvolved++;
                        var (result, hp) = HeadlessBattleHost.RunAutoBattle(run.PrepareBattle());
                        run.FinishBattle(result, hp);
                        continue;
                    }

                    var step = RunPlans.Next(run, RunGoal.Evolve, true);
                    run.Submit(RunChoice.Pick(step.Index));
                    if (run.Phase == RunPhase.Replace) run.Submit(run.Choices().First(choice => choice.Kind == RunChoiceKind.Replace));
                }

                if (end(run) && evolvedBattles(withEvolved)) return seed;
            }

            Assert.Fail("no seed made the wanted run");
            return 0;
        }

        [UnityTest]
        public IEnumerator A_run_played_on_the_battle_screen_matches_the_bare_run([Values(true, false)] bool wins)
        {
            var seed = SeedThat(wins);
            yield return Begin(seed, DataThat(wins));
            var choices = new List<RunChoice>();
            var checkedSlots = 0;
            yield return PlayRun(choices, () =>
            {
                if (_run.RunResult != null) return;
                var loadout = Loadout.Of(_run.Run);
                var player = _battle.Battle.State.Units[0];
                for (var slot = 0; slot < loadout.Slots.Count; slot++)
                {
                    var onScreen = player.Skills.FirstOrDefault(skill => skill.SlotIndex == slot)?.Def.Id;
                    Assert.AreEqual(loadout.Slots[slot].Skill?.Id, onScreen, $"카드 화면의 {slot}번 칸과 다음 판의 칸이 같다");
                }

                checkedSlots++;
            });

            Assert.AreEqual(wins, _run.RunResult.Won, "자동전투만의 런과 같은 결과다");
            Assert.Greater(checkedSlots, 0);
            var lines = _battleLines.Append(Describe(_run.Run)).ToList();
            Assert.AreEqual(Bare(seed, choices), lines, "판을 시작할 때마다와 끝난 런이 같다");
            Assert.IsFalse(_battle.enabled, "런 결과가 뜨면 전투 화면은 입력을 받지 않는다");

            yield return null;
            TapCard(CardButton.Restart);
            yield return null;
            Assert.IsNull(_run.RunResult);
            Assert.AreEqual(seed + 1, _run.Run.State.RunSeed);
            Assert.IsTrue(_battle.enabled, "처음부터는 전투 화면으로 돌아간다");
        }

        /// <summary>진화한 스킬로 싸우는 판과 그 런 결과를 찍는다. 전투 화면의 스킬 칸과 패시브 줄에 새 아이콘이 보이는지 사람이 본다.</summary>
        [UnityTest]
        public IEnumerator Capture_battles_with_run_cards()
        {
            var dir = Environment.GetEnvironmentVariable("DUNGEONGO2_CAPTURE_DIR");
            if (string.IsNullOrWhiteSpace(dir)) Assert.Ignore("DUNGEONGO2_CAPTURE_DIR 이 없으면 찍지 않는다");
            yield return Begin(SeedWhere(RunScreenAssets.Data, run => true, evolvedBattles => evolvedBattles > 0));
            var choices = new List<RunChoice>();
            var shots = 0;
            yield return PlayRun(choices, () =>
            {
                if (_run.RunResult != null) return;
                Save(RenderBattle(), Path.Combine(dir, "card-screen", $"battle-{++shots}-after-pick.png"));
            });
        }

        private Texture2D RenderBattle()
        {
            const int width = 1080;
            const int height = 1920;
            _battle.FitTo(width, height, new Rect(0, 0, width, height));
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

        private static void Save(Texture2D image, string path)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllBytes(path, image.EncodeToPNG());
            Object.Destroy(image);
        }
    }
}
