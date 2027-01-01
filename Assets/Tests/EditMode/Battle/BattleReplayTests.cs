using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using DungeonGO2.Battle;
using NUnit.Framework;
using static DungeonGO2.Tests.EditMode.Battle.BattleTestKit;

namespace DungeonGO2.Tests.EditMode.Battle
{
    public class BattleReplayTests
    {
        private static BattleTestKit Play(BattleSetup setup)
        {
            var kit = new BattleTestKit(setup);
            while (kit.Step() != StepResult.Ended) { }
            return kit;
        }

        [Test]
        public void SameSeed_GivesSameText()
        {
            Assert.AreEqual(
                BattleLogText.Write(Play(Sample(918273)).Battle.State),
                BattleLogText.Write(Play(Sample(918273)).Battle.State));
        }

        [Test]
        public void OtherSeed_GivesOtherEvents()
        {
            var first = Play(Sample(918273));
            var second = Play(Sample(1));

            CollectionAssert.AreNotEqual(
                first.Lines(),
                second.Lines());
            Assert.AreEqual(97, first.Battle.State.Events.Select(e => e.Payload).OfType<DamageResult>().First().FinalDamage);
            Assert.AreEqual(100, second.Battle.State.Events.Select(e => e.Payload).OfType<DamageResult>().First().FinalDamage);
            Assert.AreEqual(366, first.Unit(0).CurrentHp);
            Assert.AreEqual(215, second.Unit(0).CurrentHp);
        }

        [Test]
        public void SameInputs_ReplayToSameText()
        {
            var setup = Sample(918273);
            setup.AutoBattle = false;
            var live = new BattleTestKit(setup);
            var inputs = new List<(int Step, Func<BattleSimulation, bool> Apply)>();
            var step = 0;
            var submitted = 0;
            var turnedOn = false;
            var turnedOff = false;
            var waitedAfterOff = false;

            void Input(Func<BattleSimulation, bool> apply)
            {
                inputs.Add((step, apply));
                Assert.IsTrue(apply(live.Battle));
            }

            StepResult result;
            do
            {
                result = live.Step();
                step++;

                if (turnedOn && !turnedOff && live.PlayerChoices(Chooser.AutoBattle) == 2)
                {
                    Input(battle => battle.SetAutoBattle(false));
                    turnedOff = true;
                }
                else if (result == StepResult.WaitingForInput)
                {
                    waitedAfterOff |= turnedOff;
                    if (submitted == 3 && !turnedOn)
                    {
                        Input(battle => battle.SetAutoBattle(true));
                        turnedOn = true;
                    }
                    else
                    {
                        Input(battle => battle.SubmitAction(ActionType.BasicAttack));
                        submitted++;
                    }
                }
            } while (result != StepResult.Ended);

            Assert.IsTrue(waitedAfterOff);
            Assert.AreEqual(2, live.PlayerChoices(Chooser.AutoBattle));
            Assert.AreEqual(submitted + 2,
                live.Battle.State.Events.Count(e => e.Type == EventType.ActionChosen && e.ActorId == 0));

            var replaySetup = Sample(918273);
            replaySetup.AutoBattle = false;
            AssertReplays(live, replaySetup, inputs);
        }

