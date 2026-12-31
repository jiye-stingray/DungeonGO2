using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using DungeonGO2.Battle;
using DungeonGO2.Battle.Playback;
using NUnit.Framework;
using static DungeonGO2.Tests.EditMode.Battle.BattleTestKit;

namespace DungeonGO2.Tests.EditMode.BattlePlayback
{
    /// <summary>이벤트를 재생 동작으로 바꾸는 순서와, 재생·건너뛰기 뒤의 값이 전투 결과와 같은지 본다.</summary>
    public class BattlePlaybackScriptTests
    {
        private static readonly Dictionary<string, Func<BattleSetup>> Battles = new Dictionary<string, Func<BattleSetup>>
        {
            { "sample", SampleBattle },
            { "boss", BossBattle },
            { "stat", StatBattle },
            { "damage", DamageBattle },
            { "target", TargetBattle }
        };

        private static IEnumerable<string> Names => Battles.Keys;

        private static PlaybackScript Record(string name) => BattleRecorder.Record(Battles[name](), new TemporaryBattleRules());

        private static (PlaybackScript Script, BattleState State) RecordWithState(string name)
        {
            var setup = Battles[name]();
            var battle = new BattleSimulation(setup, new TemporaryBattleRules());
            var start = battle.State.Units.Select(UnitSnapshot.Of).ToArray();
            while (battle.Step() != StepResult.Ended) { }
            return (PlaybackScript.Build(start, battle.State, setup.Config.SpeedOptions), battle.State);
        }

        private static void AssertSame(IReadOnlyList<UnitSnapshot> expected, IReadOnlyList<UnitSnapshot> actual)
        {
            CollectionAssert.AreEqual(expected.Select(unit => unit.ToString()), actual.Select(unit => unit.ToString()));
        }

        [TestCaseSource(nameof(Names))]
        public void Cues_AloneReachTheBattleResult(string name)
        {
            var script = Record(name);
            var model = new PlaybackModel(script);
            foreach (var cue in script.Groups.SelectMany(group => group.Cues)) model.Apply(cue);

            CollectionAssert.IsEmpty(script.Skipped, "지금의 이벤트는 모두 아는 것이다");
            AssertSame(script.Final, model.Units);
        }

        [TestCaseSource(nameof(Names))]
        public void Final_IsTheBattleState(string name)
        {
            var (script, state) = RecordWithState(name);

            AssertSame(state.Units.Select(UnitSnapshot.Of).ToArray(), script.Final);
            Assert.AreEqual(state.Result, script.Result);
            Assert.AreEqual(CueKind.BattleEnd, script.Groups.Last().Cues.Single().Kind);
            Assert.AreEqual(state.Result, script.Groups.Last().Cues.Single().Result);
        }

        [TestCaseSource(nameof(Names))]
        public void Start_IsBeforeTheFirstEvent(string name)
        {
            var setup = Battles[name]();
            var script = BattleRecorder.Record(setup, new TemporaryBattleRules());
            var fresh = new BattleSimulation(Battles[name](), new TemporaryBattleRules());

            AssertSame(fresh.State.Units.Select(UnitSnapshot.Of).ToArray(), script.Start);
            Assert.IsTrue(script.Start.All(unit => unit.IsAlive && unit.Hp == unit.MaxHp));
        }

        [Test]
        public void Hits_CarryTheDamagedValues()
        {
            var (script, state) = RecordWithState("damage");
            var damaged = state.Events.Where(e => e.Type == EventType.Damaged).ToDictionary(e => e.Seq, e => (DamageResult)e.Payload);
            var hits = script.Groups.SelectMany(group => group.Cues).Where(cue => cue.Kind == CueKind.Hit).ToArray();

            CollectionAssert.AreEqual(damaged.Keys, hits.Select(hit => hit.Seq));
            foreach (var hit in hits)
            {
                var damage = damaged[hit.Seq];
                Assert.AreEqual((damage.FinalDamage, damage.ShieldAbsorbed, damage.HpDamage, damage.IsCrit, damage.TargetHpAfter),
                    (hit.Damage, hit.ShieldAbsorbed, hit.HpDamage, hit.IsCrit, hit.HpAfter), "seq " + hit.Seq);
            }

            Assert.IsTrue(hits.Any(hit => hit.IsCrit), "치명타가 있는 판이다");
            Assert.IsTrue(hits.Any(hit => hit.ShieldAbsorbed > 0), "쉴드가 막는 판이다");
        }

