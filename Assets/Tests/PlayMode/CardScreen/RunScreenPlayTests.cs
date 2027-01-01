using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using DungeonGO2.Battle;
using DungeonGO2.Battle.View;
using DungeonGO2.Battle.View.Screen;
using DungeonGO2.CardScreen;
using DungeonGO2.Run;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace DungeonGO2.Tests.PlayMode.CardScreen
{
    /// <summary>
    /// 런 화면을 실제 프레임으로 켜고 카드·건너뛰기·교체·취소 자리를 눌러 시험 런을 끝까지 한다.
    /// 판은 시험이 정한 결과로 끝내는 곳(ScriptedHost)이나 자동전투로 끝내는 곳(HeadlessBattleHost)에 맡긴다.
    /// 같은 시드·같은 선택을 RunSession 에만 넣은 런과 결과가 같은지 본다.
    /// DUNGEONGO2_CAPTURE_DIR 이 있으면 카드 화면 상태별 PNG 를 남긴다.
    /// </summary>
    public sealed class RunScreenPlayTests
    {
        private const int MaxFrames = 3000;

        private GameObject _root;
        /// <summary>캡처 시험은 시계를 손으로 돌린다. 프레임마다 ClockStep 만큼 간다.</summary>
        private float _clock;
        private bool _manualClock;
        /// <summary>판이 시작될 때마다 런을 적은 줄(RunScreen.BattleStarted).</summary>
        private readonly List<string> _battleLines = new List<string>();
        private const float ClockStep = 0.05f;
        private RunScreen _screen;
        private Camera _camera;

        /// <summary>시험이 판의 결과를 정한다. 판마다 HP 를 Damage 만큼 잃고 이기며, LoseAt 번째 판(0부터)에서 진다.</summary>
        private sealed class ScriptedHost : RunBattleHost
        {
            public int LoseAt = int.MaxValue;
            public int Damage = 7;
            public int Played;
            public int Hidden;
            public BattleSetup Last;
            /// <summary>런에 알린 결과와 HP, 판 차례대로.</summary>
            public readonly List<(Result Result, int Hp)> Reported = new List<(Result, int)>();
            private bool _pending;
            private int _playedFrame;

            public override void Play(Func<BattleSetup> makeSetup)
            {
                Last = makeSetup();
                _pending = true;
                _playedFrame = Time.frameCount;
            }

            public override void Hide() => Hidden++;

            private void Update()
            {
                if (!_pending || Time.frameCount <= _playedFrame) return;
                _pending = false;
                var screen = GetComponent<RunScreen>();
                var index = Played++;
                var report = index == LoseAt ? (Result.Lose, 0) : (Result.Win, Math.Max(1, screen.Run.State.Hp - Damage));
                Reported.Add(report);
                Finish(report.Item1, report.Item2);
            }
        }

        [TearDown]
        public void TearDown()
        {
            DestroyScreen();
            _manualClock = false;
        }

        private void DestroyScreen()
        {
            if (_root != null) Object.Destroy(_root);
            if (_camera != null) Object.Destroy(_camera.gameObject);
        }

        private IEnumerator Build(int seed, bool headless = false, int loseAt = int.MaxValue)
        {
            _root = new GameObject("Run Screen Test");
            _root.SetActive(false);
            RunBattleHost host;
            if (headless) host = _root.AddComponent<HeadlessBattleHost>();
            else
            {
                var scripted = _root.AddComponent<ScriptedHost>();
                scripted.LoseAt = loseAt;
                host = scripted;
            }

            _screen = _root.AddComponent<RunScreen>();
            RunScreenAssets.Fill(_screen);
            _screen.battleHost = host;
            _screen.runSeed = seed;
            _battleLines.Clear();
            _screen.BattleStarted += _ => _battleLines.Add(Describe(_screen.Run));
            if (_manualClock) _screen.Clock = () => _clock;

            var cameraObject = new GameObject("Run Screen Camera");
            _camera = cameraObject.AddComponent<Camera>();
            _camera.orthographic = true;
            _camera.clearFlags = CameraClearFlags.SolidColor;
            _camera.backgroundColor = Palette.Outline;
            _camera.transform.position = new Vector3(0, 0, -10);
            _root.SetActive(true);
            yield return null;
            Assert.IsNotNull(_screen.Run, "런이 시작됐다");
        }

        // ---------------------------------------------------------------- 누르기

        private void Tap(RectInt rect) => _screen.Tap(new Vector2Int(rect.x + rect.width / 2, rect.y + rect.height / 2));

        private CardTarget Target(CardButton button, int index = -1)
        {
            var found = _screen.Painter.Targets.Where(target => target.Button == button && (index < 0 || target.Index == index)).ToArray();
            Assert.IsNotEmpty(found, $"{button} {index} 자리가 그려져 있지 않다");
            return found[0];
        }

        private IEnumerator UntilOffer()
        {
            for (var frame = 0; frame < MaxFrames; frame++)
            {
                if (_screen.Flow != null && _screen.Flow.InputOpen || _screen.RunResult != null) yield break;
                _clock += ClockStep;
                yield return null;
            }

            Assert.Fail("카드 화면이 열리지 않았다");
        }

        private IEnumerator UntilNextBattle()
        {
            for (var frame = 0; frame < MaxFrames && _screen.Flow != null; frame++)
            {
                _clock += ClockStep;
                yield return null;
            }

            Assert.IsNull(_screen.Flow, "다음 판으로 넘어갔다");
        }

        /// <summary>
        /// 화면에서 한 선택과 판 결과를 같은 순서로 RunSession 에만 넣는다. 판을 시작할 때마다(보유 카드가 살아 있을 때) 런을 적은 줄과 끝난 런의 줄을 돌려준다.
        /// </summary>
        private static List<string> Replay(int seed, IEnumerable<RunChoice> picked, IEnumerable<(Result Result, int Hp)> reported)
        {
            var run = new RunSession(RunScreenAssets.Data, seed);
            var choices = new Queue<RunChoice>(picked);
            var battles = new Queue<(Result Result, int Hp)>(reported);
            var lines = new List<string>();
            while (!run.IsOver)
            {
                if (run.Phase == RunPhase.Battle)
                {
                    lines.Add(Describe(run));
                    var (result, hp) = battles.Dequeue();
                    run.FinishBattle(result, hp);
                }
                else Assert.IsTrue(run.Submit(choices.Dequeue()));
            }

            Assert.IsEmpty(choices);
            Assert.IsEmpty(battles);
            lines.Add(Describe(run));
            return lines;
        }

        private static string Describe(RunSession run) =>
            $"{run.Phase} battle={run.State.BattleIndex} hp={run.State.Hp}/{run.State.MaxHp} picks=" +
            string.Join(",", run.Picks.Select(pick => $"{pick.OfferIndex}:{pick.AugmentId}:{pick.Level}:{pick.ReplacedAugmentId}")) + " owned=" +
            string.Join(",", run.Owned.Select(card => $"{card.AugmentId}:{card.Level}:{card.SlotIndex}"));

        // ---------------------------------------------------------------- 런

        /// <summary>
        /// 이긴 런을 화면으로 끝까지 한다. 시험 런은 3택이 네 번이라 런 하나로 나눠 본다:
        /// 건너뛰기(두 번 누르기)와 교체 취소 뒤 교체를 하는 런, 같은 스킬을 거듭 골라 진화하는 런.
        /// 그런 런이 나오는 시드를 규칙만으로 먼저 찾고, 같은 선택을 화면에서 누른다.
        /// </summary>
        [UnityTest]
        public IEnumerator A_won_run_matches_the_bare_run([Values(RunGoal.SkipAndReplace, RunGoal.Evolve)] RunGoal goal)
        {
            var seed = RunPlans.FindSeed(goal);
            yield return Build(seed);
            var choices = new List<RunChoice>();
            var host = (ScriptedHost)_screen.battleHost;
            var skipped = false;
            var replaced = false;
            var evolved = false;
            var evolvedShown = false;
            string evolvedSkill = null;
            while (_screen.RunResult == null)
            {
                yield return UntilOffer();
                if (_screen.RunResult != null) break;
                var flow = _screen.Flow;
                Assert.AreEqual($"{_screen.Run.State.BattleIndex + 1}/{_screen.Run.Data.BattleCount}", flow.PlaceValue);
                Assert.IsTrue(host.Hidden > 0, "카드 화면이 뜨면 판을 감춘다");

                var step = RunPlans.Next(_screen.Run, goal, skipped);
                if (step.Skip)
                {
                    Tap(Target(CardButton.Skip).Rect);
                    Assert.IsTrue(flow.SkipArmed, "한 번 누르면 한 번 더를 기다린다");
                    Assert.AreEqual(RunPhase.Offer, _screen.Run.Phase);
                    yield return null;
                    Tap(Target(CardButton.Skip).Rect);
                    Assert.IsTrue(flow.Skipped);
                    choices.Add(RunChoice.Skip);
                    skipped = true;
                }
                else
                {
                    var face = flow.Cards[step.Index];
                    Tap(Target(CardButton.Card, step.Index).Rect);
                    choices.Add(RunChoice.Pick(step.Index));
                    if (face.Evolves)
                    {
                        evolved = true;
                        evolvedSkill = face.Card.EvolvedSkill.Id;
                    }
                    if (flow.Stage == CardStage.Replace)
                    {
                        yield return null;
                        Tap(Target(CardButton.Cancel).Rect);
                        Assert.AreEqual(CardStage.Offer, flow.Stage, "취소하면 3택으로 돌아간다");
                        choices.Add(RunChoice.Cancel);
                        yield return null;
                        Tap(Target(CardButton.Card, step.Index).Rect);
                        choices.Add(RunChoice.Pick(step.Index));
                        yield return null;
                        var slot = _screen.Run.Choices().First(choice => choice.Kind == RunChoiceKind.Replace).Index;
                        Tap(Target(CardButton.Slot, slot).Rect);
                        yield return null;
                        Tap(Target(CardButton.Replace).Rect);
                        Assert.AreEqual(slot, flow.ReplacedSlot);
                        choices.Add(RunChoice.Replace(slot));
                        replaced = true;
                    }

                    Assert.AreEqual(CardStage.Picked, flow.Stage);
                }

                yield return UntilNextBattle();
                Assert.AreEqual(RunPhase.Battle, _screen.Run.Phase);
                Assert.AreEqual(_screen.Run.State.Hp, host.Last.Player.StartHp, "다음 판은 지난 판이 끝난 HP(와 승리 회복)로 시작한다");
                if (evolvedSkill != null && !evolvedShown)
                {
                    var shown = Loadout.Of(_screen.Run);
                    var inLoadout = shown.Slots.Select(slot => slot.Skill?.Id).Concat(shown.Passives.Select(cell => cell.Skill.Id)).Contains(evolvedSkill);
                    var inBattle = host.Last.Player.Skills.Any(skill => skill.Def.Id == evolvedSkill);
                    Assert.IsTrue(inLoadout && inBattle, $"진화한 {evolvedSkill}: 칸·패시브 {inLoadout}, 판 {inBattle}");
                    evolvedShown = true;
                }
            }

            Assert.IsTrue(_screen.RunResult.Won);
            Assert.AreEqual(_screen.Run.Data.BattleCount - 1, _screen.RunResult.Cards.Count, "3택마다 한 줄(마지막 판 뒤에는 3택이 없다)");
            var lines = _battleLines.Append(Describe(_screen.Run)).ToList();
            Assert.AreEqual(Replay(seed, choices, host.Reported), lines, "판을 시작할 때마다와 끝난 런이 같다");
            if (goal == RunGoal.SkipAndReplace)
            {
                Assert.IsTrue(skipped && replaced, $"건너뛰기 {skipped}, 교체 {replaced}");
                Assert.IsTrue(_screen.RunResult.Cards.Any(line => line.Skipped && line.Text == "건너뜀"), "런 결과에 건너뜀이 보인다");
            }
            else
            {
                Assert.IsTrue(evolved, "진화했다");
                Assert.IsTrue(_screen.RunResult.Cards.Any(line => line.Text.EndsWith(" 진화")), "런 결과에 진화가 보인다");
                Assert.IsTrue(evolvedShown, "진화한 스킬이 다음 판의 칸이나 패시브 줄과 판의 스킬에 있다");
            }
        }

        [UnityTest]
        public IEnumerator A_lost_run_ends_on_the_run_result_and_restart_begins_a_new_run()
        {
            yield return Build(11, loseAt: 2);
            for (var offer = 0; offer < 2; offer++)
            {
                yield return UntilOffer();
                Tap(Target(CardButton.Card, 0).Rect);
                if (_screen.Flow.Stage == CardStage.Replace)
                {
                    yield return null;
                    Tap(Target(CardButton.Slot, _screen.Run.Choices().First(choice => choice.Kind == RunChoiceKind.Replace).Index).Rect);
                    Tap(Target(CardButton.Replace).Rect);
                }

                yield return UntilNextBattle();
            }

            for (var frame = 0; frame < MaxFrames && _screen.RunResult == null; frame++) yield return null;
            var result = _screen.RunResult;
            Assert.IsNotNull(result, "진 판 뒤에 런 결과가 뜬다");
            Assert.IsFalse(result.Won);
            Assert.AreEqual("3번째 판에서 쓰러졌다", result.Summary);
            Assert.AreEqual(2, result.Cards.Count);
            Assert.AreEqual(RunPhase.Lost, _screen.Run.Phase);
            yield return null;

            Tap(Target(CardButton.Restart).Rect);
            Assert.IsNull(_screen.RunResult);
            Assert.AreEqual(12, _screen.Run.State.RunSeed, "처음부터는 다음 시드로 새 런을 연다");
            Assert.AreEqual(0, _screen.Run.State.BattleIndex);
        }

        [UnityTest]
        public IEnumerator Auto_battles_carry_hp_and_match_the_bare_run()
        {
            const int seed = 918273;
            yield return Build(seed, headless: true);
            var picks = new List<RunChoice>();
            while (_screen.RunResult == null)
            {
                yield return UntilOffer();
                if (_screen.RunResult != null) break;
                Tap(Target(CardButton.Card, 0).Rect);
                picks.Add(RunChoice.Pick(0));
                if (_screen.Flow.Stage == CardStage.Replace)
                {
                    var slot = _screen.Run.Choices().First(choice => choice.Kind == RunChoiceKind.Replace).Index;
                    yield return null;
                    Tap(Target(CardButton.Slot, slot).Rect);
                    Tap(Target(CardButton.Replace).Rect);
                    picks.Add(RunChoice.Replace(slot));
                }

                yield return UntilNextBattle();
            }

            var lines = _battleLines.Append(Describe(_screen.Run)).ToList();
            var bareLines = new List<string>();
            var bare = new RunSession(RunScreenAssets.Data, seed);
            var queue = new Queue<RunChoice>(picks);
            while (!bare.IsOver)
            {
                if (bare.Phase == RunPhase.Battle)
                {
                    bareLines.Add(Describe(bare));
                    var (result, hp) = HeadlessBattleHost.RunAutoBattle(bare.PrepareBattle());
                    bare.FinishBattle(result, hp);
                }
                else bare.Submit(queue.Dequeue());
            }

            bareLines.Add(Describe(bare));
            Assert.AreEqual(bareLines, lines);
        }

        [UnityTest]
        public IEnumerator Input_waits_until_the_cards_settle()
        {
            yield return Build(3);
            for (var frame = 0; frame < MaxFrames && _screen.Flow == null; frame++) yield return null;
            var flow = _screen.Flow;
            Assert.IsNotNull(flow);
            Assert.IsFalse(flow.InputOpen);
            _screen.Tap(new Vector2Int(90, 58));
            Assert.AreEqual(CardStage.Offer, flow.Stage, "자리 잡기 전에는 눌러도 고르지 않는다");
            yield return UntilOffer();
            Tap(Target(CardButton.Card, 0).Rect);
            Assert.AreNotEqual(CardStage.Offer, flow.Stage);
        }

        /// <summary>입력을 막는 동안 누른 것은 막기가 끝난 뒤 떼어도 눌리지 않는다. 누름과 뗌이 모두 막기가 끝난 뒤여야 한다.</summary>
        [UnityTest]
        public IEnumerator A_press_during_the_input_block_does_not_count_after_it_opens([Values(CardButton.Card, CardButton.Skip)] CardButton button)
        {
            _manualClock = true;
            yield return Build(3);
            for (var frame = 0; frame < MaxFrames && _screen.Flow == null; frame++) yield return null;
            var flow = _screen.Flow;
            Assert.IsNotNull(flow);
            yield return null;
            Assert.IsFalse(flow.InputOpen);
            var at = Center(Target(button, button == CardButton.Card ? 0 : -1).Rect);
            _screen.PointerDown(at);
            _clock += flow.Timings.Settled(flow.Cards.Count) + flow.Timings.InputBlockSeconds + 1f;
            yield return null;
            Assert.IsTrue(flow.InputOpen);
            _screen.PointerUp(at);
            Assert.AreEqual(CardStage.Offer, flow.Stage, "막는 동안 누른 카드는 고르지 않는다");
            Assert.IsFalse(flow.SkipArmed, "막는 동안 누른 건너뛰기는 눌리지 않는다");

            _screen.PointerDown(at);
            _screen.PointerUp(at);
            Assert.IsTrue(button == CardButton.Card ? flow.Stage != CardStage.Offer : flow.SkipArmed, "막기가 끝난 뒤 누르고 떼면 눌린다");
        }

        private static Vector2Int Center(RectInt rect) => new Vector2Int(rect.x + rect.width / 2, rect.y + rect.height / 2);

        // ---------------------------------------------------------------- 캡처

        private static string CaptureDir
        {
            get
            {
                var dir = Environment.GetEnvironmentVariable("DUNGEONGO2_CAPTURE_DIR");
                return string.IsNullOrWhiteSpace(dir) ? null : dir;
            }
        }

        private static readonly (string Name, int Width, int Height, int InsetTop, int InsetBottom)[] Devices =
        {
            ("1080x1920", 1080, 1920, 0, 0),
            ("540x960", 540, 960, 0, 0),
            ("1170x2532", 1170, 2532, 141, 102)
        };

        /// <summary>
        /// 확정 시안의 상태 8장(첫 3택, 레벨업·진화, 교체 필요, 교체 화면, 버릴 칸 고름, 고른 직후, 건너뛰기 한 번, 런 결과)을 기기 크기마다 찍는다.
        /// 찍는 동안 모든 자리가 보이는 캔버스 안에 있는지도 본다.
        /// </summary>
        [UnityTest]
        public IEnumerator Capture_the_design_states()
        {
            var states = new List<string>();
            _manualClock = true;

            IEnumerator Shoot(string name)
            {
                yield return null;
                states.Add(name);
                foreach (var device in Devices) Capture(device, name);
            }

            yield return Build(RunPlans.FindSeed(RunGoal.SkipAndReplace));
            var firstOffer = true;
            var sawElite = false;
            var sawReplace = false;
            while (_screen.RunResult == null)
            {
                yield return UntilOffer();
                if (_screen.RunResult != null) break;
                var flow = _screen.Flow;
                if (flow.Elite && !sawElite)
                {
                    yield return Shoot("9-elite");
                    sawElite = true;
                }

                if (firstOffer)
                {
                    yield return Shoot("1-offer");
                    Tap(Target(CardButton.Skip).Rect);
                    yield return Shoot("7-skip-armed");
                    var first = RunPlans.Next(_screen.Run, RunGoal.SkipAndReplace, true).Index;
                    Tap(Target(CardButton.Card, first).Rect);
                    Assert.AreEqual(CardStage.Picked, flow.Stage, "한 번 누른 건너뛰기는 카드를 누르면 풀리고 카드를 고른다");
                    yield return Shoot("6a-picked-flash");
                    _clock = flow.PickedAt + flow.Timings.FlashTravelSeconds;
                    yield return null;
                    Assert.IsTrue(flow.SlotLit, "번쩍임이 칸에 닿아 흰 테두리가 켜졌다");
                    yield return Shoot("6-picked");
                    firstOffer = false;
                    yield return UntilNextBattle();
                    continue;
                }

                var step = RunPlans.Next(_screen.Run, RunGoal.SkipAndReplace, true);
                if (flow.Cards[step.Index].Offer.NeedsReplace && !sawReplace) yield return Shoot("3-needs-replace");
                Tap(Target(CardButton.Card, step.Index).Rect);
                if (flow.Stage == CardStage.Replace)
                {
                    if (!sawReplace) yield return Shoot("4-replace");
                    else yield return null;
                    var slot = _screen.Run.Choices().First(choice => choice.Kind == RunChoiceKind.Replace).Index;
                    Tap(Target(CardButton.Slot, slot).Rect);
                    if (!sawReplace) yield return Shoot("5-replace-chosen");
                    else yield return null;
                    Tap(Target(CardButton.Replace).Rect);
                    sawReplace = true;
                }

                yield return UntilNextBattle();
            }

            yield return Shoot("8-run-result");
            DestroyScreen();

            yield return Build(RunPlans.FindSeed(RunGoal.Evolve));
            while (_screen.RunResult == null)
            {
                yield return UntilOffer();
                if (_screen.RunResult != null) break;
                var flow = _screen.Flow;
                var step = RunPlans.Next(_screen.Run, RunGoal.Evolve, true);
                if (flow.Cards[step.Index].Evolves)
                {
                    yield return Shoot("2-evolve");
                    Tap(Target(CardButton.Card, step.Index).Rect);
                    yield return Shoot("2b-evolve-picked");
                    break;
                }

                Tap(Target(CardButton.Card, step.Index).Rect);
                yield return UntilNextBattle();
            }

            Assert.That(states, Is.SupersetOf(new[] { "1-offer", "2-evolve", "3-needs-replace", "4-replace", "5-replace-chosen", "6-picked", "7-skip-armed", "8-run-result", "9-elite" }),
                string.Join(",", states));
        }

        private void Capture((string Name, int Width, int Height, int InsetTop, int InsetBottom) device, string state)
        {
            var (name, width, height, insetTop, insetBottom) = device;
            _screen.FitTo(width, height, new Rect(0, insetBottom, width, height - insetTop - insetBottom));
            var fit = _screen.Fit;
            var visible = fit.VisibleCanvas;
            foreach (var target in _screen.Painter.Targets)
            {
                Assert.IsTrue(target.Rect.xMin >= visible.xMin && target.Rect.xMax <= visible.xMax && target.Rect.yMin >= visible.yMin && target.Rect.yMax <= visible.yMax,
                    $"{state} {name}: {target.Button} {target.Rect} 가 보이는 캔버스 {visible} 밖이다");
            }

            var dir = CaptureDir;
            if (dir == null) return;
            _camera.orthographicSize = height / (float)fit.Zoom / 2f / PixelSnap.PixelsPerUnit;
            _camera.transform.position = new Vector3(0, fit.ShiftPx / (float)PixelSnap.PixelsPerUnit, -10);
            var target2 = new RenderTexture(width, height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB) { filterMode = FilterMode.Point };
            var image = new Texture2D(width, height, TextureFormat.RGBA32, false);
            var previous = RenderTexture.active;
            try
            {
                _camera.targetTexture = target2;
                _camera.Render();
                RenderTexture.active = target2;
                image.ReadPixels(new Rect(0, 0, width, height), 0, 0);
                image.Apply();
            }
            finally
            {
                _camera.targetTexture = null;
                RenderTexture.active = previous;
                Object.Destroy(target2);
            }

            var path = Path.Combine(dir, "card-screen", $"{state}-{name}.png");
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllBytes(path, image.EncodeToPNG());
            Object.Destroy(image);
        }
    }
}