        [Test]
        public void TapsActionsAndAutoSwitches_ReplayToSameText()
        {
            var setup = TargetBattle();
            setup.AutoBattle = false;
            var live = new BattleTestKit(setup);
            var inputs = new List<(int Step, Func<BattleSimulation, bool> Apply)>();
            var step = 0;
            var waits = 0;
            var turnedOff = false;

            void Input(Func<BattleSimulation, bool> apply)
            {
                inputs.Add((step, apply));
                Assert.IsTrue(apply(live.Battle));
            }

            StepResult result;
            do
            {
                result = live.Step();
                step++;

                if (waits == 2 && !turnedOff && live.PlayerChoices(Chooser.AutoBattle) == 1)
                {
                    Input(battle => battle.SetAutoBattle(false));
                    turnedOff = true;
                }
                else if (result == StepResult.WaitingForInput)
                {
                    waits++;
                    if (waits == 1)
                    {
                        Input(battle => battle.SetFocus(3));
                        Input(battle => battle.SubmitAction(ActionType.BasicAttack));
                    }
                    else if (waits == 2)
                    {
                        Input(battle => battle.SetFocus(2));
                        Input(battle => battle.SetAutoBattle(true));
                    }
                    else if (waits == 3)
                    {
                        var other = live.Battle.State.Units
                            .First(unit => unit.Side == Side.Enemy && unit.IsAlive && unit.UnitId != live.Battle.State.Focus.UnitId)
                            .UnitId;
                        Input(battle => battle.SetFocus(other));
                        Input(battle => battle.SubmitAction(ActionType.BasicAttack));
                    }
                    else if (waits == 4) Input(battle => battle.SubmitAction(ActionType.Skill, 0));
                    else Input(battle => battle.SubmitAction(ActionType.BasicAttack));
                }
            } while (result != StepResult.Ended);

            Assert.GreaterOrEqual(waits, 4);
            Assert.AreEqual(1, live.PlayerChoices(Chooser.AutoBattle));
            Assert.AreEqual(3, live.Battle.State.Events.Select(e => e.Payload).OfType<FocusChangedPayload>()
                .Count(change => change.Reason == FocusSource.PlayerTap));

            var replaySetup = TargetBattle();
            replaySetup.AutoBattle = false;
            AssertReplays(live, replaySetup, inputs);
        }

        /// <summary>같은 Step 뒤에 같은 입력을 새 전투에 넣으면 같은 글이 나온다.</summary>
        private static void AssertReplays(BattleTestKit live, BattleSetup setup,
            List<(int Step, Func<BattleSimulation, bool> Apply)> inputs)
        {
            var replay = new BattleTestKit(setup);
            var index = 0;
            StepResult result;
            do
            {
                result = replay.Step();
                index++;
                foreach (var input in inputs.Where(input => input.Step == index && result != StepResult.Ended))
                {
                    Assert.IsTrue(input.Apply(replay.Battle));
                }
            } while (result != StepResult.Ended);

            Assert.AreEqual(BattleLogText.Write(live.Battle.State), BattleLogText.Write(replay.Battle.State));
        }

        [Test]
        public void SkillBasicAndAutoInputs_ReplayToSameText()
        {
            // 화염구, 일반, 그 뒤는 자동전투
            var live = PlayManual(BossBattle(), 1, null);
            var replay = PlayManual(BossBattle(), 1, null);

            Assert.Greater(live.PlayerChoices(Chooser.AutoBattle), 0);
            Assert.AreEqual(BattleLogText.Write(live.Battle.State), BattleLogText.Write(replay.Battle.State));
        }

        [Test]
        public void AutoChoices_EnteredByHand_GiveSameBattle()
        {
            var auto = Play(BossBattle());
            var manual = PlayManual(BossBattle(),
                auto.PlayerChoices().Select(choice => choice.SkillInstanceId).ToArray());

            Assert.AreEqual(Result.Win, auto.Battle.State.Result);
            Assert.AreEqual(11, auto.Battle.State.Round);
            Assert.AreEqual(293, auto.Unit(0).CurrentHp);
            Assert.AreEqual(0, manual.PlayerChoices(Chooser.AutoBattle));
            Assert.AreEqual(WithoutChooserAndRule(auto), WithoutChooserAndRule(manual));
        }

        private static string WithoutChooserAndRule(BattleTestKit kit)
        {
            return Regex.Replace(BattleLogText.Write(kit.Battle.State), " (by|rule)=[A-Za-z]+", "");
        }

        [TestCase("ar-SA")]
        [TestCase("de-DE")]
        [TestCase("tr-TR")]
        [TestCase("fa-IR")]
        public void Culture_DoesNotChangeText(string culture)
        {
            var expected = BattleLogText.Write(Play(SkillBattle()).Battle.State);
            var previous = Thread.CurrentThread.CurrentCulture;
            try
            {
                Thread.CurrentThread.CurrentCulture = new CultureInfo(culture);
                var actual = BattleLogText.Write(Play(SkillBattle()).Battle.State);

                Assert.AreEqual(expected, actual);
                Assert.AreEqual(-1, actual.IndexOf('\r'));
            }
            finally
            {
                Thread.CurrentThread.CurrentCulture = previous;
            }
        }

