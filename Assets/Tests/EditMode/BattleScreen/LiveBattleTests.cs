using System;
using System.Collections.Generic;
using System.Linq;
using DungeonGO2.Battle;
using DungeonGO2.Battle.Data;
using DungeonGO2.Battle.Playback;
using DungeonGO2.Tests.EditMode.Battle;
using DungeonGO2.Tests.EditMode.BattlePlayback;
using NUnit.Framework;

namespace DungeonGO2.Tests.EditMode.BattleScreen
{
    /// <summary>
    /// 버튼으로 하는 전투(LiveBattle)가 규칙만 돌린 전투와 같은지, 토막과 HUD 값이 재생을 앞지르지 않는지 본다.
    /// </summary>
    public class LiveBattleTests
    {
        internal static readonly string[] BattleFiles =
        {
            "sample-battle.json", "boss-battle.json", "stat-battle.json", "damage-battle.json",
            "target-battle.json", "skill-battle.json", "status-battle.json"
        };

        private static readonly int[] Seeds = { 918273, 1, 42, 777 };

        private static BattleDataReader _reader;

        internal static BattleDataReader Reader =>
            _reader ?? (_reader = new BattleDataReader(BattleDataFile.Bytes("skills.json"), BattleDataFile.Bytes("statuses.json"),
                BattleDataFile.Bytes("battle-config.json")));

        /// <summary>판 파일을 읽는다. 읽기는 자동전투로 시작하게 만들지만, 화면처럼 직접 조작으로 시작한다.</summary>
        internal static BattleSetup Setup(string file, int seed)
        {
            var setup = Reader.Battle(BattleDataFile.Bytes(file), seed);
            setup.AutoBattle = false;
            return setup;
        }

        private static IEnumerable<TestCaseData> Cases() =>
            from file in BattleFiles from seed in Seeds select new TestCaseData(file, seed).SetName($"{file} seed {seed}");

        /// <summary>한 판 안에서 넣은 입력. Step 은 그 전에 부른 진행 횟수다.</summary>
        internal sealed class Input
        {
            public int Step;
            public string Kind;
            public int Value;

            public override string ToString() => $"{Step}:{Kind}:{Value}";
        }

        /// <summary>
        /// 사람이 하듯이 버튼을 누른다. 입력을 기다리면 살아 있는 적을 돌아가며 탭하고, 쓸 수 있는 스킬과 일반 공격을 번갈아 낸다.
        /// 코스트가 모자란 스킬을 먼저 눌러 거절되는 것도 섞는다. 몇 턴째에 자동전투를 켰다가 다시 끈다.
        /// </summary>
        internal static (LiveBattle Battle, List<BattlePart> Parts, List<Input> Inputs) PlayByButtons(BattleSetup setup, int autoOnAt = 3, int autoOffAt = 7)
        {
            var live = new LiveBattle(setup, new TemporaryBattleRules());
            var parts = new List<BattlePart>();
            var inputs = new List<Input>();
            var steps = 0;
            var turn = 0;
            var guard = 0;
            var autoOff = false;
            while (!live.IsOver)
            {
                Assert.Less(++guard, 10000, "전투가 끝나지 않는다");
                if (live.WaitingForInput && !live.HasSubmitted && !live.State.AutoBattle)
                {
                    turn++;
                    if (turn == autoOnAt)
                    {
                        Assert.IsTrue(live.SetAutoBattle(true));
                        inputs.Add(new Input { Step = steps, Kind = "auto", Value = 1 });
                    }
                    else
                    {
                        Choose(live, steps, turn, inputs);
                    }
                }
                else if (live.State.AutoBattle && !autoOff && CountAutoTurns(parts) >= autoOffAt - autoOnAt)
                {
                    autoOff = true;
                    Assert.IsTrue(live.SetAutoBattle(false));
                    inputs.Add(new Input { Step = steps, Kind = "auto", Value = 0 });
                }

                parts.Add(live.Next());
                steps++;
            }

            return (live, parts, inputs);
        }

        private static int CountAutoTurns(IEnumerable<BattlePart> parts) =>
            parts.SelectMany(part => part.Events).Count(e => e.Type == EventType.ActionChosen && e.ActorId == 0 &&
                ((ActionChosenPayload)e.Payload).ChosenBy == Chooser.AutoBattle);