        [Test]
        public void DamageBattle_HasEveryKindInOrder()
        {
            var script = Record("damage");
            var kinds = script.Groups.SelectMany(group => group.Cues).Select(cue => cue.Kind).Distinct();

            CollectionAssert.IsSupersetOf(kinds, new[]
            {
                CueKind.RoundStart, CueKind.TurnStart, CueKind.Lunge, CueKind.Hit, CueKind.Miss, CueKind.ShieldBreak, CueKind.Death, CueKind.BattleEnd
            });
            Assert.AreEqual(CueKind.RoundStart, script.Groups[0].Cues[0].Kind);
        }

        [TestCaseSource(nameof(Names))]
        public void Groups_FollowTheEventOrder(string name)
        {
            var script = Record(name);
            var seqs = script.Groups.Select(group => group.Cues.Min(cue => cue.Seq)).ToArray();

            CollectionAssert.IsOrdered(seqs);
            foreach (var group in script.Groups)
            {
                CollectionAssert.IsNotEmpty(group.Cues);
                var hit = group.Cues.Where(cue => cue.Kind == CueKind.Hit || cue.Kind == CueKind.Miss).Select(cue => cue.UnitId).ToArray();
                CollectionAssert.AllItemsAreUnique(hit, "한 묶음에서 같은 유닛을 두 번 맞히지 않는다");
            }
        }

        [Test]
        public void ShieldBreak_ComesWithTheHitThatBreaksIt()
        {
            var (script, state) = RecordWithState("damage");
            var broken = state.Events.Where(e => e.Type == EventType.ShieldBroken).ToArray();
            var cues = script.Groups.SelectMany(group => group.Cues.Select(cue => (group, cue))).Where(item => item.cue.Kind == CueKind.ShieldBreak).ToArray();

            Assert.AreEqual(broken.Length, cues.Length);
            Assert.Greater(cues.Length, 0);
            foreach (var (group, cue) in cues)
            {
                var hit = group.Cues.Single(other => other.Kind == CueKind.Hit && other.UnitId == cue.UnitId);
                Assert.AreEqual(0, hit.ShieldAfter);
                Assert.Greater(hit.ShieldAbsorbed, 0);
            }
        }

        [Test]
        public void Death_IsAGroupAfterItsHit()
        {
            var (script, state) = RecordWithState("damage");
            var groups = script.Groups.ToList();
            var deaths = groups.Where(group => group.Cues.Any(cue => cue.Kind == CueKind.Death)).ToArray();

            Assert.AreEqual(state.Events.Count(e => e.Type == EventType.UnitDied), deaths.Sum(group => group.Cues.Count));
            foreach (var group in deaths)
            {
                Assert.IsTrue(group.Cues.All(cue => cue.Kind == CueKind.Death));
                var before = groups[groups.IndexOf(group) - 1];
                foreach (var death in group.Cues)
                {
                    var hit = before.Cues.Single(cue => cue.Kind == CueKind.Hit && cue.UnitId == death.UnitId);
                    Assert.AreEqual(0, hit.HpAfter);
                }
            }
        }

        [Test]
        public void AllEnemiesSkill_IsOneLungeAndOneGroupOfHits()
        {
            var script = BattleRecorder.Record(ManualBoss(), new TemporaryBattleRules());
            var lunge = script.Groups.Select((group, i) => (group, i))
                .First(item => item.group.Cues[0].Kind == CueKind.Lunge && item.group.Cues[0].TargetIds.Count == 3);
            var hits = script.Groups[lunge.i + 1].Cues.Where(cue => cue.Kind == CueKind.Hit || cue.Kind == CueKind.Miss).ToArray();

            Assert.AreEqual(0, lunge.group.Cues[0].UnitId);
            CollectionAssert.AreEquivalent(lunge.group.Cues[0].TargetIds, hits.Select(cue => cue.UnitId.Value));
        }