        [Test]
        public void Events_AreCompleteAndOrdered()
        {
            var kit = new BattleTestKit(Setup(
                Player(hp: 100, atk: 50),
                Enemy(0, hp: 100, atk: 10, spd: 8),
                Enemy(1, hp: 50, atk: 10, spd: 5, skills: Passive(SkillTrigger.OnBattleStart, TargetType.Self, new ApplyStatusEffect(Stun)))));

            while (kit.Step() != StepResult.Ended) { }

            var events = kit.Battle.State.Events;
            CollectionAssert.AreEqual(
                new[]
                {
                    "FocusChanged - -", "PassiveTriggered 2 -", "TargetsResolved 2 -", "StatusApplied 2 2", "RoundStarted - -",
                    "TurnStarted 0 -", "ActionChosen 0 -", "TargetsResolved 0 -", "Damaged 0 1",
                    "TurnStarted 1 -", "ActionChosen 1 -", "TargetsResolved 1 -", "Damaged 1 0",
                    "TurnStarted 2 -", "ActionSkipped 2 -", "StatusExpired 2 2",
                    "RoundStarted - -",
                    "TurnStarted 0 -", "ActionChosen 0 -", "TargetsResolved 0 -", "Damaged 0 1", "UnitDied 0 1", "FocusChanged - -",
                    "TurnStarted 2 -", "ActionChosen 2 -", "TargetsResolved 2 -", "Damaged 2 0",
                    "RoundStarted - -",
                    "TurnStarted 0 -", "ActionChosen 0 -", "TargetsResolved 0 -", "Damaged 0 2", "UnitDied 0 2", "FocusChanged - -",
                    "BattleEnded - -"
                },
                events.Select(e => e.Type + " " + (e.ActorId?.ToString() ?? "-") + " " + (e.TargetId?.ToString() ?? "-")));
            CollectionAssert.AreEqual(Enumerable.Range(1, events.Count), events.Select(e => e.Seq));
            AssertLogRebuildsHpAndShield(kit);
        }

        /// <summary>데이터 파일의 모든 판과 시드. 판 파일을 더하면 여기에 적는다.</summary>
        internal static IEnumerable<TestCaseData> DataBattles()
        {
            foreach (var name in new[] { "sample", "boss", "target", "stat", "damage", "skill", "status" })
            {
                foreach (var seed in new[] { 918273, 1, 2, 3 }) yield return new TestCaseData(name + "-battle.json", seed);
            }
        }

        [TestCaseSource(nameof(DataBattles))]
        public void LogText_RebuildsHpAndShield(string file, int seed)
        {
            var setup = BattleDataFile.Battle(file);
            setup.Seed = seed;

            AssertLogRebuildsHpAndShield(Play(setup));
        }

        /// <summary>로그 글만 읽어도 매 순간 누구에게 무엇이 몇 스택, 몇 턴 붙어 있는지 안다.</summary>
        [TestCaseSource(nameof(DataBattles))]
        public void LogText_RebuildsStatusesAtEveryStep(string file, int seed)
        {
            var setup = BattleDataFile.Battle(file);
            setup.Seed = seed;
            var kit = new BattleTestKit(setup);
            StepResult result;
            do
            {
                result = kit.Step();
                CollectionAssert.AreEqual(
                    kit.Battle.State.Units.SelectMany(unit => unit.Statuses.Select(status => unit.UnitId + " " + status.InstanceId + ":" + status.Def.Id + " " + status.Stacks + " " + (status.RemainingTurns?.ToString() ?? "-"))),
                    StatusesInLog(kit));
            }
            while (result != StepResult.Ended);
        }

        /// <summary>끝난 턴까지의 로그에서 되살린 상태. 남은 턴은 걸린 뒤에 시작한 그 유닛의 턴만큼 준다.</summary>
        private static IEnumerable<string> StatusesInLog(BattleTestKit kit)
        {
            var statuses = new List<(string Id, string Target, string Stacks, string Turns, int At)>();
            var turns = new List<(string Unit, int At)>();
            var lines = kit.Lines();
            for (var at = 0; at < lines.Length; at++)
            {
                var words = lines[at].Split(' ');
                string Value(string key) => words.First(word => word.StartsWith(key + "=", StringComparison.Ordinal)).Substring(key.Length + 1);
                if (words[0] == "TurnStarted") turns.Add((Value("actor"), at));
                if (words[0] != "StatusApplied" && words[0] != "StatusExpired" && words[0] != "StatusRemoved") continue;

                var index = statuses.FindIndex(status => status.Id == Value("status"));
                if (words[0] != "StatusApplied") statuses.RemoveAt(index);
                else
                {
                    Assert.AreEqual(index >= 0, words.Contains("refreshed=True"), lines[at]);
                    var status = (Value("status"), Value("target"), Value("stacks"), Value("turns"), at);
                    if (index < 0) statuses.Add(status);
                    else statuses[index] = status;
                }
            }

            return statuses.OrderBy(status => Whole(status.Target)).Select(status => status.Target + " " + status.Id + " " + status.Stacks + " " +
                (status.Turns == "-" ? "-" : (Whole(status.Turns) - turns.Count(turn => turn.Unit == status.Target && turn.At > status.At)).ToString()));
        }

