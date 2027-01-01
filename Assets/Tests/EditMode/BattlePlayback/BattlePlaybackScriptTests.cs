using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using DungeonGO2.Battle;
using DungeonGO2.Battle.Playback;
using NUnit.Framework;
using DungeonGO2.Tests.EditMode.Battle;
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
            { "target", TargetBattle },
            { "skill", SkillBattle },
            { "status", StatusBattle },
            { "pet-five", () => BattleDataFile.Battle("pet-five-battle.json") },
            { "pet-boss", () => BattleDataFile.Battle("pet-boss-battle.json") }
        };

        private static IEnumerable<string> Names => Battles.Keys;

        /// <summary>시험용 시간표. 화면의 값은 설정 에셋 하나에서 온다.</summary>
        internal static PlaybackTiming Timing() => new PlaybackTiming
        {
            RoundStartMs = 500, TurnStartMs = 200, LungeMs = 250, LungeImpactMs = 100, HitMs = 400, MissMs = 400,
            ShieldBreakMs = 400, DeathMs = 600, HpSetMs = 0, HealMs = 400, ShieldGainMs = 400, BattleEndMs = 800
        };

        private static string Shape(PlaybackScript script) =>
            string.Join("\n", script.Groups.Select(group => string.Join(" | ", group.Cues.Select(cue => cue.Kind + " " + cue.Seq + " u" + cue.UnitId))));

        private static PlaybackScript Record(string name) => BattleRecorder.Record(Battles[name](), new TemporaryBattleRules());

        private static (PlaybackScript Script, BattleState State) RecordWithState(string name)
        {
            var setup = Battles[name]();
            var battle = new BattleSimulation(setup, new TemporaryBattleRules());
            var start = battle.State.Units.Select(UnitSnapshot.Of).ToArray();
            while (battle.Step() != StepResult.Ended) { }
            return (PlaybackScript.Build(start, battle.State, setup.Config.SpeedOptions), battle.State);
        }

        /// <summary>스킬 판의 기준 로그와 같은 행동. 끝까지 직접 고르고 자동전투는 쓰지 않는다.</summary>
        internal static (PlaybackScript Script, BattleState State) SkillBattleWithActions()
        {
            var start = new BattleSimulation(SkillBattle(), new TemporaryBattleRules()).State.Units.Select(UnitSnapshot.Of).ToArray();
            var kit = PlayTaps(SkillBattle(), (new[] { 3 }, null), (new int[0], 2), (new int[0], 5),
                (new int[0], null), (new int[0], null), (new int[0], null), (new int[0], null), (new int[0], null), (new int[0], 5), (new int[0], null), (new int[0], 6));
            var state = kit.Battle.State;
            var golden = BattleGoldenLogTests.FindAsset("Tests", "EditMode", "Battle", "Golden", "seed-918273-skill-actions.txt");
            Assert.AreEqual(System.IO.File.ReadAllText(golden), BattleLogText.Write(state), "기준 로그의 행동과 같다");
            return (PlaybackScript.Build(start, state, SkillBattle().Config.SpeedOptions), state);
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

        /// <summary>skill 판의 펫(프레이야)이 때리는 돌진은 펫 번호를 싣고, 플레이어 자신의 돌진은 싣지 않는다.</summary>
        [Test]
        public void PetLunges_NameThePet()
        {
            var script = Record("skill");
            var lunges = script.Groups.SelectMany(group => group.Cues).Where(cue => cue.Kind == CueKind.Lunge && cue.UnitId == 0).ToArray();
            var events = BattleRecorderEvents("skill");

            Assert.IsTrue(lunges.Any(cue => cue.CompanionId == 0));
            Assert.IsTrue(lunges.Any(cue => cue.CompanionId == null));
            foreach (var cue in lunges)
            {
                var byPet = events.Where(e => e.Seq <= cue.Seq && e.Origin != null).Last().SourceRef?.Kind == SourceKind.Companion;
                Assert.AreEqual(byPet, cue.CompanionId.HasValue, "lunge " + cue.Seq);
            }
        }

        /// <summary>펫 셋의 배틀 스킬이 모두 그 펫의 돌진으로 보인다. 아군에게 쓰는 회복·쉴드는 그 아군 쪽으로 나간다.</summary>
        [TestCase("pet-five")]
        [TestCase("pet-boss")]
        public void EveryPetSkill_LungesFromThatPet(string name)
        {
            var units = new BattleSimulation(Battles[name](), new TemporaryBattleRules()).State.Units;
            var script = Record(name);
            var events = BattleRecorderEvents(name);
            var fired = events.Where(e => e.Type == EventType.TargetsResolved && e.SourceRef?.Kind == SourceKind.Companion)
                .Select(e => e.SourceRef.Value.Id).Distinct().OrderBy(id => id).ToArray();
            var lunged = script.Groups.SelectMany(group => group.Cues).Where(cue => cue.Kind == CueKind.Lunge && cue.CompanionId.HasValue).ToArray();

            CollectionAssert.AreEqual(new[] { 0, 1, 2 }, fired, "펫 셋이 모두 발동했다");
            CollectionAssert.AreEqual(fired, lunged.Select(cue => cue.CompanionId.Value).Distinct().OrderBy(id => id), "발동한 펫마다 돌진이 있다");
            // 펫 발동 하나에 돌진은 한 번이다. 효과마다 대상을 따로 골라도(공격과 자기 버프) 더 나가지 않는다.
            foreach (var pet in fired)
            {
                var activations = events.Where(e => e.Type == EventType.TargetsResolved && e.SourceRef?.Kind == SourceKind.Companion && e.SourceRef.Value.Id == pet)
                    .Select(e => e.Origin.ActivationId).Distinct().Count();
                Assert.AreEqual(activations, lunged.Count(cue => cue.CompanionId == pet), "펫 " + pet + " 의 발동 수와 돌진 수");
            }

            var selfSkills = lunged.Where(cue => cue.TargetIds.All(id => units.Single(unit => unit.UnitId == id).Side == Side.Ally)).ToArray();
            Assert.IsNotEmpty(selfSkills, "아군에게 쓴 펫 스킬도 돌진으로 보인다");
        }

        /// <summary>
        /// 자기 버프 효과가 공격 효과보다 먼저인 펫 스킬도 발동마다 한 번, 상대 쪽으로 돌진한다.
        /// 스킬의 대상은 처음 필요할 때 고르므로 이 순서에서는 자기(아군)를 고른 것이 먼저 온다.
        /// </summary>
        [Test]
        public void PetSkillWithTheSelfBuffFirst_StillLungesAtTheEnemyOnce()
        {
            const string damage = "{ \"type\": \"Damage\", \"coefPercent\": 200, \"hits\": 1, \"damageKind\": \"Skill\" }";
            const string buff = "{ \"type\": \"StatMod\", \"targetType\": \"Self\", \"statModifier\": { \"stat\": \"SkillDmg\", \"kind\": \"Flat\", \"value\": 15 }, \"maxStacks\": 3, \"durationTurns\": null }";
            var text = System.Text.Encoding.UTF8.GetString(BattleDataFile.Bytes("skills.json"));
            var start = text.IndexOf("\"id\": \"pet_freya_battle\"", StringComparison.Ordinal);
            var end = text.IndexOf("vfx_pet_freya", start, StringComparison.Ordinal);
            var entry = text.Substring(start, end - start);
            var swapped = entry.Replace(damage, "@").Replace(buff, damage).Replace("@", buff);
            Assert.AreNotEqual(entry, swapped, "skills.json changed, fix this test");
            var skills = System.Text.Encoding.UTF8.GetBytes(text.Substring(0, start) + swapped + text.Substring(end));
            var reader = new DungeonGO2.Battle.Data.BattleDataReader(skills, BattleDataFile.Bytes("statuses.json"), BattleDataFile.Bytes("battle-config.json"));
            BattleSetup Setup() => reader.Battle(BattleDataFile.Bytes("pet-boss-battle.json"), 918273);

            var battle = new BattleSimulation(Setup(), new TemporaryBattleRules());
            while (battle.Step() != StepResult.Ended) { }
            var units = battle.State.Units;
            var freya = battle.State.Events.Where(e => e.Type == EventType.TargetsResolved && e.SourceRef?.Kind == SourceKind.Companion && e.SourceRef.Value.Id == 0).ToArray();
            var firstPicks = freya.GroupBy(e => e.Origin.ActivationId).Select(group => group.First()).ToArray();
            Assert.IsNotEmpty(firstPicks);
            Assert.That(firstPicks.All(e => ((TargetsResolvedPayload)e.Payload).ResolvedIds.All(id => units[id].Side == Side.Ally)), "이 순서에서는 자기를 먼저 고른다");

            var lunges = BattleRecorder.Record(Setup(), new TemporaryBattleRules()).Groups.SelectMany(group => group.Cues)
                .Where(cue => cue.Kind == CueKind.Lunge && cue.CompanionId == 0).ToArray();
            Assert.AreEqual(firstPicks.Length, lunges.Length, "발동마다 한 번");
            Assert.That(lunges.All(cue => cue.TargetIds.All(id => units[id].Side == Side.Enemy)), "상대 쪽으로 나간다");
        }

        private static IReadOnlyList<BattleEvent> BattleRecorderEvents(string name)
        {
            var battle = new BattleSimulation(Battles[name](), new TemporaryBattleRules());
            while (battle.Step() != StepResult.Ended) { }
            return battle.State.Events;
        }

        [Test]
        public void DamageBattle_HasEveryVisibleKind()
        {
            var script = Record("damage");
            var kinds = script.Groups.SelectMany(group => group.Cues).Select(cue => cue.Kind).Distinct();

            CollectionAssert.IsSupersetOf(kinds, new[]
            {
                CueKind.RoundStart, CueKind.TurnStart, CueKind.Lunge, CueKind.Hit, CueKind.Miss, CueKind.ShieldBreak, CueKind.Death,
                CueKind.ShieldGain, CueKind.BattleEnd
            });
            Assert.AreEqual(CueKind.RoundStart, script.Groups.First(group => group.Cues[0].Kind != CueKind.ShieldGain).Cues[0].Kind,
                "전투 시작의 쉴드 다음은 첫 라운드다");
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

            AssertEachUnitInEventOrder(script);
        }

        /// <summary>
        /// 피격 묶음 하나는 한 발동의 한 효과, 한 히트다. 같은 히트의 피격이 이어지면 한 묶음이고, 다른 발동이 끼면 거기서 나뉜다.
        /// </summary>
        [TestCaseSource(nameof(Names))]
        public void HitGroups_AreOneHitOfOneActivation(string name)
        {
            var (script, state) = RecordWithState(name);
            var bySeq = state.Events.ToDictionary(e => e.Seq);
            var hitKinds = new[] { CueKind.Hit, CueKind.Miss };
            // 히트 번호가 없는 피격(지속 피해, 콜백의 피해)은 하나씩 혼자다.
            string Key(BattleEvent e) => e.Origin?.Hit is int hit ? e.Origin.ActivationId + "/" + e.Origin.Effect + "/" + hit : "alone " + e.Seq;
            string At(PlaybackCue cue) => Key(bySeq[cue.Seq]);

            var groups = script.Groups.Select(group => group.Cues.Where(cue => hitKinds.Contains(cue.Kind)).Select(At).ToArray()).Where(hits => hits.Length > 0).ToArray();
            foreach (var hits in groups) Assert.AreEqual(1, hits.Distinct().Count(), string.Join(", ", hits));

            var hitEvents = state.Events.Where(e => e.Type == EventType.Damaged || e.Type == EventType.Miss || e.Type == EventType.StatusTicked)
                .Select(Key).ToArray();
            var runs = hitEvents.Where((at, i) => i == 0 || at != hitEvents[i - 1]).Count();
            Assert.AreEqual(runs, groups.Length, "이어진 같은 히트마다 묶음 하나");
        }

        private static (PlaybackScript Script, BattleState State) Run(BattleSetup setup, Action<BattleSimulation> subscribe)
        {
            var battle = new BattleSimulation(setup, new TemporaryBattleRules());
            subscribe(battle);
            var start = battle.State.Units.Select(UnitSnapshot.Of).ToArray();
            while (battle.Step() != StepResult.Ended) { }
            return (PlaybackScript.Build(start, battle.State, setup.Config.SpeedOptions), battle.State);
        }

        private static BattleSetup Sweeper(params UnitSetup[] enemies) =>
            Setup(Player(1000, 100, 10, new EnergySetup(3, 3, 0, 0), Active(1, TargetType.AllEnemies, "sweep", new DamageEffect(10))), enemies);

        /// <summary>
        /// 전체 공격의 첫 피격에 불린 콜백이 아직 맞지 않은 적의 최대 HP 를 바꿔도, 그 히트는 한 묶음이다. 바뀐 값은 그 적의 피격 바로 앞에 같은 묶음으로 든다.
        /// </summary>
        [Test]
        public void ChangeToAnUnhitEnemy_DuringASweep_JoinsTheSweepBeforeItsHit()
        {
            var once = false;
            var (script, state) = Run(Sweeper(Enemy(0, hp: 5000), Enemy(1, hp: 5000)), battle => battle.Subscribe(TriggerType.HitTaken, (type, unit, source) =>
            {
                if (once || unit.UnitId != 1) return;
                once = true;
                battle.AddModifier(battle.State.Units[2], Flat(StatType.Hp, 100));
            }));

            var sweep = state.Events.Where(e => e.Type == EventType.Damaged && e.ActorId == 0).Take(2).ToArray();
            var raised = state.Events.First(e => e.Type == EventType.StatChanged && e.TargetId == 2);
            Assert.That(raised.Seq, Is.InRange(sweep[0].Seq, sweep[1].Seq), "최대 HP 는 두 피격 사이에 바뀐다");

            var group = script.Groups.Single(g => g.Cues.Any(cue => cue.Seq == sweep[0].Seq));
            CollectionAssert.AreEqual(new[] { sweep[0].Seq, raised.Seq, sweep[1].Seq }, group.Cues.Select(cue => cue.Seq).ToArray());
            AssertEachUnitInEventOrder(script);
        }

        /// <summary>구독 콜백이 준 피해는 히트 번호가 없어, 같은 콜백에서 같은 적을 두 번 때려도 하나씩 보인다.</summary>
        [Test]
        public void HitsFromOneCallback_AreShownOneByOne()
        {
            var once = false;
            var (script, state) = Run(Setup(Player(1000, 100), Enemy(0, hp: 5000)), battle => battle.Subscribe(TriggerType.BeforeAction, (type, unit, source) =>
            {
                if (once || unit.UnitId != 0) return;
                once = true;
                battle.DealDamage(new DamageRequest(unit, battle.State.Units[1], DamageKind.True) { FlatDamage = 7 });
                battle.DealDamage(new DamageRequest(unit, battle.State.Units[1], DamageKind.True) { FlatDamage = 13 });
            }));

            var poked = state.Events.Where(e => e.Type == EventType.Damaged && e.Origin?.Kind == ActivationKind.Trigger).ToArray();
            Assert.AreEqual(2, poked.Length);
            foreach (var hit in poked)
            {
                Assert.AreEqual(1, script.Groups.Single(g => g.Cues.Any(cue => cue.Seq == hit.Seq)).Cues.Count(cue => cue.Kind == CueKind.Hit));
            }
        }

        /// <summary>한 콜백에서 한 유닛이 상대를 고르고 다른 유닛이 때리면, 때린 유닛은 남이 고른 것으로 돌진하지 않는다.</summary>
        [Test]
        public void AimOfAnotherUnit_InTheSameCallback_DoesNotLunge()
        {
            var once = false;
            var (script, state) = Run(Setup(Player(1000, 100), Enemy(0, hp: 5000)), battle => battle.Subscribe(TriggerType.BeforeAction, (type, unit, source) =>
            {
                if (once || unit.UnitId != 0) return;
                once = true;
                battle.SelectTargets(unit, TargetType.SingleEnemy);
                battle.DealDamage(new DamageRequest(battle.State.Units[1], unit, DamageKind.True) { FlatDamage = 7 });
            }));

            var hit = state.Events.First(e => e.Type == EventType.Damaged && e.Origin?.Kind == ActivationKind.Trigger);
            var before = script.Groups.TakeWhile(g => g.Cues.All(cue => cue.Seq != hit.Seq)).Last();
            Assert.AreNotEqual(CueKind.Lunge, before.Cues[0].Kind, "플레이어가 고른 것으로 적이 돌진하지 않는다");
            CollectionAssert.DoesNotContain(script.Groups.SelectMany(g => g.Cues).Where(cue => cue.Kind == CueKind.Lunge).Select(cue => cue.Seq).ToArray(),
                state.Events.First(e => e.Type == EventType.TargetsResolved && e.Origin?.Kind == ActivationKind.Trigger).Seq);
        }

        /// <summary>
        /// 구독 콜백이 상대를 고르고 때려도 돌진하지 않는다. 콜백의 피해에는 어느 고름의 것인지가 없어, 고름을 여럿 하면 어느 쪽으로 돌진할지 알 수 없다.
        /// </summary>
        [Test]
        public void CallbackHits_StayInPlace()
        {
            var once = false;
            var (script, state) = Run(Setup(Player(1000, 100), Enemy(0, hp: 5000), Enemy(1, hp: 5000)), battle => battle.Subscribe(TriggerType.BeforeAction, (type, unit, source) =>
            {
                if (once || unit.UnitId != 0) return;
                once = true;
                foreach (var pick in new[] { TargetType.SingleEnemy, TargetType.LowestHpEnemy })
                {
                    var target = battle.SelectTargets(unit, pick).NextHit().First();
                    battle.DealDamage(new DamageRequest(unit, target, DamageKind.True) { FlatDamage = 7 });
                }
            }));

            var picks = state.Events.Where(e => e.Type == EventType.TargetsResolved && e.Origin?.Kind == ActivationKind.Trigger).Select(e => e.Seq).ToArray();
            Assert.AreEqual(2, picks.Length);
            var lunges = script.Groups.SelectMany(g => g.Cues).Where(cue => cue.Kind == CueKind.Lunge).Select(cue => cue.Seq);
            CollectionAssert.IsEmpty(lunges.Intersect(picks), "콜백의 고름으로는 돌진하지 않는다");
            Assert.AreEqual(2, script.Groups.Count(g => g.Cues.Any(cue => cue.Kind == CueKind.Hit && state.Events.First(e => e.Seq == cue.Seq).Origin?.Kind == ActivationKind.Trigger)));
        }

        /// <summary>
        /// 효과가 따로 고른 대상에 상대가 없으면(같은 편 공격자에게 반격) 스킬 전체의 상대 고름으로 돌진하지 않는다.
        /// 같은 편끼리 때리는 일은 구독 콜백만 할 수 있다.
        /// </summary>
        [Test]
        public void EffectAimingOnlyAnAlly_DoesNotLungeAtTheSkillTargets()
        {
            var retort = new SkillDef("retort", SkillTrigger.OnHitTaken, TargetType.SingleEnemy,
                new EffectDef[] { new EnergyEffect(-1), new DamageEffect(10, targetType: TargetType.Attacker) });
            var player = Player(1000, 100, 10, new EnergySetup(3, 3, 0, 0));
            var once = false;
            var (script, state) = Run(Setup(player, Enemy(0, hp: 5000), Enemy(1, hp: 5000, skills: retort)), battle => battle.Subscribe(TriggerType.BattleStart, (type, unit, source) =>
            {
                if (once) return;
                once = true;
                battle.DealDamage(new DamageRequest(battle.State.Units[1], battle.State.Units[2], DamageKind.True) { FlatDamage = 7 });
            }));

            var passive = state.Events.First(e => e.Type == EventType.PassiveTriggered).Origin.ActivationId;
            var back = state.Events.Single(e => e.Type == EventType.Damaged && e.Origin.ActivationId == passive);
            Assert.AreEqual(1, back.TargetId, "반격은 같은 편 공격자에게 간다");
            var picks = state.Events.Where(e => e.Type == EventType.TargetsResolved && e.Origin?.ActivationId == passive).Select(e => e.Seq).ToArray();
            Assert.AreEqual(2, picks.Length, "스킬 전체의 고름(플레이어)과 반격의 고름(적 1)");
            var lunges = script.Groups.SelectMany(g => g.Cues).Where(cue => cue.Kind == CueKind.Lunge).Select(cue => cue.Seq);
            CollectionAssert.IsEmpty(lunges.Intersect(picks), "반격하는 적 2 는 플레이어에게 돌진하지 않는다");
        }

        /// <summary>지속 피해는 상태의 발동이라 그 틱 하나가 혼자인 피격 묶음이다.</summary>
        [Test]
        public void StatusTick_IsAHitOfItsOwn()
        {
            var (script, state) = RecordWithState("status");
            var ticks = state.Events.Where(e => e.Type == EventType.StatusTicked).ToArray();
            Assert.IsNotEmpty(ticks, "상태 판에는 지속 피해가 있다");

            foreach (var tick in ticks)
            {
                var group = script.Groups.Single(g => g.Cues.Any(cue => cue.Seq == tick.Seq && cue.Kind == CueKind.Hit));
                Assert.AreEqual(new[] { tick.TargetId }, group.Cues.Where(cue => cue.Kind == CueKind.Hit).Select(cue => cue.UnitId).ToArray());
                Assert.AreEqual(((StatusTickedPayload)tick.Payload).Damage.TargetHpAfter, group.Cues.Single(cue => cue.Seq == tick.Seq).HpAfter);
            }

            CollectionAssert.IsEmpty(script.Skipped, "07 의 이벤트도 아는 것이다");
        }

        /// <summary>시한 쉴드가 끝나 줄어든 쉴드는 얻음이 아니라 잃음이고, 남은 쉴드가 이벤트의 값이다.</summary>
        [Test]
        public void TimedShieldEnd_IsAShieldLoss()
        {
            var guard = Active(1, TargetType.Self, "guard", new ShieldEffect(maxHpPercent: 10, durationTurns: 1));
            var setup = Setup(Player(1000, 100, 10, new EnergySetup(3, 3, 0, 0), guard), Enemy(0, hp: 5000));
            var battle = new BattleSimulation(setup, new TemporaryBattleRules());
            var start = battle.State.Units.Select(UnitSnapshot.Of).ToArray();
            while (battle.Step() != StepResult.Ended) { }
            var script = PlaybackScript.Build(start, battle.State, setup.Config.SpeedOptions);

            var ended = battle.State.Events.First(e => e.Type == EventType.ShieldChanged && ((ShieldChangedPayload)e.Payload).Applied < 0);
            var loss = script.Groups.SelectMany(group => group.Cues).Single(cue => cue.Seq == ended.Seq);
            Assert.AreEqual(CueKind.ShieldLoss, loss.Kind);
            Assert.AreEqual(((ShieldChangedPayload)ended.Payload).Shield, loss.ShieldAfter);
            Assert.Less(loss.Applied, 0);
        }

        /// <summary>재생이 한 유닛의 값을 바꾸는 동작은 이벤트 순서와 같다. 묶음 사이에서도, 미뤄 둔 동작이 있어도 그렇다.</summary>
        private static void AssertEachUnitInEventOrder(PlaybackScript script)
        {
            var changesValues = new[] { CueKind.Hit, CueKind.ShieldBreak, CueKind.Death, CueKind.HpSet, CueKind.Heal, CueKind.ShieldGain, CueKind.ShieldLoss };
            foreach (var unit in script.Groups.SelectMany(group => group.Cues).Where(cue => cue.UnitId.HasValue && changesValues.Contains(cue.Kind)).GroupBy(cue => cue.UnitId.Value))
            {
                CollectionAssert.IsOrdered(unit.Select(cue => cue.Seq).ToArray(), "유닛 " + unit.Key + " 의 동작 순서");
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

        [Test]
        public void SelfPassive_DuringAnAllEnemiesSkill_KeepsTheHitsTogether()
        {
            var rage = Passive(SkillTrigger.OnHitTaken, TargetType.Self, new StatModEffect(new StatChange(StatType.Atk, ModifierKind.Flat, 1)));
            var setup = Setup(Player(atk: 100, energy: new EnergySetup(3, 3, 0, 0), skills: Skill(1, TargetType.AllEnemies)),
                Enemy(0, skills: rage), Enemy(1, skills: rage), Enemy(2, skills: rage));
            var script = BattleRecorder.Record(setup, new TemporaryBattleRules());
            var lunge = script.Groups.Select((group, i) => (group, i))
                .First(item => item.group.Cues[0].Kind == CueKind.Lunge && item.group.Cues[0].TargetIds.Count == 3);
            var hits = script.Groups[lunge.i + 1].Cues.Where(cue => cue.Kind == CueKind.Hit).Select(cue => cue.UnitId.Value);

            CollectionAssert.AreEquivalent(new[] { 1, 2, 3 }, hits, "맞은 적의 보이지 않는 패시브가 같은 공격의 피격을 나누지 않는다");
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

        /// <summary>유닛의 돌진은 상대 진영만 노린다. 펫의 돌진은 아군에게 쓰는 스킬에도 나가므로 EveryPetSkill_LungesFromThatPet 이 본다.</summary>
        [Test]
        public void Lunge_OnlyAtTheOtherSide()
        {
            foreach (var name in Names)
            {
                var script = Record(name);
                foreach (var cue in script.Groups.SelectMany(group => group.Cues).Where(cue => cue.Kind == CueKind.Lunge && cue.CompanionId == null))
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
            Assert.AreEqual(Shape(script), Shape(mixed), "모르는 이벤트는 묶음의 경계도 바꾸지 않는다");
        }

        [Test]
        public void UnknownEvent_AnywhereKeepsTheGroups()
        {
            var (script, state) = RecordWithState("damage");
            for (var at = 0; at <= state.Events.Count; at += 7)
            {
                var events = state.Events.ToList();
                events.Insert(at, NewEvent(9000, (EventType)97, 1, 0, null));
                var mixed = PlaybackScript.Build(script.Start, events, script.Final, script.Result, script.SpeedOptions, script.Speed);

                Assert.AreEqual(Shape(script), Shape(mixed), "at " + at);
                Assert.AreEqual(1, mixed.Skipped.Count);
            }
        }

        /// <summary>06 의 회복처럼 재생이 모르는 이벤트가 HP 를 바꾼 판. 재생은 그 이벤트를 건너뛰어도 끝 값을 맞춘다.</summary>
        [Test]
        public void UnknownEvent_ThatChangesHp_IsFixedByTheEnd()
        {
            var (script, state) = RecordWithState("damage");
            var events = state.Events.ToList();
            events.Insert(events.Count - 1, NewEvent(9000, (EventType)99, 0, 0, "heal 7"));
            var healedFinal = script.Final.Select(unit => unit.UnitId == 0 ? new UnitSnapshot(0, unit.Side, unit.UnitType, unit.SourceId, unit.SlotIndex, unit.MaxHp, unit.Hp + 7, unit.Shield, unit.IsAlive) : unit).ToArray();
            var healed = PlaybackScript.Build(script.Start, events, healedFinal, script.Result, script.SpeedOptions, script.Speed);

            var played = new PlaybackCursor(healed, Timing());
            while (!played.IsFinished) played.Advance(0.25);
            var skipped = new PlaybackCursor(healed, Timing());
            skipped.Advance(1);
            skipped.SkipToEnd();

            Assert.AreEqual(1, healed.Skipped.Count);
            AssertSame(healedFinal, played.Model.Units);
            AssertSame(healedFinal, skipped.Model.Units);
        }

        [Test]
        public void ShieldBreak_KeepsItsOwnEventNumber()
        {
            var (script, state) = RecordWithState("damage");
            var broken = state.Events.Where(e => e.Type == EventType.ShieldBroken).Select(e => e.Seq);
            var cues = script.Groups.SelectMany(group => group.Cues).Where(cue => cue.Kind == CueKind.ShieldBreak).Select(cue => cue.Seq);

            CollectionAssert.AreEqual(broken, cues);
            CollectionAssert.IsNotEmpty(cues);
        }

        [Test]
        public void ShieldGainedByAHitEnemy_ComesAfterTheWholeAttack()
        {
            var guard = Passive(SkillTrigger.OnHitTaken, TargetType.Self, new ShieldEffect(null, 10));
            var setup = Setup(Player(atk: 100, energy: new EnergySetup(3, 3, 0, 0), skills: Skill(1, TargetType.AllEnemies)),
                Enemy(0, skills: guard), Enemy(1, skills: guard), Enemy(2, skills: guard));
            var script = BattleRecorder.Record(setup, new TemporaryBattleRules());
            var lunge = script.Groups.Select((group, i) => (group, i))
                .First(item => item.group.Cues[0].Kind == CueKind.Lunge && item.group.Cues[0].TargetIds.Count == 3).i;

            CollectionAssert.AreEquivalent(new[] { 1, 2, 3 }, script.Groups[lunge + 1].Cues.Where(cue => cue.Kind == CueKind.Hit).Select(cue => cue.UnitId.Value));
            var gains = script.Groups.Skip(lunge + 2).Take(3).ToArray();
            Assert.IsTrue(gains.All(group => group.Cues.Count == 1 && group.Cues[0].Kind == CueKind.ShieldGain), "맞아서 얻은 쉴드는 같은 공격의 피격이 모두 보인 뒤에 하나씩 보인다");
            CollectionAssert.AreEquivalent(new[] { 1, 2, 3 }, gains.Select(group => group.Cues[0].UnitId.Value));
            var model = new PlaybackModel(script);
            foreach (var cue in script.Groups.SelectMany(group => group.Cues)) model.Apply(cue);
            AssertSame(script.Final, model.Units);
        }

        [Test]
        public void HealAndShield_OnTheSameUnit_EachStandAlone()
        {
            var mend = Passive(SkillTrigger.OnHitTaken, TargetType.Self, new HealEffect(null, 5), new ShieldEffect(null, 5));
            var setup = Setup(Player(atk: 100, energy: new EnergySetup(3, 3, 0, 0), skills: Skill(1, TargetType.AllEnemies)),
                Enemy(0, skills: mend), Enemy(1, skills: mend));
            var script = BattleRecorder.Record(setup, new TemporaryBattleRules());
            var lone = script.Groups.Where(group => group.Cues.Any(cue => cue.Kind == CueKind.Heal || cue.Kind == CueKind.ShieldGain || cue.Kind == CueKind.HpSet)).ToArray();

            Assert.IsTrue(lone.Any(group => group.Cues[0].Kind == CueKind.Heal), "맞은 적이 회복한다");
            Assert.IsTrue(lone.Any(group => group.Cues[0].Kind == CueKind.ShieldGain), "맞은 적이 쉴드를 얻는다");
            Assert.IsTrue(lone.All(group => group.Cues.Count == 1), "회복·쉴드·HP 보정은 혼자인 묶음이라 숫자가 겹치지 않는다");
        }

        [Test]
        public void MaxHpDrop_DuringAnAllEnemiesSkill_KeepsTheHitsTogether()
        {
            var wither = Passive(SkillTrigger.OnHitTaken, TargetType.Self, new StatModEffect(new StatChange(StatType.Hp, ModifierKind.Flat, -950)));
            var setup = Setup(Player(atk: 100, energy: new EnergySetup(3, 3, 0, 0), skills: Skill(1, TargetType.AllEnemies)),
                Enemy(0, skills: wither), Enemy(1, skills: wither), Enemy(2, skills: wither));
            var script = BattleRecorder.Record(setup, new TemporaryBattleRules());
            var lunge = script.Groups.Select((group, i) => (group, i))
                .First(item => item.group.Cues[0].Kind == CueKind.Lunge && item.group.Cues[0].TargetIds.Count == 3).i;

            CollectionAssert.AreEquivalent(new[] { 1, 2, 3 }, script.Groups[lunge + 1].Cues.Where(cue => cue.Kind == CueKind.Hit).Select(cue => cue.UnitId.Value),
                "맞은 적의 최대 HP 가 줄어도 같은 공격의 피격은 함께 보인다");
            Assert.IsTrue(script.Groups.Skip(lunge + 2).Any(group => group.Cues[0].Kind == CueKind.HpSet), "줄어든 HP 는 공격 뒤에 보인다");
            var model = new PlaybackModel(script);
            foreach (var cue in script.Groups.SelectMany(group => group.Cues)) model.Apply(cue);
            AssertSame(script.Final, model.Units);
        }

        [Test]
        public void HpDropDeferredDuringAnAttack_StaysBeforeTheNextHitOnThatUnit()
        {
            var skill = Active(1, TargetType.AllEnemies, "squeeze",
                new DamageEffect(400, kind: DamageKind.True, targetType: TargetType.SingleEnemy),
                new StatModEffect(new StatChange(StatType.Hp, ModifierKind.Flat, -100)),
                new DamageEffect(300, kind: DamageKind.True));
            var setup = Setup(Player(atk: 100, energy: new EnergySetup(3, 3, 0, 0), skills: skill), Enemy(0, hp: 300), Enemy(1, hp: 300), Enemy(2, hp: 300));
            var script = BattleRecorder.Record(setup, new TemporaryBattleRules());

            Assert.IsTrue(script.Groups.Any(group => group.Cues[0].Kind == CueKind.HpSet), "줄어든 최대 HP 가 HP 를 깎는다");
            Assert.IsTrue(script.Groups.Any(group => group.Cues.Count(cue => cue.Kind == CueKind.Hit && (cue.UnitId == 2 || cue.UnitId == 3)) == 2),
                "전체 피해는 남은 두 적을 함께 맞힌다");
            AssertEachUnitInEventOrder(script);
            var model = new PlaybackModel(script);
            foreach (var group in script.Groups)
            {
                foreach (var cue in group.Cues) model.Apply(cue);
                if (group.Cues[0].Kind == CueKind.BattleEnd) break;
            }

            AssertSame(script.Final, model.Units);
        }

        [Test]
        public void PassiveOnTheAttacker_DuringAnAllEnemiesSkill_KeepsTheHitsTogether()
        {
            var sap = Passive(SkillTrigger.OnHitTaken, TargetType.Attacker, new StatModEffect(new StatChange(StatType.Hp, ModifierKind.Flat, -10)));
            var setup = Setup(Player(atk: 100, energy: new EnergySetup(3, 3, 0, 0), skills: Skill(1, TargetType.AllEnemies)),
                Enemy(0, skills: sap), Enemy(1, skills: sap), Enemy(2, skills: sap));
            var script = BattleRecorder.Record(setup, new TemporaryBattleRules());
            var lunge = script.Groups.Select((group, i) => (group, i))
                .First(item => item.group.Cues[0].Kind == CueKind.Lunge && item.group.Cues[0].TargetIds.Count == 3).i;

            CollectionAssert.AreEquivalent(new[] { 1, 2, 3 }, script.Groups[lunge + 1].Cues.Where(cue => cue.Kind == CueKind.Hit).Select(cue => cue.UnitId.Value),
                "때린 쪽을 대상으로 잡은 패시브는 돌진하지 않고 같은 공격의 피격을 나누지 않는다");
            Assert.IsTrue(script.Groups.Skip(lunge + 2).Any(group => group.Cues[0].Kind == CueKind.HpSet && group.Cues[0].UnitId == 0), "줄어든 최대 HP 는 공격 뒤에 보인다");
            AssertEachUnitInEventOrder(script);
        }

        [Test]
        public void MaxHpRise_IsCarriedIntoThePlayback()
        {
            var grow = Passive(SkillTrigger.OnHitTaken, TargetType.Self, new StatModEffect(new StatChange(StatType.Hp, ModifierKind.Flat, 200)), new HealEffect(null, 100));
            var setup = Setup(Player(atk: 100), Enemy(0, skills: grow));
            var script = BattleRecorder.Record(setup, new TemporaryBattleRules());
            var rise = script.Groups.SelectMany(group => group.Cues).First(cue => cue.Kind == CueKind.HpSet);

            Assert.AreEqual(1200, rise.MaxHpAfter, "HP 는 그대로여도 최대 HP 가 오르면 재생에 들어간다");
            var model = new PlaybackModel(script);
            foreach (var group in script.Groups)
            {
                foreach (var cue in group.Cues) model.Apply(cue);
                if (group.Cues[0].Kind == CueKind.BattleEnd) break;
            }

            AssertSame(script.Final, model.Units);
        }

        [TestCase(TargetType.SingleEnemy, 1, false)]
        [TestCase(TargetType.SingleEnemy, 1, true)]
        public void EffectsOfOneSkill_DoNotShareTheirHits(TargetType first, int firstTarget, bool shieldOnAttack)
        {
            var skill = Active(1, TargetType.AllEnemies, "pick_then_sweep",
                new DamageEffect(50, targetType: first),
                new DamageEffect(100));
            var skills = shieldOnAttack
                ? new[] { skill, Passive(SkillTrigger.OnAttack, TargetType.Self, new ShieldEffect(null, 5)) }
                : new[] { skill };
            var setup = Setup(Player(atk: 100, energy: new EnergySetup(3, 3, 0, 0), skills: skills), Enemy(0), Enemy(1, hp: 500), Enemy(2));
            var script = BattleRecorder.Record(setup, new TemporaryBattleRules());
            var hits = HitGroups(script).Take(2).ToArray();

            CollectionAssert.AreEqual(new[] { firstTarget }, hits[0], "대상을 따로 고른 효과");
            CollectionAssert.AreEqual(new[] { 1, 2, 3 }, hits[1], "스킬의 대상 전체를 치는 효과는 함께 맞는다");
        }

        [Test]
        public void StatModOnOneEnemy_BeforeASweep_KeepsTheSweepTogether()
        {
            var skill = Active(1, TargetType.AllEnemies, "mark_then_sweep",
                new StatModEffect(new StatChange(StatType.Atk, ModifierKind.Flat, -1), targetType: TargetType.SingleEnemy),
                new DamageEffect(100));
            var setup = Setup(Player(atk: 100, energy: new EnergySetup(3, 3, 0, 0), skills: skill), Enemy(0), Enemy(1), Enemy(2));
            var script = BattleRecorder.Record(setup, new TemporaryBattleRules());

            CollectionAssert.AreEqual(new[] { 1, 2, 3 }, HitGroups(script).First(), "스탯만 바꾼 효과의 대상은 피격을 나누지 않는다");
        }

        [Test]
        public void RandomHits_AreShownOneByOne()
        {
            var skill = Active(1, TargetType.RandomEnemy, "flurry", new DamageEffect(10, hits: 6));
            var setup = Setup(Player(atk: 100, energy: new EnergySetup(3, 3, 0, 0), skills: skill), Enemy(0), Enemy(1), Enemy(2));
            var script = BattleRecorder.Record(setup, new TemporaryBattleRules());
            var flurry = HitGroups(script).Take(6).ToArray();

            Assert.AreEqual(6, flurry.Length);
            Assert.IsTrue(flurry.All(ids => ids.Length == 1), "히트마다 다시 고른 대상은 차례로 맞는다");
            Assert.Greater(flurry.SelectMany(ids => ids).Distinct().Count(), 1, "여러 적을 맞힌다");
        }

        [Test]
        public void PassiveKillBeforeTheAction_KeepsTheActionTargets()
        {
            var opener = Passive(SkillTrigger.OnAttack, TargetType.SingleEnemy, new DamageEffect(1000, kind: DamageKind.True));
            var skill = Active(1, TargetType.AllEnemies, "poke_then_sweep",
                new DamageEffect(10, targetType: TargetType.SingleEnemy),
                new DamageEffect(10));
            var setup = Setup(Player(atk: 100, energy: new EnergySetup(3, 3, 0, 0), skills: new[] { skill, opener }), Enemy(0), Enemy(1), Enemy(2));
            var script = BattleRecorder.Record(setup, new TemporaryBattleRules());
            var hits = HitGroups(script).ToArray();
            var poke = Array.FindIndex(hits, ids => ids.Length == 1 && ids[0] == 2);

            Assert.GreaterOrEqual(poke, 0, "앞선 패시브가 첫 적을 쓰러뜨린 뒤 남은 적을 찌른다");
            CollectionAssert.AreEqual(new[] { 2, 3 }, hits[poke + 1], "행동이 고른 대상 전체를 치는 효과는 남은 적을 함께 맞힌다");
        }

        [Test]
        public void PassiveThatMarksOneEnemy_ThenSweeps_HitsTogether()
        {
            var opening = Passive(SkillTrigger.OnBattleStart, TargetType.AllEnemies,
                new StatModEffect(new StatChange(StatType.Atk, ModifierKind.Flat, -1)),
                new StatModEffect(new StatChange(StatType.Def, ModifierKind.Flat, -1), targetType: TargetType.SingleEnemy),
                new DamageEffect(100));
            var setup = Setup(Player(atk: 100, skills: opening), Enemy(0), Enemy(1), Enemy(2));
            var script = BattleRecorder.Record(setup, new TemporaryBattleRules());

            CollectionAssert.AreEqual(new[] { 1, 2, 3 }, HitGroups(script).First(), "패시브가 처음 고른 전체 대상을 치는 효과는 함께 맞는다");
        }

        [Test]
        public void PassiveSweepOnAttack_HitsTogetherApartFromTheSkill()
        {
            var guardAndBurst = Passive(SkillTrigger.OnAttack, TargetType.AllEnemies,
                new ShieldEffect(null, 5, targetType: TargetType.Self),
                new DamageEffect(10));
            var setup = Setup(Player(atk: 100, energy: new EnergySetup(3, 3, 0, 0), skills: new[] { Skill(1, TargetType.AllEnemies), guardAndBurst }),
                Enemy(0), Enemy(1), Enemy(2));
            var script = BattleRecorder.Record(setup, new TemporaryBattleRules());
            var hits = HitGroups(script).Take(2).ToArray();

            CollectionAssert.AreEqual(new[] { 1, 2, 3 }, hits[0], "패시브의 전체 피해는 함께 맞는다");
            CollectionAssert.AreEqual(new[] { 1, 2, 3 }, hits[1], "스킬의 전체 피해는 따로 함께 맞는다");
        }

        [Test]
        public void ActionTargetPassiveOnAttack_LeavesTheRandomHitsOneByOne()
        {
            var flurry = Active(1, TargetType.RandomEnemy, "flurry", new DamageEffect(10, hits: 6));
            var follow = Passive(SkillTrigger.OnAttack, TargetType.ActionTarget, new DamageEffect(10));
            for (var seed = 1; seed < 20; seed++)
            {
                var setup = Setup(Player(atk: 100, energy: new EnergySetup(3, 3, 0, 0), skills: new[] { flurry, follow }), Enemy(0), Enemy(1), Enemy(2));
                setup.Seed = seed;
                var script = BattleRecorder.Record(setup, new TemporaryBattleRules());
                var firstTurn = script.Groups.TakeWhile(group => group.Cues[0].Kind != CueKind.TurnStart || group.Cues[0].UnitId == 0);

                Assert.IsTrue(firstTurn.All(group => group.Cues.Count(cue => cue.Kind == CueKind.Hit) <= 1), "seed " + seed + ": 무작위 연타와 그 앞의 패시브 피해는 하나씩 맞는다");
            }
        }

        [Test]
        public void TwoStrikePassiveOnAttack_LungesBeforeEachOfItsHits()
        {
            var jab = Passive(SkillTrigger.OnAttack, TargetType.SingleEnemy,
                new DamageEffect(10, targetType: TargetType.SingleEnemy),
                new DamageEffect(10, targetType: TargetType.SingleEnemy));
            var setup = Setup(Player(atk: 100, skills: jab), Enemy(0), Enemy(1));
            var script = BattleRecorder.Record(setup, new TemporaryBattleRules());
            var firstTurn = script.Groups.SkipWhile(group => group.Cues[0].Kind != CueKind.TurnStart)
                .TakeWhile(group => group.Cues[0].Kind != CueKind.TurnStart || group.Cues[0].UnitId == 0).ToArray();
            var kinds = firstTurn.Where(group => group.Cues[0].Kind == CueKind.Lunge || group.Cues[0].Kind == CueKind.Hit)
                .Select(group => group.Cues[0].Kind).ToArray();

            CollectionAssert.AreEqual(new[] { CueKind.Lunge, CueKind.Hit, CueKind.Lunge, CueKind.Hit, CueKind.Lunge, CueKind.Hit }, kinds,
                "패시브의 두 피격과 기본 공격은 저마다 돌진한 뒤 맞는다");
        }

        [Test]
        public void MultiHitAllEnemies_ShowsEachHitTogether()
        {
            var setup = Setup(Player(atk: 100, energy: new EnergySetup(3, 3, 0, 0), skills: Skill(1, TargetType.AllEnemies, hits: 2)), Enemy(0), Enemy(1), Enemy(2));
            var script = BattleRecorder.Record(setup, new TemporaryBattleRules());
            var hits = HitGroups(script).Take(2).ToArray();

            CollectionAssert.AreEqual(new[] { 1, 2, 3 }, hits[0]);
            CollectionAssert.AreEqual(new[] { 1, 2, 3 }, hits[1]);
        }

        /// <summary>피격이 든 묶음마다 맞은 유닛 번호.</summary>
        private static IEnumerable<int[]> HitGroups(PlaybackScript script)
        {
            return script.Groups.Select(group => group.Cues.Where(cue => cue.Kind == CueKind.Hit || cue.Kind == CueKind.Miss).Select(cue => cue.UnitId.Value).OrderBy(id => id).ToArray())
                .Where(ids => ids.Length > 0);
        }

        [Test]
        public void CycleSpeed_StepsThroughRepeatedOptions()
        {
            var script = Record("damage");
            var repeated = PlaybackScript.Build(script.Start, new BattleEvent[0], script.Final, script.Result, new[] { 1, 2, 2, 3 }, 1);
            var cursor = new PlaybackCursor(repeated, Timing());

            CollectionAssert.AreEqual(new[] { 2, 2, 3, 1 }, new[] { cursor.CycleSpeed(), cursor.CycleSpeed(), cursor.CycleSpeed(), cursor.CycleSpeed() });
        }

        [Test]
        public void Cursor_RejectsAPlaybackLongerThanItCanCount()
        {
            var timing = Timing();
            timing.BattleEndMs = int.MaxValue;
            Assert.Throws<ArgumentException>(() => new PlaybackCursor(Record("damage"), timing));
        }

        [Test]
        public void Advance_RejectsNaN()
        {
            var cursor = new PlaybackCursor(Record("damage"), Timing());
            Assert.Throws<ArgumentOutOfRangeException>(() => cursor.Advance(double.NaN));
            cursor.Advance(1);
            Assert.Greater(cursor.PositionMs, 0);
        }

        [Test]
        public void LongLunge_StillEndsThePlayback()
        {
            var script = Record("damage");
            var timing = Timing();
            timing.LungeMs = 2000;
            var cursor = new PlaybackCursor(script, timing);
            var started = new List<int>();
            while (!cursor.IsFinished) started.AddRange(cursor.Advance(0.05));

            foreach (var group in started)
            {
                for (var i = 0; i < script.Groups[group].Cues.Count; i++) Assert.IsTrue(cursor.Moment(group, i).IsOver, script.Groups[group].Cues[i].Kind.ToString());
            }
        }

        [Test]
        public void Lunge_HandsOverWhereTheTimingSays()
        {
            var script = Record("damage");
            var timing = Timing();
            timing.LungeMs = 500;
            timing.LungeImpactMs = 150;
            var cursor = new PlaybackCursor(script, timing);
            var group = script.Groups.Select((g, i) => (g, i)).First(item => item.g.Cues[0].Kind == CueKind.Lunge).i;

            Assert.AreEqual(0.3, cursor.Moment(group, 0).HandOverProgress, 1e-9);
            Assert.AreEqual(1, cursor.Moment(group + 1, 0).HandOverProgress, "돌진 말고는 끝날 때 넘긴다");
        }

        [Test]
        public void HealsAndShields_CarryTheEventValues()
        {
            var (script, state) = SkillBattleWithActions();
            var cues = script.Groups.SelectMany(group => group.Cues).ToDictionary(cue => cue.Seq + " " + cue.Kind);
            var healed = state.Events.Where(e => e.Type == EventType.Healed).ToList();
            var shielded = state.Events.Where(e => e.Type == EventType.ShieldChanged).ToList();

            CollectionAssert.IsNotEmpty(healed, "스킬 판은 회복한다");
            CollectionAssert.IsNotEmpty(shielded, "스킬 판은 쉴드를 얻는다");
            foreach (var e in healed)
            {
                var payload = (HealedPayload)e.Payload;
                var cue = cues[e.Seq + " " + CueKind.Heal];
                Assert.AreEqual((e.TargetId, payload.Applied, payload.Hp), (cue.UnitId, cue.Applied, cue.HpAfter), "seq " + e.Seq);
            }

            foreach (var e in shielded)
            {
                var payload = (ShieldChangedPayload)e.Payload;
                var cue = cues[e.Seq + " " + CueKind.ShieldGain];
                Assert.AreEqual((e.TargetId, payload.Applied, payload.Shield), (cue.UnitId, cue.Applied, cue.ShieldAfter), "seq " + e.Seq);
            }
        }

        [Test]
        public void Passives_ShowOnlyTheirEffects()
        {
            var (script, state) = SkillBattleWithActions();
            var passives = state.Events.Where(e => e.Type == EventType.PassiveTriggered).Select(e => e.Seq).ToList();

            CollectionAssert.IsNotEmpty(passives);
            CollectionAssert.IsEmpty(script.Groups.SelectMany(group => group.Cues).Where(cue => passives.Contains(cue.Seq)));
            CollectionAssert.IsEmpty(script.Skipped);

            var model = new PlaybackModel(script);
            foreach (var cue in script.Groups.SelectMany(group => group.Cues)) model.Apply(cue);
            AssertSame(script.Final, model.Units);
        }

        [Test]
        public void HitsByAnotherActor_StartANewGroup()
        {
            var (script, state) = RecordWithState("damage");
            var byPlayer = state.Events.First(e => e.Type == EventType.Damaged && e.ActorId == 0);
            var byEnemy = state.Events.First(e => e.Type == EventType.Damaged && e.ActorId != 0);
            var end = state.Events.Last();

            var mixed = PlaybackScript.Build(script.Start, new[] { byPlayer, byEnemy, end }, script.Final, script.Result, script.SpeedOptions, script.Speed);

            Assert.AreEqual(3, mixed.Groups.Count, "반격처럼 대상 지정 없이 이어진 다른 공격자의 피격은 따로 보인다");
            Assert.AreEqual(byPlayer.Seq, mixed.Groups[0].Cues.Last().Seq);
            Assert.AreEqual(byEnemy.Seq, mixed.Groups[1].Cues.Last().Seq);
        }

        [Test]
        public void Lists_CannotBeChangedFromOutside()
        {
            var script = Record("damage");

            Assert.IsNotInstanceOf<IList<PlaybackGroup>>(script.Groups);
            Assert.IsNotInstanceOf<IList<PlaybackCue>>(script.Groups[0].Cues);
            Assert.IsNotInstanceOf<IList<UnitSnapshot>>(script.Final);
            Assert.IsNotInstanceOf<IList<int>>(script.SpeedOptions);
            Assert.IsNotInstanceOf<IList<UnitSnapshot>>(new PlaybackModel(script).Units);
            var cursor = new PlaybackCursor(script, Timing());
            Assert.IsNotInstanceOf<IList<int>>(cursor.Advance(1));
            Assert.IsNotInstanceOf<IList<int>>(cursor.SkipToEnd());
            Assert.IsNotInstanceOf<IList<int>>(cursor.Advance(1), "끝난 뒤의 빈 목록도");
        }

        private static PlaybackTiming With(PlaybackTiming timing, Action<PlaybackTiming> change)
        {
            change(timing);
            return timing;
        }

        private static BattleEvent NewEvent(int seq, EventType type, int? actorId, int? targetId, object payload)
        {
            var ctor = typeof(BattleEvent).GetConstructors(BindingFlags.NonPublic | BindingFlags.Instance).Single();
            return (BattleEvent)ctor.Invoke(new object[] { seq, type, actorId, targetId, null, payload, null });
        }

        [TestCaseSource(nameof(Names))]
        public void Cursor_PlaysEveryGroupOnceInOrder(string name)
        {
            var script = Record(name);
            var cursor = new PlaybackCursor(script, Timing());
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
                var cursor = new PlaybackCursor(script, Timing());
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
            var cursor = new PlaybackCursor(script, Timing());
            var started = cursor.Advance(2).ToList();
            started.AddRange(cursor.SkipToEnd());

            CollectionAssert.AreEqual(Enumerable.Range(0, script.Groups.Count), started);
        }

        [Test]
        public void Speed_IsOneOfTheOptionsAndScalesTime()
        {
            var script = Record("damage");
            var cursor = new PlaybackCursor(script, Timing());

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
            var timing = With(Timing(), t => { t.HitMs = 100; t.ShieldBreakMs = 900; });
            var cursor = new PlaybackCursor(script, timing);
            var group = script.Groups.Select((g, i) => (g, i)).First(item => item.g.Cues.Any(cue => cue.Kind == CueKind.ShieldBreak)).i;

            Assert.AreEqual(900, cursor.DurationMs(group));
            Assert.AreEqual(cursor.StartMs(group) + 900, cursor.StartMs(group + 1));
            Assert.AreEqual(Enumerable.Range(0, script.Groups.Count).Sum(cursor.DurationMs), cursor.TotalMs);
        }

        [Test]
        public void Lunge_HandsOverAtImpactAndKeepsMoving()
        {
            var script = Record("damage");
            var timing = With(Timing(), t => { t.LungeMs = 300; t.LungeImpactMs = 120; });
            var cursor = new PlaybackCursor(script, timing);
            var group = script.Groups.Select((g, i) => (g, i)).First(item => item.g.Cues[0].Kind == CueKind.Lunge).i;

            Assert.AreEqual(120, cursor.DurationMs(group));
            cursor.Advance((cursor.StartMs(group + 1) + 1) / 1000.0);
            Assert.Less(cursor.Moment(group, 0).Progress, 1, "피격이 시작해도 돌진은 돌아오는 중이다");

            Assert.AreEqual(300, new PlaybackCursor(script, With(Timing(), t => { t.LungeMs = 300; t.LungeImpactMs = 900; })).DurationMs(group));
            Assert.Throws<ArgumentException>(() => new PlaybackCursor(script, With(Timing(), t => t.LungeImpactMs = -1)));
        }

        [Test]
        public void Moment_GoesFromZeroToOne()
        {
            var script = Record("damage");
            var timing = Timing();
            var cursor = new PlaybackCursor(script, timing);
            var cue = script.Groups[1].Cues[0];
            Assert.AreNotEqual(CueKind.Lunge, cue.Kind);

            Assert.AreEqual(0, cursor.Moment(1, 0).Progress);
            Assert.AreEqual(0, cursor.Moment(1, 0).ElapsedMs);
            cursor.Advance((cursor.StartMs(1) + timing.Of(cue.Kind) / 2.0) / 1000);
            Assert.AreEqual(0.5, cursor.Moment(1, 0).Progress, 1e-9);
            Assert.AreEqual(timing.Of(cue.Kind) / 2.0, cursor.Moment(1, 0).ElapsedMs, 1e-9);
            cursor.SkipToEnd();
            Assert.IsTrue(cursor.Moment(1, 0).IsOver);
        }

        [Test]
        public void Moment_OfAZeroLengthCue_IsZeroBeforeItsStart()
        {
            var script = Record("damage");
            var cursor = new PlaybackCursor(script, With(Timing(), t => t.TurnStartMs = 0));
            var group = script.Groups.Select((g, i) => (g, i)).First(item => item.g.Cues[0].Kind == CueKind.TurnStart && item.i > 3).i;

            Assert.AreEqual(0, cursor.Moment(group, 0).Progress, "시작 전");
            cursor.Advance(cursor.StartMs(group) / 1000.0 + 0.001);
            Assert.AreEqual(1, cursor.Moment(group, 0).Progress);
        }

        [Test]
        public void Timing_IsCopiedWhenTheCursorIsMade()
        {
            var script = Record("damage");
            var timing = Timing();
            var cursor = new PlaybackCursor(script, timing);
            var total = cursor.TotalMs;
            timing.HitMs = 5000;

            Assert.AreEqual(total, cursor.TotalMs);
            var hit = script.Groups.Select((g, i) => (g, i)).First(item => item.g.Cues[0].Kind == CueKind.Hit).i;
            Assert.AreEqual(400, cursor.Moment(hit, 0).DurationMs);
        }

        [Test]
        public void Blink_AlternatesByTheInterval()
        {
            var cue = Record("damage").Groups[0].Cues[0];

            Assert.IsTrue(new CueMoment(cue, 0, 600, 0, 1).BlinkOn(60));
            Assert.IsTrue(new CueMoment(cue, 59, 600, 0.1, 1).BlinkOn(60));
            Assert.IsFalse(new CueMoment(cue, 60, 600, 0.1, 1).BlinkOn(60));
            Assert.IsTrue(new CueMoment(cue, 120, 600, 0.2, 1).BlinkOn(60));
            Assert.IsFalse(new CueMoment(cue, 1, 600, 0, 1).BlinkOn(0), "0 이하는 1ms 간격");
        }

        [Test]
        public void BadInput_IsRejected()
        {
            var script = Record("damage");

            Assert.Throws<ArgumentException>(() => new PlaybackCursor(script, With(Timing(), t => t.HitMs = -1)));
            Assert.Throws<ArgumentOutOfRangeException>(() => new PlaybackCursor(script, Timing()).Advance(-1));
            Assert.Throws<ArgumentException>(() => PlaybackScript.Build(script.Start, new BattleEvent[0], script.Final, Result.None, script.SpeedOptions, 1));
            Assert.Throws<ArgumentException>(() => PlaybackScript.Build(script.Start, new BattleEvent[0], script.Final.Take(1).ToArray(), Result.Win, script.SpeedOptions, 1));
            Assert.Throws<ArgumentException>(() => PlaybackScript.Build(script.Start, new BattleEvent[0], script.Final, Result.Win, script.SpeedOptions, 5));
            Assert.Throws<ArgumentException>(() => PlaybackScript.Build(script.Start, new BattleEvent[0], script.Final, Result.Win, new[] { 0, 1 }, 1));
            Assert.Throws<ArgumentException>(() => PlaybackScript.Build(script.Start, new BattleEvent[0], script.Final, Result.Win, new[] { -2, 1 }, 1));
            Assert.Throws<ArgumentException>(() => PlaybackScript.Build(script.Start, new BattleEvent[0], script.Final, Result.Win, new int[0], 1));

            var unfinished = new BattleSimulation(DamageBattle(), new TemporaryBattleRules());
            Assert.Throws<ArgumentException>(() => PlaybackScript.Build(script.Start, unfinished.State, script.SpeedOptions));
        }
    }
}