        /// <summary>보스 판에서 첫 행동부터 전체 베기를 쓴다.</summary>
        private static BattleSetup ManualBoss()
        {
            var setup = BossBattle();
            setup.Player.InitialEnergy = 3;
            setup.AutoBattle = false;
            return setup;
        }

        [Test]
        public void Recorder_TurnsAutoBattleOnWhenWaiting()
        {
            var script = BattleRecorder.Record(ManualBoss(), new TemporaryBattleRules());

            Assert.AreEqual(Result.Win, script.Result);
        }

        [Test]
        public void Lunge_OnlyAtTheOtherSide()
        {
            foreach (var name in Names)
            {
                var script = Record(name);
                foreach (var cue in script.Groups.SelectMany(group => group.Cues).Where(cue => cue.Kind == CueKind.Lunge))
                {
                    var side = script.Start[cue.UnitId.Value].Side;
                    CollectionAssert.IsNotEmpty(cue.TargetIds);
                    Assert.IsTrue(cue.TargetIds.All(id => script.Start[id].Side != side), name + " seq " + cue.Seq);
                }
            }
        }

        [Test]
        public void UnknownEvent_IsSkippedAndRecorded()
        {
            var (script, state) = RecordWithState("damage");
            var events = state.Events.ToList();
            var at = events.FindIndex(e => e.Type == EventType.Damaged);
            events.Insert(at, NewEvent(9000, (EventType)99, 0, 1, null));
            events.Insert(at + 2, NewEvent(9001, (EventType)98, null, null, "anything"));

            var mixed = PlaybackScript.Build(script.Start, events, script.Final, script.Result, script.SpeedOptions, script.Speed);

            CollectionAssert.AreEqual(new[] { "9000 99", "9001 98" }, mixed.Skipped.Select(skipped => skipped.ToString()));
            CollectionAssert.AreEqual(script.Groups.SelectMany(group => group.Cues).Select(cue => cue.Kind + " " + cue.Seq),
                mixed.Groups.SelectMany(group => group.Cues).Select(cue => cue.Kind + " " + cue.Seq), "모르는 이벤트는 묶음을 바꾸지 않는다");
        }

        [Test]
        public void UnknownEvent_ThatChangesHp_IsFixedByTheEnd()
        {
            var script = Record("damage");
            var changedFinal = script.Final.Select(unit => unit.UnitId == 0 ? unit.With(unit.Hp - 7, unit.Shield, unit.IsAlive) : unit).ToArray();
            var healed = PlaybackScript.Build(script.Start, RecordWithState("damage").State.Events, changedFinal, script.Result, script.SpeedOptions, script.Speed);

            var cursor = new PlaybackCursor(healed, new PlaybackTiming());
            cursor.Advance(3600);

            Assert.IsTrue(cursor.IsFinished);
            AssertSame(changedFinal, cursor.Model.Units);
        }

        private static BattleEvent NewEvent(int seq, EventType type, int? actorId, int? targetId, object payload)
        {
            var ctor = typeof(BattleEvent).GetConstructors(BindingFlags.NonPublic | BindingFlags.Instance).Single();
            return (BattleEvent)ctor.Invoke(new object[] { seq, type, actorId, targetId, null, payload });
        }

        [TestCaseSource(nameof(Names))]
        public void Cursor_PlaysEveryGroupOnceInOrder(string name)
        {
            var script = Record(name);
            var cursor = new PlaybackCursor(script, new PlaybackTiming());
            var started = new List<int>();
            var random = new Random(name.Length);
            while (!cursor.IsFinished) started.AddRange(cursor.Advance(random.NextDouble() * 0.5));

            CollectionAssert.AreEqual(Enumerable.Range(0, script.Groups.Count), started);
            Assert.AreEqual(cursor.TotalMs, cursor.PositionMs);
            AssertSame(script.Final, cursor.Model.Units);
            CollectionAssert.IsEmpty(cursor.Advance(1));
        }