        /// <summary>넘친 회복, 상한에 닿은 쉴드, 관통, 최대 HP 가 줄어 잘린 HP 까지 있는 판.</summary>
        [Test]
        public void LogText_RebuildsHpAndShield_ThroughEveryKindOfChange()
        {
            var player = Player(hp: 400, atk: 100, skills: new[]
            {
                Passive("shrink", SkillTrigger.OnTurnStart, TargetType.Self, new StatModEffect(new StatChange(StatType.Hp, ModifierKind.Percent, -10), 3)),
                Passive("guard", SkillTrigger.OnTurnEnd, TargetType.Self, new ShieldEffect(maxHpPercent: 20)),
                Passive("regen", SkillTrigger.OnTurnStart, TargetType.Self, new HealEffect(maxHpPercent: 30))
            });
            var kit = Play(Setup(player, Enemy(0, hp: 900, atk: 90, skills: Passive("pierce", SkillTrigger.OnTurnStart, TargetType.SingleEnemy, new DamageEffect(100, piercesShield: true)))));

            Assert.IsTrue(kit.Lines(EventType.Healed).Any(line => line.Contains("amount=108 applied=0 ")));
            // 셋까지 쌓이고 전투가 끝나며 하나로 떼인다.
            Assert.AreEqual(4, kit.Lines(EventType.StatChanged).Length);
            Assert.IsNotEmpty(kit.Lines(EventType.ShieldBroken));
            AssertLogRebuildsHpAndShield(kit);
        }

        /// <summary>로그 글의 변화량만 더해 온 HP 와 쉴드가 줄마다 적힌 값과 같고, 끝에는 전투의 상태와 같다.</summary>
        private static void AssertLogRebuildsHpAndShield(BattleTestKit kit)
        {
            var hp = new Dictionary<string, int>();
            var shield = new Dictionary<string, int>();
            foreach (var line in BattleLogText.Write(kit.Battle.State).Split('\n'))
            {
                var words = line.Split(' ');
                int? Value(string key)
                {
                    var word = words.FirstOrDefault(found => found.StartsWith(key + "=", StringComparison.Ordinal));
                    return word == null ? (int?)null : Whole(word.Substring(key.Length + 1));
                }

                if (words[0] == "unit")
                {
                    hp[words[1]] = Value("hp").Value;
                    shield[words[1]] = 0;
                }

                var target = words.FirstOrDefault(word => word.StartsWith("target=", StringComparison.Ordinal))?.Substring("target=".Length);
                if (target == null) continue;

                if (words[1] == "Damaged" || words[1] == "StatusTicked")
                {
                    shield[target] -= Value("absorbed") ?? 0;
                    hp[target] = Math.Max(0, hp[target] - (Value("hpDamage") ?? Value("damage").Value));
                }
                else if (words[1] == "Healed") hp[target] += Value("applied").Value;
                else if (words[1] == "ShieldChanged") shield[target] += Value("applied").Value;
                // 최대 HP 가 줄면 HP 도 그 아래로 잘린다.
                else if (words[1] == "StatChanged" && words.Contains("stat=Hp")) hp[target] = Math.Min(hp[target], Value("after").Value);

                Assert.AreEqual(Value("hp") ?? hp[target], hp[target], line);
                Assert.AreEqual(Value("shield") ?? shield[target], shield[target], line);
                if (words[1] == "UnitDied") Assert.AreEqual(0, hp[target], line);
            }

            foreach (var unit in kit.Battle.State.Units)
            {
                Assert.AreEqual(unit.CurrentHp, hp[unit.UnitId.ToString()]);
                Assert.AreEqual(unit.Shield, shield[unit.UnitId.ToString()]);
            }
        }
    }
}
