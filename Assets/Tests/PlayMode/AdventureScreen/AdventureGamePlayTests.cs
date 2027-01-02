using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using DungeonGO2.Adventure;
using DungeonGO2.AdventureScreen;
using DungeonGO2.Battle.View;
using DungeonGO2.Battle.View.Screen;
using DungeonGO2.CardScreen;
using DungeonGO2.Run;
using DungeonGO2.Save;
using DungeonGO2.Battle;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace DungeonGO2.Tests.PlayMode.AdventureScreen
{
    /// <summary>
    /// 게임(<see cref="AdventureGame"/>)을 실제 프레임으로 켜고 사람이 누르는 자리를 눌러 모험을 시작 화면부터 결과까지 한다.
    /// 판은 시험이 자동전투로 끝낸다(연출은 건너뛴다). 몬스터는 시험용 데이터라 승패가 지금 수치에 기대지 않는다.
    /// 같은 시드·같은 선택을 규칙에만 넣은 모험과 저장 바이트가 같은지, 차례마다 껐다 켜도 같은 차례에서 잇는지,
    /// 새 화면마다 입력 막기 동안 누른 것은 떼어도 고르지 않는지 본다.
    /// </summary>
    public sealed class AdventureGamePlayTests
    {
        private const int MaxSteps = 400;
        private const int Seed = 918273;

        private GameObject _root;
        private Camera _camera;
        private AdventureGame _game;
        private DungeonGO2.AdventureScreen.AdventureScreen _screen;
        private TestBattleHost _host;
        private MemoryStorage _storage;
        private float _clock;
        private int _nextSeed;
        private bool _strongBoss;
        /// <summary>화면에서 고른 것을 모험의 선택으로 적은 줄(규칙만 돌린 모험에 그대로 넣는다).</summary>
        private readonly List<AdventureChoice> _choices = new List<AdventureChoice>();
        /// <summary>들어간 방의 종류(갈림길에서 안 가 본 종류를 먼저 고른다).</summary>
        private readonly HashSet<RoomKind> _seen = new HashSet<RoomKind>();
        /// <summary>입력 막기를 확인한 화면 종류.</summary>
        private readonly HashSet<string> _blockChecked = new HashSet<string>();

        [SetUp]
        public void ResetState()
        {
            _storage = new MemoryStorage();
            _clock = 0;
            _nextSeed = Seed;
            _strongBoss = false;
            _choices.Clear();
            _seen.Clear();
            _blockChecked.Clear();
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            Quit();
            yield return null;
        }

        // ---------------------------------------------------------------- 켜고 끄기

        /// <summary>앱을 켠다. 저장소는 그대로다.</summary>
        private IEnumerator Launch()
        {
            _root = new GameObject("Adventure Game Test");
            _root.SetActive(false);
            _screen = _root.AddComponent<DungeonGO2.AdventureScreen.AdventureScreen>();
            _host = _root.AddComponent<TestBattleHost>();
            _game = _root.AddComponent<AdventureGame>();
            AdventureGameKit.Fill(_game, _screen);
            _game.battleHost = _host;
            _game.Storage = _storage;
            _game.NewSeed = () => _nextSeed++;
            var strong = _strongBoss;
            _game.EditFiles = files => AdventureGameKit.TestMonsters(files, strong);
            _screen.Clock = () => _clock;
            _camera = new GameObject("Adventure Game Camera").AddComponent<Camera>();
            _camera.orthographic = true;
            _camera.clearFlags = CameraClearFlags.SolidColor;
            _camera.backgroundColor = Palette.Outline;
            _camera.transform.position = new Vector3(0, 0, -10);
            _root.SetActive(true);
            yield return null;
            Assert.IsTrue(_game.ShowingStart, "켜면 시작 화면이다");
        }

        /// <summary>앱을 끈다(아무것도 저장하지 않고 없앤다).</summary>
        private void Quit()
        {
            if (_root != null) Object.DestroyImmediate(_root);
            if (_camera != null) Object.DestroyImmediate(_camera.gameObject);
            _root = null;
            _camera = null;
        }

        private IEnumerator Relaunch()
        {
            Quit();
            yield return null;
            yield return Launch();
        }

        // ---------------------------------------------------------------- 누르기

        private AdventureTarget Target(AdventureButton button, int index = -1)
        {
            var found = _screen.Painter.Targets.Where(target => target.Button == button && (index < 0 || target.Index == index)).ToArray();
            Assert.IsNotEmpty(found, $"{button} {index} 자리가 그려져 있지 않다 ({_screen.View?.GetType().Name})");
            return found[0];
        }

        private static Vector2Int Center(RectInt rect) => new Vector2Int(rect.x + rect.width / 2, rect.y + rect.height / 2);

        private void Tap(AdventureButton button, int index = -1) => _screen.Tap(Center(Target(button, index).Rect));

        private CardTarget CardTarget(CardButton button, int index = -1)
        {
            var found = _game.CardPainter.Targets.Where(target => target.Button == button && (index < 0 || target.Index == index)).ToArray();
            Assert.IsNotEmpty(found, $"카드 화면의 {button} {index} 자리가 그려져 있지 않다");
            return found[0];
        }

        private void CardTap(CardButton button, int index = -1) => _game.CardTap(Center(CardTarget(button, index).Rect));

        private IEnumerator Frames(float seconds = 0f, int frames = 2)
        {
            _clock += seconds;
            for (var i = 0; i < frames; i++) yield return null;
        }

        private IEnumerator PastBlock() => Frames(_screen.timings.InputBlockSeconds + 0.01f);

        /// <summary>
        /// 새 화면이 뜬 직후(입력 막기 동안) 누를 자리를 눌러 두고, 막기가 끝난 뒤 뗀다. 아무것도 고르지 않아야 한다.
        /// 화면 종류마다 한 번 본다.
        /// </summary>
        private IEnumerator CheckInputBlock(string name, AdventureButton button, int index = -1)
        {
            if (!_blockChecked.Add(name)) yield break;
            // 막기가 이미 끝났으면 같은 화면을 새로 띄워 막기를 다시 시작한다.
            if (_screen.Ui.AcceptsInput(_clock)) _screen.Show(_screen.View);
            yield return null;
            var before = _game.Adventure == null ? null : AdventureGameKit.Bytes(_game.Adventure);
            var view = _screen.View;
            var at = Center(Target(button, index).Rect);
            _screen.PointerDown(at);
            yield return PastBlock();
            _screen.PointerUp(at);
            yield return Frames(1f);
            Assert.IsTrue(_screen.Ui.AcceptsInput(_clock), $"{name}: 막기가 끝났다");
            Assert.AreSame(view, _screen.View, $"{name}: 막는 동안 누른 것을 떼어도 화면이 바뀌지 않는다");
            Assert.IsFalse(_screen.Ui.Busy || _screen.Ui.ConfirmOpen || _screen.Ui.TrainOpen, $"{name}: 막는 동안 누른 것을 떼어도 고르지 않는다");
            if (before != null) Assert.AreEqual(before, AdventureGameKit.Bytes(_game.Adventure), $"{name}: 모험이 그대로다");
        }

        // ---------------------------------------------------------------- 한 차례

        /// <summary>갈림길의 문 가운데 안 가 본 종류를 먼저(이벤트, 보물, 쉼터, 엘리트, 전투 순).</summary>
        private int PickDoor(CrossroadView view)
        {
            var order = new[] { DoorKind.Event, DoorKind.Treasure, DoorKind.Rest, DoorKind.Elite, DoorKind.Battle, DoorKind.Boss };
            var kinds = view.Doors.Select(door => door.Kind).ToList();
            foreach (var kind in order)
            {
                var i = kinds.IndexOf(kind);
                if (i >= 0 && !_seen.Contains(RoomOf(kind))) return i;
            }

            return 0;
        }

        private static RoomKind RoomOf(DoorKind kind) => (RoomKind)Enum.Parse(typeof(RoomKind), kind.ToString());

        /// <summary>지금 차례를 사람처럼 한 번 고른다. 결과 창이면 아무것도 하지 않고 false.</summary>
        private IEnumerator Step(Action<bool> done = null)
        {
            var a = _game.Adventure;
            if (_game.InBattle)
            {
                Assert.IsTrue(_host.Waiting, "판이 시작됐다");
                _seen.Add(a.Room.Kind);
                var coins = a.Coins;
                var reward = _host.Reward;
                _host.Resolve();
                yield return Frames();
                if (a.Phase != AdventurePhase.Lost)
                    Assert.AreEqual(a.Coins - coins, reward, "전투 승리 창의 코인은 모험이 실제로 준 코인이다");
                done?.Invoke(true);
                yield break;
            }

            if (_game.Flow != null)
            {
                yield return CardStep();
                done?.Invoke(true);
                yield break;
            }

            if (!_screen.Ui.AcceptsInput(_clock)) yield return PastBlock();
            TextLayoutCheck.AssertClean(_screen.Painter.Painter,
                _screen.Painter.TargetBoxes, _screen.Painter.WallCaps,
                _screen.View?.GetType().Name);
            switch (_screen.View)
            {
                case StartView start:
                    yield return CheckInputBlock("start", AdventureButton.NewRun);
                    if (start.HasRun) Tap(AdventureButton.ContinueRun);
                    else Tap(AdventureButton.NewRun);
                    break;
                case CrossroadView cross:
                    yield return CheckInputBlock("crossroad", AdventureButton.Door, 0);
                    var door = PickDoor(cross);
                    _seen.Add(RoomOf(cross.Doors[door].Kind));
                    _choices.Add(AdventureChoice.Door(door));
                    Tap(AdventureButton.Door, door);
                    break;
                case EventView ev when ev.Result != null:
                    yield return CheckInputBlock("event_result", AdventureButton.Continue);
                    _choices.Add(AdventureChoice.Continue);
                    Tap(AdventureButton.Continue);
                    break;
                case EventView ev:
                    yield return CheckInputBlock("event", AdventureButton.Option, 0);
                    var option = Enumerable.Range(0, ev.Options.Count).First(i => ev.Options[i].Enabled);
                    _choices.Add(AdventureChoice.EventOption(option));
                    Tap(AdventureButton.Option, option);
                    break;
                case CampView camp when camp.IsRest:
                    yield return CheckInputBlock("rest", AdventureButton.First);
                    if (camp.Second.Enabled)
                    {
                        Tap(AdventureButton.Second);
                        yield return PastBlock();
                        Assert.IsTrue(_screen.Ui.TrainOpen, "단련 목록이 열린다");
                        TextLayoutCheck.AssertClean(_screen.Painter.Painter,
                            _screen.Painter.TargetBoxes, _screen.Painter.WallCaps,
                            "train");
                        var row = Target(AdventureButton.TrainRow).Index;
                        _choices.Add(AdventureChoice.Train(AdventureViewBuilder.TrainOrder(a)[row].Order));
                        Tap(AdventureButton.TrainRow, row);
                    }
                    else
                    {
                        _choices.Add(AdventureChoice.RestHeal);
                        Tap(AdventureButton.First);
                    }

                    break;
                case CampView _:
                    yield return CheckInputBlock("treasure", AdventureButton.First);
                    _choices.Add(AdventureChoice.TakeCoins);
                    Tap(AdventureButton.First);
                    break;
                case RelicPickView _:
                    yield return CheckInputBlock("relic", AdventureButton.RelicCard, 0);
                    _choices.Add(AdventureChoice.Relic(0));
                    Tap(AdventureButton.RelicCard, 0);
                    break;
                case AdventureResultView _:
                    yield return CheckInputBlock("result", AdventureButton.Home);
                    done?.Invoke(false);
                    yield break;
                default:
                    Assert.Fail("모르는 화면: " + _screen.View);
                    break;
            }

            yield return Frames(1f, 3);
            done?.Invoke(true);
        }

        /// <summary>카드 3택에서 첫 카드를 고른다. 칸이 차 교체가 뜨면 버릴 수 있는 첫 칸을 버린다.</summary>
        private IEnumerator CardStep()
        {
            var flow = _game.Flow;
            if (_blockChecked.Add("cards"))
            {
                yield return null;
                var at = Center(CardTarget(CardButton.Card, 0).Rect);
                _game.CardDown(at);
                yield return UntilCardsOpen(flow);
                _game.CardUp(at);
                yield return null;
                Assert.AreSame(flow, _game.Flow, "막는 동안 누른 카드를 떼어도 고르지 않는다");
                Assert.AreEqual(CardStage.Offer, flow.Stage, "막는 동안 누른 카드를 떼어도 고르지 않는다");
            }

            yield return UntilCardsOpen(flow);
            CheckCardText(flow.Elite ? "cards_elite" : "cards");
            CardTap(CardButton.Card, 0);
            _choices.Add(AdventureChoice.Pick(0));
            yield return null;
            if (flow.Stage == CardStage.Replace)
            {
                CheckCardText("cards_replace");
                var slot = _game.CardPainter.Targets.Where(target => target.Button == CardButton.Slot).Select(target => target.Index).First(flow.Run.CanReplace);
                CardTap(CardButton.Slot, slot);
                yield return null;
                CheckCardText("cards_replace_chosen");
                CardTap(CardButton.Replace);
                _choices.Add(AdventureChoice.Replace(slot));
            }

            yield return null;
            CheckCardText("cards_picked");

            for (var i = 0; i < 200 && _game.Flow == flow; i++)
            {
                _clock += 0.05f;
                yield return null;
            }

            Assert.AreNotSame(flow, _game.Flow, "고른 뒤 카드 화면이 닫힌다");
        }

        /// <summary>카드 화면의 글자끼리, 글자와 누를 자리가 겹치지 않는다.</summary>
        private void CheckCardText(string state) =>
            TextLayoutCheck.AssertClean(_game.CardPainter.Painter, _game.CardPainter.TargetBoxes, Enumerable.Empty<DrawnBox>(), state);

        private IEnumerator UntilCardsOpen(CardFlow flow)
        {
            for (var i = 0; i < 200 && !flow.InputOpen; i++)
            {
                _clock += 0.05f;
                yield return null;
            }

            Assert.IsTrue(flow.InputOpen, "카드 화면이 누름을 받는다");
        }

        /// <summary>결과 창이 뜰 때까지 한 차례씩 고른다. onTurn 은 차례마다(고르기 전에) 부른다.</summary>
        private IEnumerator PlayToResult(Func<IEnumerator> onTurn = null)
        {
            for (var step = 0; step < MaxSteps; step++)
            {
                if (onTurn != null) yield return onTurn();
                var more = true;
                yield return Step(value => more = value);
                if (!more) yield break;
            }

            Assert.Fail("모험이 끝나지 않았다: " + AdventureGameKit.Describe(_game.Adventure));
        }

        /// <summary>화면으로 한 모험과, 같은 시드·같은 선택을 규칙에만 넣은 모험이 같다.</summary>
        private void AssertSameAsRulesOnly()
        {
            var a = _game.Adventure;
            var rules = AdventureGameKit.RulesOnly(_game.Data, a.State.Start, a.RunSeed, _choices, a.State.Challenge);
            Assert.AreEqual(AdventureGameKit.Bytes(rules), AdventureGameKit.Bytes(a), "화면으로 한 모험과 규칙만 돌린 모험의 저장이 같다");
        }

        // ---------------------------------------------------------------- 시험

        [UnityTest]
        public IEnumerator Wins_the_fifteen_rooms_through_the_screen()
        {
            yield return Launch();
            yield return PlayToResult();
            var a = _game.Adventure;
            Assert.AreEqual(AdventurePhase.Won, a.Phase, AdventureGameKit.Describe(a));
            Assert.AreEqual(a.Chapter.RoomCount, a.Rooms.Count, "15방을 모두 지났다");
            var result = (AdventureResultView)_screen.View;
            Assert.IsTrue(result.Won);
            Assert.AreEqual(15, result.RoomsGone);
            StringAssert.EndsWith("쓰러뜨렸다", result.Line);
            CollectionAssert.IsSupersetOf(_seen, new[] { RoomKind.Battle, RoomKind.Elite, RoomKind.Boss }, "전투, 엘리트, 보스 방을 지났다");
            AssertSameAsRulesOnly();

            Tap(AdventureButton.Home);
            yield return Frames(1f, 3);
            Assert.IsTrue(_game.ShowingStart, "결과를 닫으면 시작 화면이다");
            Assert.IsNull(_game.Adventure, "모험을 비운다");
            Assert.IsNull(_game.Saved.Run, "저장에서도 모험을 비운다");
            Assert.IsFalse(((StartView)_screen.View).HasRun, "이어하기가 없다");
            yield return Relaunch();
            Assert.IsFalse(((StartView)_screen.View).HasRun, "다시 켜도 이어하기가 없다");
        }

        /// <summary>
        /// 보통으로 이기면 도전 1단계가 열리고 결과 창이 알린다. 결과 창에서 껐다 켜도 기록이 빠지거나 두 번 되지 않는다.
        /// 열린 1단계를 시작 화면에서 골라 이기면 2단계가 열린다. 모험 중 막대와 이어하기에 단계가 보인다.
        /// </summary>
        [UnityTest]
        public IEnumerator Winning_opens_the_next_challenge_once_and_the_start_screen_picks_it()
        {
            yield return Launch();
            var start = (StartView)_screen.View;
            Assert.IsTrue(start.ChallengeLocked, "깬 적이 없으면 도전 단계가 잠겨 있다");
            Assert.IsFalse(_screen.Painter.Targets.Any(target => target.Button == AdventureButton.ChallengePicker), "잠긴 자리는 누를 수 없다");
            yield return PlayToResult();
            Assert.AreEqual(AdventurePhase.Won, _game.Adventure.Phase, AdventureGameKit.Describe(_game.Adventure));
            var chapter = _game.Data.Chapter.Id;
            Assert.AreEqual(0, _game.Saved.Progress.ClearedOf(chapter), "보통을 깼다고 적는다");
            Assert.AreEqual("도전 1단계가 열렸다!", ((AdventureResultView)_screen.View).Opened);

            yield return Relaunch();
            yield return PastBlock();
            Tap(AdventureButton.ContinueRun);
            yield return Frames(1f, 3);
            var again = (AdventureResultView)_screen.View;
            Assert.AreEqual("도전 1단계가 열렸다!", again.Opened, "껐다 켜도 결과 창의 알림이 그대로다");
            Assert.AreEqual(0, _game.Saved.Progress.ClearedOf(chapter), "두 번 적지 않는다");
            yield return PastBlock();
            Tap(AdventureButton.Home);
            yield return Frames(1f, 3);
            Assert.AreEqual(0, _game.Saved.Progress.ClearedOf(chapter), "결과를 닫아도 기록이 남는다");
            Assert.IsTrue(_game.ShowingStart, "결과를 닫으면 시작 화면이다");
            Assert.IsNull(_game.Saved.Run, "결과를 닫으면 모험을 비운다");

            yield return Relaunch();
            start = (StartView)_screen.View;
            Assert.IsFalse(start.HasRun, "이어할 모험이 없다");
            Assert.AreEqual(1, start.OpenUpTo, "1단계까지 고를 수 있다");
            yield return PastBlock();
            Tap(AdventureButton.ChallengePicker);
            yield return PastBlock();
            TextLayoutCheck.AssertClean(_screen.Painter.Painter, _screen.Painter.TargetBoxes, _screen.Painter.WallCaps, "challenge_list");
            Tap(AdventureButton.ChallengeRow, 1);
            Assert.AreEqual(1, _screen.Ui.Challenge, "열린 줄을 누르면 그 단계를 고른다");
            Tap(AdventureButton.ChallengeDone);
            yield return PastBlock();
            Assert.IsFalse(_screen.Ui.ChallengeListOpen, "정하기를 누르면 창이 닫힌다");
            Assert.AreEqual(1, _screen.Ui.Challenge, "창을 닫아도 고른 단계가 남는다");
            _choices.Clear();
            var picks = new List<AdventurePick>();
            _screen.Picked += picks.Add;
            Tap(AdventureButton.NewRun);
            yield return Frames(1f, 3);
            _screen.Picked -= picks.Add;
            Assert.IsFalse(_screen.Ui.ConfirmOpen, "이어할 모험이 없으면 확인 창 없이 시작한다");
            CollectionAssert.AreEqual(new[] { new AdventurePick(PickKind.NewRun, 1) }, picks, "새로 시작은 고른 단계를 넘긴다");
            Assert.AreEqual(1, _game.Adventure.State.Challenge, "고른 단계로 시작한다");
            Assert.AreEqual(1, _game.Saved.Run.Adventure.Challenge, "단계를 저장한다");

            yield return Relaunch();
            Assert.AreEqual(1, ((StartView)_screen.View).RunChallenge, "이어하기에 단계가 보인다");
            yield return PastBlock();
            Tap(AdventureButton.ContinueRun);
            yield return Frames(1f, 3);
            yield return PlayToResult(() => CheckBar(1));
            Assert.AreEqual(AdventurePhase.Won, _game.Adventure.Phase, AdventureGameKit.Describe(_game.Adventure));
            AssertSameAsRulesOnly();
            var result = (AdventureResultView)_screen.View;
            Assert.AreEqual(1, result.Challenge);
            Assert.AreEqual("도전 2단계가 열렸다!", result.Opened);
            Assert.AreEqual(1, _game.Saved.Progress.ClearedOf(chapter));
        }

        /// <summary>런 막대가 보이는 화면이면 막대의 단계가 모험의 단계다.</summary>
        private IEnumerator CheckBar(int challenge)
        {
            var bar = _screen.View switch
            {
                CrossroadView cross => cross.Bar,
                EventView ev => ev.Bar,
                CampView camp => camp.Bar,
                _ => null
            };
            if (bar != null) Assert.AreEqual(challenge, bar.Challenge, "모험 중 막대에 단계가 보인다");
            yield break;
        }

        [UnityTest]
        public IEnumerator Loses_at_the_boss_through_the_screen()
        {
            _strongBoss = true;
            yield return Launch();
            yield return PlayToResult();
            var a = _game.Adventure;
            Assert.AreEqual(AdventurePhase.Lost, a.Phase, AdventureGameKit.Describe(a));
            Assert.AreEqual(a.Chapter.RoomCount, a.Rooms.Count, "보스 방까지 갔다");
            var result = (AdventureResultView)_screen.View;
            Assert.IsFalse(result.Won);
            Assert.AreEqual(15, result.RoomsGone);
            StringAssert.StartsWith("스테이지 3 · 방 5 에서 ", result.Line);
            StringAssert.EndsWith("에게 쓰러졌다", result.Line);
            AssertSameAsRulesOnly();

            Tap(AdventureButton.Home);
            yield return Frames(1f, 3);
            Assert.IsTrue(_game.ShowingStart);
            Assert.IsNull(_game.Saved.Run, "진 모험도 결과를 닫으면 비운다");
        }

        [UnityTest]
        public IEnumerator Quits_and_relaunches_at_every_turn_and_goes_on_from_the_same_turn()
        {
            yield return Launch();
            var relaunches = 0;
            yield return PlayToResult(() => RelaunchHere(() => relaunches++));
            var a = _game.Adventure;
            Assert.AreEqual(AdventurePhase.Won, a.Phase, AdventureGameKit.Describe(a));
            Assert.Greater(relaunches, 25, "차례마다 껐다 켰다");
            AssertSameAsRulesOnly();
        }

        /// <summary>모험 중이면 지금 차례의 저장 바이트를 적고, 껐다 켜서 이어하기를 누른 뒤 같은 차례인지 본다.</summary>
        private IEnumerator RelaunchHere(Action counted)
        {
            if (_game.Adventure == null || _game.ShowingStart) yield break;
            var before = AdventureGameKit.Bytes(_game.Adventure);
            var phase = _game.Adventure.Phase;
            yield return Relaunch();
            var start = (StartView)_screen.View;
            Assert.IsTrue(start.HasRun, "이어할 모험이 있다");
            yield return PastBlock();
            Tap(AdventureButton.ContinueRun);
            yield return Frames(1f, 3);
            Assert.IsFalse(_game.ShowingStart);
            Assert.AreEqual(phase, _game.Adventure.Phase, "같은 차례다");
            Assert.AreEqual(before, AdventureGameKit.Bytes(_game.Adventure), "같은 차례에서 잇는다");
            counted();
        }

        /// <summary>결과 창이 떠 있을 때(계속을 누르기 전) 껐다 켜서 이어하기를 누른다. 판은 다시 하지 않는다.</summary>
        private IEnumerator RelaunchAtTheBattleResult(Func<AdventureSession, bool> isThisBattle)
        {
            for (var step = 0; step < MaxSteps && !(_game.InBattle && isThisBattle(_game.Adventure)); step++) yield return Step();
            Assert.IsTrue(_game.InBattle, "판에 닿았다");
            _host.Decide();
            yield return Frames();
            Assert.AreNotEqual(AdventurePhase.Battle, _game.Adventure.Phase, "승패가 나면 결과 창을 닫기 전에 모험에 넣는다");
            var decided = AdventureGameKit.Bytes(_game.Adventure);
            yield return Relaunch();
            Assert.IsTrue(((StartView)_screen.View).HasRun, "이어할 모험이 있다");
            yield return PastBlock();
            Tap(AdventureButton.ContinueRun);
            yield return Frames(1f, 3);
            Assert.IsFalse(_game.InBattle, "끝난 판을 다시 하지 않는다");
            Assert.AreEqual(0, _host.Played, "판을 다시 시작하지 않는다");
            Assert.AreEqual(decided, AdventureGameKit.Bytes(_game.Adventure), "판이 끝난 다음 차례에서 잇는다");
        }

        [UnityTest]
        public IEnumerator Quitting_at_a_won_battle_result_goes_on_from_the_next_turn()
        {
            yield return Launch();
            yield return RelaunchAtTheBattleResult(a => true);
            Assert.IsNotNull(_game.Flow, "이긴 판 다음의 카드 3택이다");
            yield return PlayToResult();
            Assert.AreEqual(AdventurePhase.Won, _game.Adventure.Phase, AdventureGameKit.Describe(_game.Adventure));
        }

        [UnityTest]
        public IEnumerator Quitting_at_a_lost_battle_result_goes_on_to_the_lost_result()
        {
            _strongBoss = true;
            yield return Launch();
            yield return RelaunchAtTheBattleResult(a => a.Room.Kind == RoomKind.Boss);
            Assert.AreEqual(AdventurePhase.Lost, _game.Adventure.Phase);
            Assert.IsInstanceOf<AdventureResultView>(_screen.View, "진 모험의 결과 창이다");
            Assert.IsFalse(((AdventureResultView)_screen.View).Won);
        }

        [UnityTest]
        public IEnumerator Quitting_in_the_middle_of_a_battle_plays_it_again()
        {
            yield return Launch();
            for (var step = 0; step < MaxSteps && !_game.InBattle; step++) yield return Step();
            var before = AdventureGameKit.Bytes(_game.Adventure);
            yield return Relaunch();
            yield return PastBlock();
            Tap(AdventureButton.ContinueRun);
            yield return Frames(1f, 3);
            Assert.IsTrue(_game.InBattle, "싸우던 판을 처음부터 한다");
            Assert.AreEqual(1, _host.Played);
            Assert.AreEqual(before, AdventureGameKit.Bytes(_game.Adventure));
        }

        /// <summary>지금 3택에서 고르면 칸이 차 교체 화면이 뜨는 자리. 없으면 null.</summary>
        private int? ReplacingPick()
        {
            var a = _game.Adventure;
            for (var i = 0; i < a.Offer.AugmentIds.Count; i++)
            {
                var copy = AdventureSession.Restore(_game.Data, a.State);
                if (copy.Submit(AdventureChoice.Pick(i)) && copy.Phase == AdventurePhase.Replace) return i;
            }

            return null;
        }

        /// <summary>지금 3택에서 고르면 찬 스킬 칸이 가장 많아지는 자리.</summary>
        private int FillingPick()
        {
            var a = _game.Adventure;
            return Enumerable.Range(0, a.Offer.AugmentIds.Count).OrderByDescending(i =>
            {
                var copy = AdventureSession.Restore(_game.Data, a.State);
                return copy.Submit(AdventureChoice.Pick(i)) ? copy.Hand.Count(card => card.SlotIndex.HasValue) : -1;
            }).First();
        }

        [UnityTest]
        public IEnumerator Quitting_at_the_replace_screen_goes_on_holding_the_picked_card()
        {
            yield return Launch();
            int? pick = null;
            for (var step = 0; step < MaxSteps && _game.Adventure?.Phase != AdventurePhase.Won; step++)
            {
                if (_game.Flow == null)
                {
                    yield return Step();
                    continue;
                }

                if ((pick = ReplacingPick()).HasValue) break;
                // 칸이 빨리 차도록 새 능동 스킬을 먼저 고른다.
                var offers = _game.Flow;
                yield return UntilCardsOpen(offers);
                CardTap(CardButton.Card, FillingPick());
                for (var i = 0; i < 200 && _game.Flow == offers; i++)
                {
                    _clock += 0.05f;
                    yield return null;
                }
            }

            Assert.IsTrue(pick.HasValue, "고르면 교체 화면이 뜨는 3택에 닿았다");
            var flow = _game.Flow;
            yield return UntilCardsOpen(flow);
            CardTap(CardButton.Card, pick.Value);
            yield return null;
            Assert.AreEqual(CardStage.Replace, flow.Stage, "교체 화면이다");
            var replacing = AdventureGameKit.Bytes(_game.Adventure);
            Assert.AreEqual(AdventurePhase.Replace, _game.Adventure.Phase);

            yield return Relaunch();
            yield return PastBlock();
            Tap(AdventureButton.ContinueRun);
            yield return Frames(1f, 3);
            Assert.AreEqual(replacing, AdventureGameKit.Bytes(_game.Adventure), "교체 차례에서 잇는다");
            Assert.IsNotNull(_game.Flow, "카드 화면이다");
            Assert.AreEqual(CardStage.Replace, _game.Flow.Stage, "교체 화면에서 시작한다");
            Assert.AreEqual(pick, _game.Flow.Picked, "고른 카드를 든 채다");
            CheckCardText("cards_replace_resumed");

            CardTap(CardButton.Cancel);
            yield return null;
            Assert.AreEqual(CardStage.Offer, _game.Flow.Stage, "취소하면 3택으로 돌아간다");
            Assert.AreEqual(AdventurePhase.Offer, _game.Adventure.Phase);
            yield return UntilCardsOpen(_game.Flow);
            CardTap(CardButton.Card, pick.Value);
            yield return null;
            var slot = _game.CardPainter.Targets.Where(target => target.Button == CardButton.Slot).Select(target => target.Index).First(_game.Flow.Run.CanReplace);
            CardTap(CardButton.Slot, slot);
            yield return null;
            CardTap(CardButton.Replace);
            yield return null;
            Assert.AreEqual(CardStage.Picked, _game.Flow.Stage, "교체했다");
            var replaced = AdventureGameKit.Bytes(_game.Adventure);
            yield return Relaunch();
            yield return PastBlock();
            Tap(AdventureButton.ContinueRun);
            yield return Frames(1f, 3);
            Assert.AreEqual(replaced, AdventureGameKit.Bytes(_game.Adventure), "교체한 것이 남는다");
        }

        [UnityTest]
        public IEnumerator First_save_owns_the_start_party_and_settings_come_back()
        {
            yield return Launch();
            var plan = RunPlan.Read(_game.runPlan.bytes).Start;
            Assert.AreEqual(plan.CharacterId, _game.Saved.Characters.SelectedId, "처음이면 시작 캐릭터를 가진다");
            CollectionAssert.AreEqual(plan.PetIds, _game.Saved.Pets.Slots.Take(plan.PetIds.Count), "처음이면 시작 펫을 장착한다");
            Assert.Greater(_storage.Files.Count, 0, "처음 만든 저장을 쓴다");

            _host.Change(3, true);
            yield return Relaunch();
            Assert.AreEqual((3, true), _host.Used, "배속과 자동전투를 되살린다");
            yield return PastBlock();
            Tap(AdventureButton.NewRun);
            yield return Frames(1f, 3);
            Assert.IsTrue(_game.InBattle, "첫 방은 전투다");
            Assert.AreEqual((3, true), _host.Used, "판에도 같은 설정을 쓴다");
        }

        [UnityTest]
        public IEnumerator New_run_with_a_run_in_progress_asks_to_give_up()
        {
            yield return Launch();
            yield return Step();
            yield return Step();
            var first = _game.Adventure.RunSeed;
            yield return Relaunch();
            yield return PastBlock();
            Tap(AdventureButton.NewRun);
            yield return null;
            Assert.IsTrue(_screen.Ui.ConfirmOpen, "포기 확인 창이 뜬다");
            Assert.AreEqual(first, _game.Adventure.RunSeed, "확인 전에는 모험이 그대로다");
            yield return PastBlock();
            Tap(AdventureButton.ConfirmCancel);
            yield return PastBlock();
            Assert.IsFalse(_screen.Ui.ConfirmOpen);
            Assert.IsTrue(_game.ShowingStart, "취소하면 시작 화면 그대로다");
            Tap(AdventureButton.NewRun);
            yield return PastBlock();
            Tap(AdventureButton.ConfirmGiveUp);
            yield return Frames(1f, 3);
            Assert.AreNotEqual(first, _game.Adventure.RunSeed, "새 모험이다");
            Assert.AreEqual(0, _game.Adventure.Depth, "처음 방이다");
            Assert.AreEqual(_game.Adventure.RunSeed, _game.Saved.Run.Adventure.RunSeed, "새 모험을 저장했다");
        }

        [UnityTest]
        public IEnumerator Save_failure_shows_a_band_and_does_not_stop_the_game()
        {
            yield return Launch();
            yield return Step();
            _storage.Fail = true;
            var depth = _game.Adventure.Depth;
            yield return Step();
            Assert.IsFalse(_game.LastSave != null && _game.LastSave.Succeeded, "저장이 실패했다");
            Assert.AreEqual(AdventureGame.SaveFailedText, _screen.Warning, "띠로 알린다");
            yield return Step();
            yield return Step();
            Assert.Greater(_game.Adventure.Rooms.Count, depth, "게임은 이어진다");
            _storage.Fail = false;
            yield return Step();
            Assert.IsTrue(_game.LastSave.Succeeded, "다음 차례에 다시 저장한다");
            yield return Frames(_game.warningSeconds + 0.1f, 3);
            Assert.IsNull(_screen.Warning, "띠는 잠시 뒤 사라진다");
        }

        [UnityTest]
        public IEnumerator A_picked_card_is_saved_before_its_animation_ends()
        {
            yield return Launch();
            for (var step = 0; step < MaxSteps && _game.Flow == null; step++) yield return Step();
            var flow = _game.Flow;
            Assert.IsNotNull(flow, "3택에 닿았다");
            yield return UntilCardsOpen(flow);
            CardTap(CardButton.Card, 0);
            yield return null;
            Assume.That(flow.Stage, Is.EqualTo(CardStage.Picked), "교체 없이 골랐다");
            var picked = AdventureGameKit.Bytes(_game.Adventure);
            yield return Relaunch();
            yield return PastBlock();
            Tap(AdventureButton.ContinueRun);
            yield return Frames(1f, 3);
            Assert.AreEqual(picked, AdventureGameKit.Bytes(_game.Adventure), "연출이 끝나기 전에 꺼도 고른 카드가 남는다");
        }

        [UnityTest]
        public IEnumerator The_save_failure_band_is_drawn_above_the_card_screen()
        {
            yield return Launch();
            for (var step = 0; step < MaxSteps && _game.Flow == null; step++)
            {
                if (_game.InBattle && _host.Waiting) _storage.Fail = true;
                yield return Step();
            }

            Assert.IsNotNull(_game.Flow, "3택에 닿았다");
            yield return Frames();
            Assert.AreEqual(AdventureGame.SaveFailedText, _screen.Warning, "띠가 떠 있다");
            var band = _root.transform.Find("Adventure Canvas").GetComponentsInChildren<SpriteRenderer>().Where(r => r.enabled).ToList();
            var cards = _root.transform.Find("Card Canvas").GetComponentsInChildren<SpriteRenderer>().Where(r => r.enabled).ToList();
            Assert.IsNotEmpty(band, "띠를 그렸다");
            Assert.IsNotEmpty(cards, "카드 화면을 그렸다");
            Assert.Greater(band.Min(r => r.sortingOrder), cards.Max(r => r.sortingOrder), "띠가 카드 화면 위에 그려진다");
        }

        [UnityTest]
        public IEnumerator An_old_save_without_a_selection_keeps_what_it_owns()
        {
            var data = AdventureGameKit.ReadData();
            var owned = new CharacterCollection(new[] { new KeyValuePair<string, int>("char_knight", 7) }, null);
            var pets = new PetCollection(new[] { new OwnedPet("pet_moss", 4, 1) }, new string[DungeonGO2.Battle.BattleSetup.MaxCompanions]);
            AdventureGameKit.Seed(_storage, data, SaveData.Empty.WithCharacters(owned).WithPets(pets));
            yield return Launch();
            Assert.AreEqual(7, _game.Saved.Characters.Owned["char_knight"], "가진 캐릭터의 레벨이 그대로다");
            Assert.AreEqual("char_knight", _game.Saved.Characters.SelectedId, "가진 캐릭터를 고른다");
            Assert.AreEqual(4, _game.Saved.Pets.Owned.Single(p => p.PetId == "pet_moss").Level, "가진 펫이 그대로다");
        }

        [UnityTest]
        public IEnumerator A_save_naming_things_the_game_no_longer_has_still_starts()
        {
            var data = AdventureGameKit.ReadData();
            var owned = new CharacterCollection(new[] { new KeyValuePair<string, int>("char_gone", 3) }, "char_gone");
            var pets = new PetCollection(new[] { new OwnedPet("pet_gone", 1, 0) }, new[] { "pet_gone", null, null });
            AdventureGameKit.Seed(_storage, data, SaveData.Empty.WithCharacters(owned).WithPets(pets));
            yield return Launch();
            yield return PastBlock();
            Tap(AdventureButton.NewRun);
            yield return Frames(1f, 3);
            Assert.IsNotNull(_game.Adventure, "새 모험을 시작한다");
            Assert.IsTrue(_game.InBattle, "첫 방으로 간다");
        }

        [UnityTest]
        public IEnumerator Turning_the_phone_on_the_card_screen_refits_the_taps()
        {
            yield return Launch();
            var size = new Vector2Int(1080, 1920);
            var safe = new Rect(0, 0, 1080, 1920);
            _screen.Device = () => (size, safe);
            for (var step = 0; step < MaxSteps && _game.Flow == null; step++) yield return Step();
            Assert.IsNotNull(_game.Flow, "3택에 닿았다");
            yield return null;
            size = new Vector2Int(1920, 1080);
            safe = new Rect(0, 0, 1920, 1080);
            yield return null;
            yield return null;
            var expected = ScreenFit.For(size.x, size.y, safe);
            Assert.AreEqual(expected.ToString(), _screen.Fit.ToString(), "카드 화면에서 폰을 돌리면 터치를 새 화면에 맞춘다");
        }
    }
}