        [TestCaseSource(nameof(Names))]
        public void Skip_AtAnyPointEndsAtTheBattleResult(string name)
        {
            var script = Record(name);
            for (var stop = 0; stop <= 20; stop++)
            {
                var cursor = new PlaybackCursor(script, new PlaybackTiming());
                cursor.Advance(cursor.TotalMs / 1000.0 * stop / 20 * 0.999);
                cursor.SkipToEnd();

                Assert.IsTrue(cursor.IsFinished);
                AssertSame(script.Final, cursor.Model.Units);
            }
        }

        [Test]
        public void Skip_ReturnsOnlyTheGroupsNotStarted()
        {
            var script = Record("damage");
            var cursor = new PlaybackCursor(script, new PlaybackTiming());
            var started = cursor.Advance(2).ToList();
            started.AddRange(cursor.SkipToEnd());

            CollectionAssert.AreEqual(Enumerable.Range(0, script.Groups.Count), started);
        }

        [Test]
        public void Speed_IsOneOfTheOptionsAndScalesTime()
        {
            var script = Record("damage");
            var cursor = new PlaybackCursor(script, new PlaybackTiming());

            CollectionAssert.AreEqual(new[] { 1, 2, 3 }, script.SpeedOptions);
            Assert.AreEqual(1, cursor.Speed);
            Assert.IsFalse(cursor.SetSpeed(4));
            Assert.AreEqual(1, cursor.Speed);
            Assert.IsTrue(cursor.SetSpeed(2));
            cursor.Advance(1);
            Assert.AreEqual(2000, cursor.PositionMs);
            Assert.AreEqual(3, cursor.CycleSpeed());
            Assert.AreEqual(1, cursor.CycleSpeed());
        }

        [Test]
        public void Groups_TakeTheLongestCue()
        {
            var script = Record("damage");
            var timing = new PlaybackTiming { HitMs = 100, ShieldBreakMs = 900 };
            var cursor = new PlaybackCursor(script, timing);
            var group = script.Groups.Select((g, i) => (g, i)).First(item => item.g.Cues.Any(cue => cue.Kind == CueKind.ShieldBreak)).i;

            Assert.AreEqual(900, cursor.DurationMs(group));
            Assert.AreEqual(cursor.StartMs(group) + 900, cursor.StartMs(group + 1));
            Assert.AreEqual(Enumerable.Range(0, script.Groups.Count).Sum(cursor.DurationMs), cursor.TotalMs);
        }

        [Test]
        public void Progress_GoesFromZeroToOne()
        {
            var script = Record("damage");
            var timing = new PlaybackTiming();
            var cursor = new PlaybackCursor(script, timing);

            Assert.AreEqual(0, cursor.Progress(1, script.Groups[1].Cues[0].Kind));
            cursor.Advance((cursor.StartMs(1) + timing.Of(script.Groups[1].Cues[0].Kind) / 2.0) / 1000);
            Assert.AreEqual(0.5, cursor.Progress(1, script.Groups[1].Cues[0].Kind), 1e-9);
            cursor.SkipToEnd();
            Assert.AreEqual(1, cursor.Progress(1, script.Groups[1].Cues[0].Kind));
        }

        [Test]
        public void BadInput_IsRejected()
        {
            var script = Record("damage");

            Assert.Throws<ArgumentException>(() => new PlaybackCursor(script, new PlaybackTiming { HitMs = -1 }));
            Assert.Throws<ArgumentOutOfRangeException>(() => new PlaybackCursor(script, new PlaybackTiming()).Advance(-1));
            Assert.Throws<ArgumentException>(() => PlaybackScript.Build(script.Start, new BattleEvent[0], script.Final, Result.None, script.SpeedOptions, 1));
            Assert.Throws<ArgumentException>(() => PlaybackScript.Build(script.Start, new BattleEvent[0], script.Final.Take(1).ToArray(), Result.Win, script.SpeedOptions, 1));
            Assert.Throws<ArgumentException>(() => PlaybackScript.Build(script.Start, new BattleEvent[0], script.Final, Result.Win, script.SpeedOptions, 5));

            var unfinished = new BattleSimulation(DamageBattle(), new TemporaryBattleRules());
            Assert.Throws<ArgumentException>(() => PlaybackScript.Build(script.Start, unfinished.State, script.SpeedOptions));
        }
    }
}