        private static void Choose(LiveBattle live, int steps, int turn, List<Input> inputs)
        {
            var enemies = live.State.Units.Where(unit => unit.Side == Side.Enemy && unit.IsAlive).ToArray();
            var tap = enemies[turn % enemies.Length].UnitId;
            if (live.SetFocus(tap)) inputs.Add(new Input { Step = steps, Kind = "focus", Value = tap });

            var player = live.State.Units[0];
            var slots = live.State.Slots.InstanceIds.Where(id => id.HasValue).Select(id => id.Value).ToArray();
            var unaffordable = slots.FirstOrDefault(id => !live.CanUse(id));
            if (slots.Any(id => !live.CanUse(id)))
            {
                Assert.IsFalse(live.Submit(ActionType.Skill, unaffordable), "코스트가 모자란 스킬은 받지 않는다");
                Assert.IsTrue(live.WaitingForInput);
                Assert.IsFalse(live.HasSubmitted);
            }

            var usable = slots.Where(live.CanUse).ToArray();
            if (turn % 2 == 0 && usable.Length > 0)
            {
                var skill = usable[turn / 2 % usable.Length];
                Assert.IsTrue(live.Submit(ActionType.Skill, skill));
                inputs.Add(new Input { Step = steps, Kind = "skill", Value = skill });
            }
            else
            {
                Assert.IsTrue(live.Submit(ActionType.BasicAttack));
                inputs.Add(new Input { Step = steps, Kind = "basic", Value = 0 });
            }

            Assert.IsNotNull(player);
        }

        /// <summary>같은 입력을 규칙에만 넣는다. 화면도 LiveBattle 도 거치지 않는다.</summary>
        internal static BattleState RulesOnly(BattleSetup setup, IReadOnlyList<Input> inputs)
        {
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
                        case "focus": Assert.IsTrue(battle.SetFocus(input.Value)); break;
                        case "skill": Assert.IsTrue(battle.SubmitAction(ActionType.Skill, input.Value)); break;
                        case "basic": Assert.IsTrue(battle.SubmitAction(ActionType.BasicAttack)); break;
                        case "auto": Assert.IsTrue(battle.SetAutoBattle(input.Value == 1)); break;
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

        [TestCaseSource(nameof(Cases))]
        public void ButtonsAndAutoToggle_GiveTheSameBattleAsTheRulesAlone(string file, int seed)
        {
            var played = PlayByButtons(Setup(file, seed));
            Assert.That(played.Inputs.Any(input => input.Kind == "basic" || input.Kind == "skill"), "직접 고른 행동이 있어야 한다");
            Assert.That(played.Inputs.Any(input => input.Kind == "auto"), "자동전투를 켠 입력이 있어야 한다");

            var rules = RulesOnly(Setup(file, seed), played.Inputs);
            Assert.AreEqual(BattleLogText.Write(rules), BattleLogText.Write(played.Battle.State));
            Assert.AreNotEqual(Result.None, played.Battle.State.Result);
        }

        [Test]
        public void AutoTurnedOffMidBattle_WaitsForTheNextPlayerTurn()
        {
            var played = PlayByButtons(Setup("boss-battle.json", 918273), autoOnAt: 2, autoOffAt: 3);
            var chosen = played.Parts.SelectMany(part => part.Events)
                .Where(e => e.Type == EventType.ActionChosen && e.ActorId == 0)
                .Select(e => ((ActionChosenPayload)e.Payload).ChosenBy).ToArray();
            var firstAuto = Array.IndexOf(chosen, Chooser.AutoBattle);
            Assert.GreaterOrEqual(firstAuto, 0, "자동전투가 고른 턴이 있어야 한다");
            Assert.That(chosen.Skip(firstAuto).Contains(Chooser.Manual), "자동을 끈 뒤 다시 직접 고른 턴이 있어야 한다: " + string.Join(",", chosen));
        }

        [TestCaseSource(nameof(Cases))]
        public void Parts_CoverEveryEventOnceAndChainTheirUnits(string file, int seed)
        {
            var played = PlayByButtons(Setup(file, seed));
            var seqs = played.Parts.SelectMany(part => part.Events).Select(e => e.Seq).ToArray();
            CollectionAssert.AreEqual(played.Battle.State.Events.Select(e => e.Seq), seqs);

            var units = played.Battle.Start;
            foreach (var part in played.Parts)
            {
                CollectionAssert.AreEqual(units.Select(unit => unit.ToString()), part.Script.Start.Select(unit => unit.ToString()));
                units = part.Script.Final;
                Assert.IsEmpty(part.Script.Skipped, "재생이 모르는 이벤트가 없어야 한다");
            }

            CollectionAssert.AreEqual(played.Battle.State.Units.Select(unit => UnitSnapshot.Of(unit).ToString()), units.Select(unit => unit.ToString()));
            Assert.AreEqual(played.Battle.State.Result, played.Parts.Last().Script.Result);
        }

        [TestCaseSource(nameof(Cases))]
        public void EverySpeedAndSkip_EndEachPartOnTheSameValues(string file, int seed)
        {
            var played = PlayByButtons(Setup(file, seed));
            foreach (var part in played.Parts)
            {
                var expected = part.Script.Final.Select(unit => unit.ToString()).ToArray();
                foreach (var speed in part.Script.SpeedOptions.Distinct())
                {
                    var cursor = new PlaybackCursor(part.Script, BattlePlaybackScriptTests.Timing());
                    Assert.IsTrue(cursor.SetSpeed(speed));
                    var guard = 0;
                    while (!cursor.IsFinished)
                    {
                        Assert.Less(++guard, 100000);
                        cursor.Advance(0.016);
                    }

                    CollectionAssert.AreEqual(expected, cursor.Model.Units.Select(unit => unit.ToString()), $"배속 {speed}");
                }

                var skipped = new PlaybackCursor(part.Script, BattlePlaybackScriptTests.Timing());
                skipped.Advance(0.1);
                skipped.SkipToEnd();
                CollectionAssert.AreEqual(expected, skipped.Model.Units.Select(unit => unit.ToString()), "건너뛰기");
            }
        }

        [TestCaseSource(nameof(Cases))]
        public void HudAfterEachPart_MatchesTheEventsItShowed(string file, int seed)
        {
            var played = PlayByButtons(Setup(file, seed));
            var tracker = new HudTracker(played.Battle.StartHud, played.Battle.StatusDefs);
            foreach (var part in played.Parts)
            {
                tracker.BeginPart(part);
                tracker.ShowUpTo(part.Events.Count == 0 ? -1 : part.Events.Last().Seq);
                var fromEvents = tracker.Current;
                Assert.AreEqual(Describe(part.End, withTurns: false), Describe(fromEvents, withTurns: false), "이벤트만으로 만든 값이 토막 끝과 다르다");

                tracker.FinishPart();
                Assert.AreEqual(Describe(part.End, withTurns: true), Describe(tracker.Current, withTurns: true));
            }

            Assert.AreEqual(played.Battle.State.Result, tracker.Current.Result);
        }

        [Test]
        public void TappedFocus_ShowsBeforeTheActionIsPlayed()
        {
            var live = new LiveBattle(Setup("sample-battle.json", 918273), new TemporaryBattleRules());
            var tracker = new HudTracker(live.StartHud, live.StatusDefs);
            while (!live.WaitingForInput)
            {
                var part = live.Next();
                tracker.BeginPart(part);
                tracker.FinishPart();
            }

            var other = live.State.Units.Last(unit => unit.Side == Side.Enemy && unit.IsAlive).UnitId;
            Assert.AreNotEqual(other, tracker.Current.FocusId);
            Assert.IsTrue(live.SetFocus(other));
            tracker.ShowFocus(other);
            Assert.AreEqual(other, tracker.Current.FocusId);

            Assert.IsTrue(live.Submit(ActionType.BasicAttack));
            var next = live.Next();
            tracker.BeginPart(next);
            tracker.ShowUpTo(next.Events.First().Seq);
            Assert.AreEqual(other, tracker.Current.FocusId, "다음 토막의 FocusChanged 가 와도 같은 값이다");
        }

        [Test]
        public void Hud_DoesNotShowEventsThePlaybackHasNotReached()
        {
            var played = PlayByButtons(Setup("boss-battle.json", 918273));
            var tracker = new HudTracker(played.Battle.StartHud, played.Battle.StatusDefs);
            var checkedOne = false;
            foreach (var part in played.Parts)
            {
                tracker.BeginPart(part);
                var spend = part.Events.FirstOrDefault(e => e.Type == EventType.ActionChosen && e.ActorId == 0 &&
                    ((ActionChosenPayload)e.Payload).EnergyAfter != ((ActionChosenPayload)e.Payload).EnergyBefore);
                if (spend != null)
                {
                    var before = tracker.Current.Units[0].Energy;
                    tracker.ShowUpTo(spend.Seq - 1);
                    Assert.AreEqual(((ActionChosenPayload)spend.Payload).EnergyBefore, tracker.Current.Units[0].Energy, "코스트를 쓰기 전");
                    tracker.ShowUpTo(spend.Seq);
                    Assert.AreEqual(((ActionChosenPayload)spend.Payload).EnergyAfter, tracker.Current.Units[0].Energy, "코스트를 쓴 뒤");
                    Assert.IsNotNull(before);
                    checkedOne = true;
                }

                tracker.FinishPart();
            }

            Assert.IsTrue(checkedOne, "스킬로 에너지를 쓴 턴이 있어야 한다");
        }

        [Test]
        public void WaitingForInput_CannotAdvanceUntilSomethingIsChosen()
        {
            var live = new LiveBattle(Setup("boss-battle.json", 918273), new TemporaryBattleRules());
            while (!live.WaitingForInput) live.Next();
            Assert.IsFalse(live.CanAdvance);
            Assert.Throws<InvalidOperationException>(() => live.Next());

            var cleave = live.State.Units[0].Skills.First(skill => skill.Def.Id == "skill_cleave");
            Assert.IsFalse(live.CanUse(cleave.InstanceId));
            Assert.IsFalse(live.Submit(ActionType.Skill, cleave.InstanceId));
            Assert.IsFalse(live.CanAdvance, "거절된 행동은 넣은 것이 아니다");

            var target = live.State.Units.Last(unit => unit.Side == Side.Enemy).UnitId;
            Assert.IsTrue(live.SetFocus(target));
            Assert.IsTrue(live.Submit(ActionType.BasicAttack));
            Assert.IsFalse(live.SetFocus(1), "행동을 넣은 뒤의 탭은 무시한다");
            Assert.IsTrue(live.CanAdvance);

            var part = live.Next();
            var resolved = part.Events.First(e => e.Type == EventType.TargetsResolved && e.ActorId == 0);
            CollectionAssert.AreEqual(new[] { target }, ((TargetsResolvedPayload)resolved.Payload).ResolvedIds);
        }

        [Test]
        public void StatusChips_ShowStacksOrTurns()
        {
            var played = PlayByButtons(Setup("status-battle.json", 918273));
            var statuses = played.Parts.SelectMany(part => part.End.Units).SelectMany(unit => unit.Statuses).ToArray();
            Assert.That(statuses.Any(status => status.DefId == "status_poison" && status.ShowsStacks), "독은 스택형이다");
            Assert.That(statuses.Where(status => status.DefId == "status_burn").All(status => !status.ShowsStacks));
            Assert.That(statuses.Where(status => status.IconKey != null).All(status => status.ChipNumber.HasValue || status.RemainingTurns == null));
        }

        private static string Describe(HudFrame frame, bool withTurns)
        {
            var units = frame.Units.Select(unit => $"{unit.UnitId}:{unit.Energy}/{unit.MaxEnergy}:" +
                string.Join(",", unit.Statuses.Select(status => $"{status.DefId}#{status.InstanceId}x{status.Stacks}" + (withTurns ? "t" + status.RemainingTurns : ""))));
            return $"round={frame.Round} queue={string.Join(",", frame.TurnQueue)} actor={frame.ActorId} focus={frame.FocusId} result={frame.Result}/{frame.EndReason}\n" +
                string.Join("\n", units);
        }
    }
}
