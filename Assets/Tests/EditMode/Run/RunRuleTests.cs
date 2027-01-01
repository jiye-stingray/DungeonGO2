using System;
using System.Collections.Generic;
using System.Linq;
using DungeonGO2.Battle;
using DungeonGO2.Run;
using NUnit.Framework;

namespace DungeonGO2.Tests.EditMode.Run
{
    /// <summary>기획서 10 의 규칙 번호마다. 테스트 이름 앞의 번호가 규칙 번호다.</summary>
    public class RunRuleTests
    {
        private const string Stats3 = "{\"choices\":3,\"gradeWeights\":{\"Common\":70,\"Rare\":25,\"Legendary\":5},\"maxLevel\":3,\"augments\":[";

        // ---------- 1. 3택이 뜨는 때 ----------

        [Test]
        public void R1_1_OfferAfterEveryWin_ButNotAfterTheLast()
        {
            var run = new RunSession(RunFixture.Trial, 7);
            var offers = 0;
            while (!run.IsOver)
            {
                Assert.That(run.Phase, Is.EqualTo(RunPhase.Battle));
                var last = run.State.BattleIndex == RunFixture.Trial.BattleCount - 1;
                run.FinishBattle(Result.Win, run.State.Hp);
                if (last) break;

                Assert.That(run.Phase, Is.EqualTo(RunPhase.Offer));
                Assert.That(run.Offer.OfferIndex, Is.EqualTo(offers));
                Assert.That(run.Offer.AugmentIds.Count, Is.EqualTo(3));
                offers++;
                run.Submit(RunChoice.Skip);
            }

            Assert.That(run.Phase, Is.EqualTo(RunPhase.Won));
            Assert.That(offers, Is.EqualTo(4));
            Assert.That(run.Offer, Is.Null);
            Assert.That(run.Choices(), Is.Empty);
        }

        [Test]
        public void R1_1_Lose_EndsTheRunWithoutOffer()
        {
            var run = new RunSession(RunFixture.Trial, 7);
            run.FinishBattle(Result.Lose, 0);

            Assert.That(run.Phase, Is.EqualTo(RunPhase.Lost));
            Assert.That(run.IsOver, Is.True);
            Assert.That(run.Choices(), Is.Empty);
            Assert.That(run.State.Hp, Is.EqualTo(0));
            Assert.That(() => run.PrepareBattle(), Throws.InvalidOperationException);
            Assert.That(() => run.FinishBattle(Result.Win, 10), Throws.InvalidOperationException);
        }

        /// <summary>이긴 판에 엘리트나 보스가 있으면 희귀 이상 한 장을 보장한다. 시험 런은 3판(엘리트)과 5판(보스)이다.</summary>
        [Test]
        public void R1_2_EliteAndBossBattles_GuaranteeRare()
        {
            var data = RunFixture.Trial;

            Assert.That(Enumerable.Range(0, data.BattleCount).Select(data.GuaranteesRare), Is.EqualTo(new[] { false, false, true, false, true }));
        }

        [Test]
        public void R1_3_PickedCard_AppliesFromTheNextBattle()
        {
            var data = OnlyHealData();
            var run = new RunSession(data, 3);
            Assert.That(RunSkills(run.PrepareBattle()), Is.Empty);

            run.FinishBattle(Result.Win, 1000);
            Pick(run, "aug_heal");
            var next = run.PrepareBattle();

            Assert.That(RunSkills(next), Is.EqualTo(new[] { "skill_heal" }));
            Assert.That(next.Seed, Is.EqualTo(RunSeeds.Battle(3, 1)));
        }

        // ---------- 2. 카드 종류 ----------

        /// <summary>패시브는 칸을 쓰지 않는다. 스탯 카드는 고를 때마다 같은 보정이 한 벌씩 쌓인다.</summary>
        [Test]
        public void R2_PassiveTakesNoSlot_StatStacks()
        {
            var data = new RunFixture
            {
                Augments = Stats3 + RunFixture.SkillCard("aug_counter", "Passive", "Common", "passive_counter") + "," + StatCards() + "]}",
                Run = RunFixture.Plan(5, Enumerable.Repeat("trial-1-battle.json", 12).ToArray())
            }.Read();
            var run = new RunSession(data, 11);
            var hpPicks = 0;
            while (run.State.BattleIndex < 10)
            {
                run.FinishBattle(Result.Win, run.State.Hp);
                if (run.Offer.AugmentIds.Contains("aug_counter") && run.Owned.All(card => card.AugmentId != "aug_counter")) Pick(run, "aug_counter");
                else if (run.Offer.AugmentIds.Contains("aug_hp")) { Pick(run, "aug_hp"); hpPicks++; }
                else run.Submit(RunChoice.Skip);
            }

            var counter = run.Owned.Single(card => card.AugmentId == "aug_counter");
            var hp = run.Owned.Single(card => card.AugmentId == "aug_hp");
            Assert.That(counter.SlotIndex, Is.Null);
            Assert.That(hpPicks, Is.GreaterThanOrEqualTo(2));
            Assert.That(hp.Level, Is.EqualTo(hpPicks));
            var modifiers = run.PrepareBattle().Player.Modifiers.Where(modifier => modifier.Source.Kind == StatSourceKind.Run).ToList();
            Assert.That(modifiers.Count, Is.EqualTo(hpPicks));
            Assert.That(modifiers.All(modifier => modifier.Stat == StatType.Hp && modifier.Kind == ModifierKind.Percent && modifier.Value.Tenths == 100 && modifier.Source.Id == hp.Order));
        }

        // ---------- 3, 4-2. 등급과 가중치 ----------

        /// <summary>등급을 가중치로 고르고 그 안에서 같은 확률이다. 판 수 20,000 에서 4 표준편차 안쪽이면 맞는 것으로 본다.</summary>
        [Test]
        public void R3_R4_2_GradeByWeight_ThenEvenWithinGrade()
        {
            var cards = "{\"choices\":1,\"gradeWeights\":{\"Common\":70,\"Rare\":25,\"Legendary\":5},\"maxLevel\":3,\"augments\":[" +
                RunFixture.StatCard("c1", "Common", "Atk", "Percent", "1") + "," + RunFixture.StatCard("c2", "Common", "Hp", "Percent", "1") + "," +
                RunFixture.StatCard("r1", "Rare", "Def", "Percent", "1") + "," + RunFixture.StatCard("l1", "Legendary", "Spd", "Flat", "1") + "]}";
            var counts = FirstOffers(new RunFixture { Augments = cards }.Read(), 20000).GroupBy(ids => ids[0]).ToDictionary(group => group.Key, group => group.Count());

            AssertShare(counts["c1"], 20000, 0.35);
            AssertShare(counts["c2"], 20000, 0.35);
            AssertShare(counts["r1"], 20000, 0.25);
            AssertShare(counts["l1"], 20000, 0.05);
        }

        /// <summary>후보가 없는 등급은 빼고 남은 가중치로 고른다.</summary>
        [Test]
        public void R4_2_GradeWithoutCandidates_IsLeftOut()
        {
            var cards = "{\"choices\":1,\"gradeWeights\":{\"Common\":70,\"Rare\":25,\"Legendary\":5},\"maxLevel\":3,\"augments\":[" +
                RunFixture.StatCard("c1", "Common", "Atk", "Percent", "1") + "," + RunFixture.StatCard("r1", "Rare", "Def", "Percent", "1") + "]}";
            var offers = FirstOffers(new RunFixture { Augments = cards }.Read(), 20000);

            AssertShare(offers.Count(ids => ids[0] == "c1"), 20000, 70.0 / 95);
        }

        // ---------- 4. 카드 뽑기 ----------

        /// <summary>캐릭터·무기가 가진 스킬의 카드는 나오지 않는다. 시험 플레이어에 회복을 캐릭터 스킬로 준다.</summary>
        [Test]
        public void R4_1_CardsOfOwnSkills_AreNotOffered()
        {
            var battle = RunFixture.TrialBattle(1).Replace("\"source\": \"Character\"", "\"source\": \"Character\" }, { \"id\": \"skill_heal\", \"source\": \"Character\"");
            Assert.That(battle, Does.Contain("skill_heal"), "the test battle must give skill_heal");
            var data = new RunFixture { Run = RunFixture.Plan(5, "own.json", "own.json") }.Battle("own.json", battle).Read();

            Assert.That(data.RunSlotCount, Is.EqualTo(1));
            Assert.That(FirstOffers(data, 2000).SelectMany(ids => ids), Has.None.EqualTo("aug_heal"));
            Assert.That(FirstOffers(RunFixture.Trial, 2000).SelectMany(ids => ids), Has.Some.EqualTo("aug_heal"));
        }

        /// <summary>4-1 이 빼는 것은 캐릭터와 무기의 스킬뿐이다. 재능이 준 스킬의 카드는 나온다.</summary>
        [Test]
        public void R4_1_TalentSkill_DoesNotRemoveTheCard()
        {
            var battle = RunFixture.TrialBattle(1).Replace("\"source\": \"Character\"", "\"source\": \"Character\" }, { \"id\": \"passive_last_stand\", \"source\": \"Talent\"");
            Assert.That(battle, Does.Contain("Talent"));
            var data = new RunFixture { Run = RunFixture.Plan(5, "talent.json", "talent.json") }.Battle("talent.json", battle).Read();

            Assert.That(data.OwnSkillIds, Does.Not.Contain("passive_last_stand"));
            Assert.That(FirstOffers(data, 2000).SelectMany(ids => ids), Has.Some.EqualTo("aug_last_stand"));
        }

        [Test]
        public void R4_1_R5_6_EvolvedCard_IsNotOfferedAgain()
        {
            var run = new RunSession(OnlyHealData(battles: 8), 5);
            var seenAfterEvolve = false;
            while (!run.IsOver)
            {
                run.FinishBattle(Result.Win, run.State.Hp);
                if (run.IsOver) break;
                var heal = run.Owned.FirstOrDefault(card => card.AugmentId == "aug_heal");
                if (heal != null && run.IsEvolved(heal)) seenAfterEvolve |= run.Offer.AugmentIds.Contains("aug_heal");
                if (run.Offer.AugmentIds.Contains("aug_heal")) Pick(run, "aug_heal");
                else run.Submit(RunChoice.Skip);
            }

            Assert.That(run.Picks.Count(pick => pick.AugmentId == "aug_heal"), Is.EqualTo(3));
            Assert.That(run.Picks.Last(pick => pick.AugmentId == "aug_heal").Level, Is.EqualTo(3), "the third pick evolves");
            Assert.That(seenAfterEvolve, Is.False);
        }

        /// <summary>태그는 뽑기에 쓰지 않는다. 카드의 태그만 바꾸면 같은 시드의 3택이 그대로다(규칙 4-2).</summary>
        [Test]
        public void R4_2_Tags_DoNotChangeTheDraw()
        {
            var fixture = new RunFixture();
            var retagged = new RunFixture { Augments = fixture.Augments.Replace("\"Heal\"", "\"Burn\"").Replace("\"Poison\"", "\"Energy\"") };
            Assert.That(retagged.Augments, Is.Not.EqualTo(fixture.Augments));

            Assert.That(Offers(retagged.Read()), Is.EqualTo(Offers(RunFixture.Trial)));

            List<string> Offers(RunData data) => Enumerable.Range(1, 40).Select(seed =>
            {
                var run = new RunSession(data, seed);
                var seen = new List<string>();
                while (!run.IsOver)
                {
                    run.FinishBattle(Result.Win, run.State.Hp);
                    if (run.IsOver) break;
                    seen.Add(string.Join(",", run.Offer.AugmentIds));
                    run.Submit(RunChoice.Pick(seed % 3));
                    if (run.Phase == RunPhase.Replace) run.Submit(RunChoice.Replace(2));
                }

                return string.Join(";", seen);
            }).ToList();
        }

        [Test]
        public void R4_3_OneOffer_HasNoDuplicate()
        {
            foreach (var ids in FirstOffers(RunFixture.Trial, 3000)) Assert.That(ids.Distinct().Count(), Is.EqualTo(3));
        }

        /// <summary>런 칸이 비어 있으면 적어도 한 장은 능동 스킬이다. 칸이 다 차면 능동 스킬이 없는 3택도 나온다.</summary>
        [Test]
        public void R4_4_EmptyRunSlot_GuaranteesAnActiveSkill()
        {
            var data = RunFixture.Trial;
            foreach (var ids in FirstOffers(data, 3000)) Assert.That(ids.Any(id => data.Catalog[id].Kind == AugmentKind.ActiveSkill), Is.True);

            var withoutActive = 0;
            for (var seed = 1; seed <= 300; seed++)
            {
                var run = FillActiveSlots(data, seed);
                if (run == null) continue;
                run.FinishBattle(Result.Win, run.State.Hp);
                if (run.Phase == RunPhase.Offer && run.Offer.AugmentIds.All(id => data.Catalog[id].Kind != AugmentKind.ActiveSkill)) withoutActive++;
            }

            Assert.That(withoutActive, Is.GreaterThan(0));
        }

        /// <summary>엘리트·보스 판 뒤에는 세 장이 모두 일반이 되지 않는다. 일반의 가중치를 크게 해서 보장이 없으면 거의 모두 일반이 되게 한다.</summary>
        [Test]
        public void R4_5_AfterEliteOrBoss_AtLeastOneRareOrBetter()
        {
            var augments = new RunFixture().Augments.Replace("\"Common\": 70", "\"Common\": 10000");
            Assert.That(augments, Does.Contain("10000"));
            var elite = new RunFixture { Augments = augments, Run = RunFixture.Plan(5, "trial-3-battle.json", "trial-1-battle.json") }.Read();
            var normal = new RunFixture { Augments = augments, Run = RunFixture.Plan(5, "trial-1-battle.json", "trial-3-battle.json") }.Read();

            var eliteOffers = FirstOffers(elite, 1000);
            var normalOffers = FirstOffers(normal, 1000);

            Assert.That(eliteOffers.All(ids => ids.Any(id => elite.Catalog[id].Grade != AugmentGrade.Common)), Is.True);
            Assert.That(normalOffers.Count(ids => ids.All(id => normal.Catalog[id].Grade == AugmentGrade.Common)), Is.GreaterThan(900));
            var run = new RunSession(elite, 1);
            run.FinishBattle(Result.Win, 1000);
            Assert.That(run.Offer.GuaranteeRare, Is.True);
        }

        /// <summary>희귀 이상 카드가 하나도 없으면 보장할 수 없다. 3택은 그대로 뜨고 보장했다고 적지 않는다.</summary>
        [Test]
        public void R4_5_WithoutAnyRareCard_TheOfferSaysNoGuarantee()
        {
            var commons = RunFixture.Cards().Replace("\"grade\":\"Rare\"", "\"grade\":\"Common\"").Replace("\"grade\":\"Legendary\"", "\"grade\":\"Common\"").Replace("\"CritRate\",\"kind\":\"Flat\"", "\"Atk\",\"kind\":\"Flat\"");
            var data = new RunFixture { Augments = commons, Run = RunFixture.Plan(5, "trial-3-battle.json", "trial-1-battle.json") }.Read();
            Assert.That(data.Catalog.Augments.All(card => card.Grade == AugmentGrade.Common), Is.True);
            Assert.That(data.GuaranteesRare(0), Is.True);

            var run = new RunSession(data, 1);
            run.FinishBattle(Result.Win, 1000);

            Assert.That(run.Offer.AugmentIds.Count, Is.EqualTo(3));
            Assert.That(run.Offer.GuaranteeRare, Is.False);
        }

        /// <summary>능동 보장으로 첫 장이 회복이어도 자리를 섞어 세 자리에 고루 나온다.</summary>
        [Test]
        public void R4_6_PositionsAreShuffled()
        {
            var positions = FirstOffers(OnlyHealData(), 3000).Select(ids => ids.ToList().IndexOf("aug_heal")).GroupBy(at => at).ToDictionary(group => group.Key, group => group.Count());

            foreach (var at in new[] { 0, 1, 2 }) AssertShare(positions[at], 3000, 1.0 / 3);
        }

        /// <summary>같은 런 시드와 같은 선택이면 같은 런이다.</summary>
        [Test]
        public void R4_8_SameSeedAndChoices_SameRun()
        {
            var a = RunFixture.WinAll(RunFixture.Trial, 42, first: 1);
            var b = RunFixture.WinAll(RunFixture.Trial, 42, first: 1);
            var c = RunFixture.WinAll(RunFixture.Trial, 43, first: 1);

            Assert.That(Describe(a), Is.EqualTo(Describe(b)));
            Assert.That(Describe(a), Is.Not.EqualTo(Describe(c)));
        }

        /// <summary>실제로 전투를 돌린 런과 전투 없이 결과만 넣은 런이 같은 3택을 본다. 전투의 난수 사용과 남은 HP 가 카드에 닿지 않는다.</summary>
        [Test]
        public void R4_8_BattleRandomness_DoesNotChangeOffers()
        {
            var data = new RunFixture { Run = RunFixture.Plan(5, "trial-1-battle.json", "trial-1-battle.json", "trial-1-battle.json") }.Read();
            for (var seed = 1; seed <= 20; seed++)
            {
                var fought = new RunSession(data, seed);
                var faked = new RunSession(data, seed);
                while (!fought.IsOver)
                {
                    var setup = fought.PrepareBattle();
                    Assert.That(setup.Seed, Is.EqualTo(RunSeeds.Battle(seed, fought.State.BattleIndex)));
                    var (result, hp) = Fight(setup);
                    Assert.That(result, Is.EqualTo(Result.Win), "trial-1 is an easy battle");
                    fought.FinishBattle(result, hp);
                    faked.FinishBattle(Result.Win, 1);
                    if (fought.IsOver) break;

                    Assert.That(fought.Offer.AugmentIds, Is.EqualTo(faked.Offer.AugmentIds));
                    fought.Submit(RunChoice.Pick(2));
                    faked.Submit(RunChoice.Pick(2));
                    if (fought.Phase == RunPhase.Replace) { fought.Submit(fought.Choices()[0]); faked.Submit(faked.Choices()[0]); }
                }
            }

            Assert.That(RunSeeds.Battle(5, 0), Is.Not.EqualTo(RunSeeds.Battle(5, 1)));
            Assert.That(RunSeeds.Battle(5, 0), Is.Not.EqualTo(RunSeeds.Battle(6, 0)));
        }

        /// <summary>떠 있는 3택은 상태에 저장되어, 카드 묶음의 가중치가 바뀐 뒤에 이어도 그대로다.</summary>
        [Test]
        public void R4_9_SavedOffer_IsKeptOnRestore()
        {
            var run = new RunSession(RunFixture.Trial, 9);
            run.FinishBattle(Result.Win, 700);
            var saved = run.State;

            var changed = new RunFixture { Augments = new RunFixture().Augments.Replace("\"Common\": 70", "\"Common\": 1") }.Read();
            var restored = RunSession.Restore(changed, saved);

            Assert.That(restored.Offer.AugmentIds, Is.EqualTo(run.Offer.AugmentIds));
            Assert.That(restored.State.Hp, Is.EqualTo(run.State.Hp));
            Assert.That(restored.Choices(), Is.EqualTo(run.Choices()));
        }

        [Test]
        public void R4_9_RestoredRun_ContinuesLikeTheOriginal()
        {
            var original = RunFixture.WinAll(RunFixture.Trial, 21, untilBattle: 2);
            original.FinishBattle(Result.Win, original.State.Hp);
            var copy = RunSession.Restore(RunFixture.Trial, original.State);

            foreach (var run in new[] { original, copy })
            {
                run.Submit(RunChoice.Pick(0));
                if (run.Phase == RunPhase.Replace) run.Submit(run.Choices()[1]);
                run.FinishBattle(Result.Win, run.State.Hp);
            }

            Assert.That(Describe(copy), Is.EqualTo(Describe(original)));
        }

        /// <summary>교체는 런 칸이 모두 찼고 새 능동 스킬을 골랐을 때만 뜬다. 그렇지 않은 교체 상태는 잇지 않는다(규칙 6-2).</summary>
        [Test]
        public void R6_2_ReplaceStateWithoutFullSlotsOrANewActive_IsRejected()
        {
            var data = ThreeActivesData();
            var offer = new AugmentOffer(0, new[] { "aug_war_cry", "aug_heal", "aug_atk" }, false);
            RunState Replace(int pendingPick, params OwnedAugment[] owned) =>
                new RunState(1, RunPhase.Replace, 0, 1000, 1000, 2, owned, offer, pendingPick, Array.Empty<RunPick>());
            var full = new[] { new OwnedAugment("aug_heal", 1, 0, 2), new OwnedAugment("aug_venom", 1, 1, 3) };

            Assert.That(() => RunSession.Restore(data, Replace(0, new OwnedAugment("aug_heal", 1, 0, 2))), Throws.ArgumentException.With.Message.Contains("every run slot"));
            Assert.That(() => RunSession.Restore(data, Replace(1, full)), Throws.ArgumentException.With.Message.Contains("new active skill"));
            Assert.That(() => RunSession.Restore(data, Replace(2, full)), Throws.ArgumentException.With.Message.Contains("new active skill"));
            Assert.That(RunSession.Restore(data, Replace(0, full)).Choices(), Is.EqualTo(new[] { RunChoice.Replace(2), RunChoice.Replace(3), RunChoice.Cancel }));
        }

        /// <summary>뽑기가 만들 수 없는 3택을 가진 상태는 잇지 않는다(규칙 1-1, 4-1, 4-5, 5-6, 9-1).</summary>
        [Test]
        public void R4_9_OfferThatTheDrawCannotMake_IsRejected()
        {
            var data = RunFixture.Trial;
            RunState State(RunPhase phase, int battleIndex, IEnumerable<OwnedAugment> owned, AugmentOffer offer) =>
                new RunState(1, phase, battleIndex, 1000, 1000, 2, owned, offer, null, Array.Empty<RunPick>());
            var plain = new AugmentOffer(0, new[] { "aug_heal", "aug_atk_training", "aug_hp_training" }, false);
            var none = Array.Empty<OwnedAugment>();

            Assert.That(() => RunSession.Restore(data, State(RunPhase.Offer, 4, none, plain)), Throws.ArgumentException.With.Message.Contains("last battle"));
            var evolved = new[] { new OwnedAugment("aug_heal", 3, 0, 2) };
            Assert.That(() => RunSession.Restore(data, State(RunPhase.Offer, 0, evolved, plain)), Throws.ArgumentException.With.Message.Contains("evolved"));
            var rare = new AugmentOffer(0, new[] { "aug_heal", "aug_atk_training", "aug_hp_training" }, true);
            Assert.That(() => RunSession.Restore(data, State(RunPhase.Offer, 0, none, rare)), Throws.ArgumentException.With.Message.Contains("guaranteeRare must be false"));
            Assert.That(() => RunSession.Restore(data, State(RunPhase.Won, 4, evolved, null)), Throws.ArgumentException.With.Message.Contains("ended run"));
            var fourth = new AugmentOffer(3, new[] { "aug_heal", "aug_atk_training", "aug_hp_training" }, false);
            Assert.That(() => RunSession.Restore(data, State(RunPhase.Offer, 3, none, plain)), Throws.ArgumentException.With.Message.Contains("offerIndex"));
            var two = new AugmentOffer(0, new[] { "aug_heal", "aug_atk_training" }, false);
            Assert.That(() => RunSession.Restore(data, State(RunPhase.Offer, 0, none, two)), Throws.ArgumentException.With.Message.Contains("must have 3"));
            var afterElite = new AugmentOffer(2, new[] { "aug_heal", "aug_atk_training", "aug_hp_training" }, false);
            Assert.That(() => RunSession.Restore(data, State(RunPhase.Offer, 2, none, afterElite)), Throws.ArgumentException.With.Message.Contains("guaranteeRare must be true"));
            var hp0 = new RunState(1, RunPhase.Battle, 1, 0, 1000, 0, none, null, null, Array.Empty<RunPick>());
            Assert.That(() => RunSession.Restore(data, hp0), Throws.ArgumentException.With.Message.Contains("at least 1 hp"));
            var wrongMax = new RunState(1, RunPhase.Battle, 1, 900, 1200, 0, none, null, null, Array.Empty<RunPick>());
            Assert.That(() => RunSession.Restore(data, wrongMax), Throws.ArgumentException.With.Message.Contains("maxHp"));
            Assert.That(RunSession.Restore(data, State(RunPhase.Offer, 3, none, fourth)).Phase, Is.EqualTo(RunPhase.Offer));
            Assert.That(() => RunSession.Restore(data, State(RunPhase.Won, 0, none, null)), Throws.ArgumentException.With.Message.Contains("won run"));
            var tooHigh = new[] { new OwnedAugment("aug_atk_training", 1000000, 0, null) };
            Assert.That(() => RunSession.Restore(data, State(RunPhase.Battle, 1, tooHigh, null)), Throws.ArgumentException.With.Message.Contains("more levels"));
            var unknownPick = new RunState(1, RunPhase.Battle, 1, 1000, 1000, 0, none, null, null, new[] { new RunPick(0, "aug_nope", 1, null) });
            Assert.That(() => RunSession.Restore(data, unknownPick), Throws.ArgumentException.With.Message.Contains("unknown augment: aug_nope"));
            var noActive = new AugmentOffer(3, new[] { "aug_counter", "aug_atk_training", "aug_hp_training" }, false);
            Assert.That(() => RunSession.Restore(data, State(RunPhase.Offer, 3, none, noActive)), Throws.ArgumentException.With.Message.Contains("needs an active skill"));
        }

        /// <summary>하나뿐인 희귀 이상 카드가 진화해 후보에서 빠지면, 엘리트 판 뒤의 3택도 보장 없이 뜨고 그 상태를 그대로 잇는다.</summary>
        [Test]
        public void R4_9_OfferWithoutRareCandidates_RestoresAfterAnElite()
        {
            var cards = RunFixture.Cards().Replace("\"grade\":\"Rare\"", "\"grade\":\"Common\"").Replace("\"CritRate\",\"kind\":\"Flat\"", "\"Atk\",\"kind\":\"Flat\"");
            var data = new RunFixture { Augments = cards, Run = RunFixture.Plan(5, "trial-1-battle.json", "trial-3-battle.json", "trial-1-battle.json") }.Read();
            var rare = data.Catalog.Augments.Where(card => card.Grade != AugmentGrade.Common).ToList();
            Assert.That(rare.Select(card => card.Id), Is.EqualTo(new[] { "aug_cleave" }));

            var owned = new[] { new OwnedAugment("aug_cleave", 3, 0, 2) };
            var state = new RunState(1, RunPhase.Battle, 1, 1000, 1000, 1, owned, null, null, Array.Empty<RunPick>());
            var run = RunSession.Restore(data, state);
            run.FinishBattle(Result.Win, 900);

            Assert.That(run.Offer.GuaranteeRare, Is.False);
            Assert.That(RunSession.Restore(data, run.State).Offer.AugmentIds, Is.EqualTo(run.Offer.AugmentIds));
        }

        /// <summary>캐릭터·무기가 가진 스킬의 카드가 3택에 있는 상태는 잇지 않는다(규칙 4-1).</summary>
        [Test]
        public void R4_9_OfferWithTheCharactersOwnSkill_IsRejected()
        {
            var battle = RunFixture.TrialBattle(1).Replace("\"source\": \"Character\"", "\"source\": \"Character\" }, { \"id\": \"skill_heal\", \"source\": \"Character\"");
            var fixture = new RunFixture { Run = RunFixture.Plan(5, "heal.json", "heal.json") }.Battle("heal.json", battle);
            var data = fixture.Read();
            Assert.That(data.OwnSkillIds, Does.Contain("skill_heal"));
            var offer = new AugmentOffer(0, new[] { "aug_heal", "aug_atk_training", "aug_hp_training" }, false);
            var state = new RunState(1, RunPhase.Offer, 0, 1000, 1000, 0, Array.Empty<OwnedAugment>(), offer, null, Array.Empty<RunPick>());

            Assert.That(() => RunSession.Restore(data, state), Throws.ArgumentException.With.Message.Contains("already has"));
        }

        [Test]
        public void R4_9_WrongState_IsRejected()
        {
            var run = new RunSession(RunFixture.Trial, 1);
            var s = run.State;
            RunState With(IEnumerable<OwnedAugment> owned, RunPhase phase = RunPhase.Battle, AugmentOffer offer = null) =>
                new RunState(s.RunSeed, phase, 0, s.Hp, s.MaxHp, 5, owned, offer, null, s.Picks);

            Assert.That(() => RunSession.Restore(RunFixture.Trial, With(new[] { new OwnedAugment("aug_none", 1, 0, null) })), Throws.ArgumentException.With.Message.Contains("unknown augment"));
            Assert.That(() => RunSession.Restore(RunFixture.Trial, With(new[] { new OwnedAugment("aug_heal", 1, 0, 1) })), Throws.ArgumentException.With.Message.Contains("not in a run slot"));
            Assert.That(() => RunSession.Restore(RunFixture.Trial, With(new[] { new OwnedAugment("aug_heal", 1, 0, 3) })), Throws.ArgumentException.With.Message.Contains("from the front"));
            Assert.That(() => RunSession.Restore(RunFixture.Trial, With(new[] { new OwnedAugment("aug_heal", 4, 0, 2) })), Throws.ArgumentException.With.Message.Contains("past the evolving level"));
            Assert.That(() => RunSession.Restore(RunFixture.Trial, With(new[] { new OwnedAugment("aug_counter", 1, 0, 2) })), Throws.ArgumentException.With.Message.Contains("wrong slotIndex"));
            Assert.That(() => RunSession.Restore(RunFixture.Trial, With(Array.Empty<OwnedAugment>(), RunPhase.Offer)), Throws.ArgumentException.With.Message.Contains("offer is only"));
        }

        // ---------- 5. 중복과 진화 ----------

        /// <summary>같은 카드를 고르면 레벨 2, 한 번 더 고르면 진화한 스킬이 같은 칸에 든다. 얻은 순서도 그대로다.</summary>
        [Test]
        public void R5_LevelTwo_ThenEvolve_InTheSameSlot()
        {
            var run = new RunSession(OnlyHealData(), 2);
            var levels = new List<int>();
            for (var i = 0; i < 3; i++)
            {
                run.FinishBattle(Result.Win, run.State.Hp);
                Pick(run, "aug_heal");
                var heal = run.Owned.Single(card => card.AugmentId == "aug_heal");
                levels.Add(heal.Level);
                Assert.That(heal.SlotIndex, Is.EqualTo(2));
                Assert.That(heal.Order, Is.EqualTo(0));
                Assert.That(RunSkills(run.PrepareBattle()), Is.EqualTo(new[] { i < 2 ? "skill_heal" : "skill_heal_evolved" }));
            }

            Assert.That(levels, Is.EqualTo(new[] { 1, 2, 3 }));
            Assert.That(run.Picks.Select(pick => pick.Level), Is.EqualTo(new[] { 1, 2, 3 }));
        }

        /// <summary>패시브가 진화해도 발동 순서(얻은 순서)는 그대로다(규칙 5-5).</summary>
        [Test]
        public void R5_5_EvolvedPassive_KeepsItsOrder()
        {
            var data = RunFixture.Trial;
            var owned = new[] { new OwnedAugment("aug_counter", 2, 0, null), new OwnedAugment("aug_toxic_touch", 1, 1, null) };
            var offer = new AugmentOffer(1, new[] { "aug_counter", "aug_heal", "aug_atk_training" }, false);
            var run = RunSession.Restore(data, new RunState(1, RunPhase.Offer, 1, 1000, 1000, 2, owned, offer, null, Array.Empty<RunPick>()));

            Assert.That(RunSkills(RunSession.Restore(data, new RunState(1, RunPhase.Battle, 1, 1000, 1000, 2, owned, null, null, Array.Empty<RunPick>())).PrepareBattle()),
                Is.EqualTo(new[] { "passive_counter", "passive_toxic_touch" }));
            Pick(run, "aug_counter");

            Assert.That(run.Owned.Single(card => card.AugmentId == "aug_counter").Order, Is.EqualTo(0));
            Assert.That(RunSkills(run.PrepareBattle()), Is.EqualTo(new[] { "passive_counter_evolved", "passive_toxic_touch" }));
        }

        // ---------- 6. 능동 스킬 칸 ----------

        /// <summary>
        /// 새 능동 스킬은 가장 작은 빈 런 칸에 든다. 칸이 차면 교체가 뜨고, 고를 수 있는 것은 런 칸뿐이다. 취소하면 같은 3택으로 돌아가고,
        /// 바꾸면 버린 카드는 레벨까지 사라진다. 전투가 주는 칸도 런이 정한 칸과 같다.
        /// </summary>
        [Test]
        public void R6_Slots_Replace_Cancel_AndTheBattleSlots()
        {
            var data = ThreeActivesData();
            var checkedReplace = false;
            for (var seed = 1; seed <= 50 && !checkedReplace; seed++)
            {
                var run = new RunSession(data, seed);
                while (!run.IsOver && !checkedReplace)
                {
                    run.FinishBattle(Result.Win, run.State.Hp);
                    var fresh = run.Offer.AugmentIds.FirstOrDefault(id => data.Catalog[id].IsSkill && run.Owned.All(card => card.AugmentId != id));
                    if (fresh == null) { run.Submit(RunChoice.Skip); continue; }

                    var before = run.Owned.Where(card => card.SlotIndex.HasValue).ToList();
                    var offer = run.Offer.AugmentIds;
                    Pick(run, fresh);
                    if (before.Count < 2)
                    {
                        // 6-1: 가장 작은 빈 런 칸. 잠긴 칸(0, 1) 뒤다.
                        Assert.That(run.Owned.Single(card => card.AugmentId == fresh).SlotIndex, Is.EqualTo(2 + before.Count));
                        AssertBattleSlots(run);
                        continue;
                    }

                    // 6-2: 칸이 차서 교체를 기다린다. 런 칸만 고를 수 있다.
                    Assert.That(run.Phase, Is.EqualTo(RunPhase.Replace));
                    Assert.That(run.Choices(), Is.EqualTo(new[] { RunChoice.Replace(2), RunChoice.Replace(3), RunChoice.Cancel }));
                    Assert.That(run.Submit(RunChoice.Replace(1)), Is.False);
                    Assert.That(run.Submit(RunChoice.Pick(0)), Is.False);

                    // 6-4: 취소하면 같은 3택으로 돌아간다.
                    Assert.That(run.Submit(RunChoice.Cancel), Is.True);
                    Assert.That(run.Phase, Is.EqualTo(RunPhase.Offer));
                    Assert.That(run.Offer.AugmentIds, Is.EqualTo(offer));

                    // 6-3: 바꾸면 버린 카드는 사라지고 새 카드가 레벨 1 로 그 칸에 든다.
                    Pick(run, fresh);
                    var dropped = before.Single(card => card.SlotIndex == 2);
                    Assert.That(run.Submit(RunChoice.Replace(2)), Is.True);
                    Assert.That(run.Owned.Any(card => card.AugmentId == dropped.AugmentId), Is.False);
                    var added = run.Owned.Single(card => card.AugmentId == fresh);
                    Assert.That(added.SlotIndex, Is.EqualTo(2));
                    Assert.That(added.Level, Is.EqualTo(1));
                    Assert.That(run.Picks.Last().ReplacedAugmentId, Is.EqualTo(dropped.AugmentId));
                    AssertBattleSlots(run);
                    checkedReplace = true;
                }
            }

            Assert.That(checkedReplace, Is.True, "some seed must fill both run slots and offer a third active skill");
        }

        /// <summary>이미 가진 능동 스킬의 레벨업은 칸이 다 차 있어도 교체를 띄우지 않는다.</summary>
        [Test]
        public void R6_5_LevelUp_NeedsNoSlot()
        {
            var data = ThreeActivesData();
            var checkedLevelUp = false;
            for (var seed = 1; seed <= 100 && !checkedLevelUp; seed++)
            {
                var run = FillActiveSlots(data, seed);
                if (run == null) continue;
                run.FinishBattle(Result.Win, run.State.Hp);
                var mine = run.Offer.AugmentIds.FirstOrDefault(id => run.Owned.Any(card => card.AugmentId == id && card.SlotIndex.HasValue));
                if (mine == null) continue;

                Pick(run, mine);
                Assert.That(run.Phase, Is.EqualTo(RunPhase.Battle));
                Assert.That(run.Owned.Single(card => card.AugmentId == mine).Level, Is.EqualTo(2));
                checkedLevelUp = true;
            }

            Assert.That(checkedLevelUp, Is.True);
        }

        /// <summary>교체로 버린 카드를 다시 얻으면 레벨 1 부터다(규칙 6-3 "레벨까지 사라진다").</summary>
        [Test]
        public void R6_3_DroppedCard_ComesBackAtLevelOne()
        {
            var data = ThreeActivesData();
            var owned = new[] { new OwnedAugment("aug_heal", 2, 0, 2), new OwnedAugment("aug_venom", 1, 1, 3) };
            var offer = new AugmentOffer(0, new[] { "aug_war_cry", "aug_atk", "aug_hp" }, false);
            var run = RunSession.Restore(data, new RunState(1, RunPhase.Offer, 0, 1000, 1000, 2, owned, offer, null, Array.Empty<RunPick>()));

            Pick(run, "aug_war_cry");
            Assert.That(run.Submit(RunChoice.Replace(2)), Is.True);
            Assert.That(run.Owned.Any(card => card.AugmentId == "aug_heal"), Is.False);

            var s = run.State;
            var again = new AugmentOffer(1, new[] { "aug_heal", "aug_atk", "aug_hp" }, false);
            run = RunSession.Restore(data, new RunState(s.RunSeed, RunPhase.Offer, s.BattleIndex, s.Hp, s.MaxHp, s.NextOrder, s.Owned, again, null, s.Picks));
            Pick(run, "aug_heal");
            Assert.That(run.Submit(RunChoice.Replace(3)), Is.True);
            Assert.That(run.Owned.Single(card => card.AugmentId == "aug_heal").Level, Is.EqualTo(1));
        }

        // ---------- 7-1. 건너뛰기 ----------

        [Test]
        public void R7_1_Skip_GivesNothingAndGoesOn()
        {
            var run = new RunSession(RunFixture.Trial, 4);
            run.FinishBattle(Result.Win, 800);
            var hp = run.State.Hp;

            Assert.That(run.Choices().Last(), Is.EqualTo(RunChoice.Skip));
            Assert.That(run.Submit(RunChoice.Skip), Is.True);
            Assert.That(run.Phase, Is.EqualTo(RunPhase.Battle));
            Assert.That(run.State.BattleIndex, Is.EqualTo(1));
            Assert.That(run.Owned, Is.Empty);
            Assert.That(run.State.Hp, Is.EqualTo(hp));
            Assert.That(run.Picks.Single().Skipped, Is.True);
        }

        [Test]
        public void Submit_ChoiceNotOnOffer_ChangesNothing()
        {
            var run = new RunSession(RunFixture.Trial, 4);
            var before = run.State;

            Assert.That(run.Submit(RunChoice.Pick(0)), Is.False);
            run.FinishBattle(Result.Win, 800);
            var offered = run.State;
            Assert.That(run.Submit(RunChoice.Pick(3)), Is.False);
            Assert.That(run.Submit(RunChoice.Cancel), Is.False);
            Assert.That(run.Submit(RunChoice.Replace(2)), Is.False);
            Assert.That(run.State, Is.SameAs(offered));
            Assert.That(before.Phase, Is.EqualTo(RunPhase.Battle));
        }

        // ---------- 9. 런이 끝날 때 ----------

        /// <summary>끝난 런은 고른 기록을 준다. 새 런은 런 카드 없이 시작한다.</summary>
        [Test]
        public void R9_EndedRun_ListsPicks_NextRunStartsClean()
        {
            var run = RunFixture.WinAll(RunFixture.Trial, 12);

            Assert.That(run.Phase, Is.EqualTo(RunPhase.Won));
            Assert.That(run.Picks.Count, Is.EqualTo(4));
            Assert.That(run.Picks.All(pick => pick.AugmentId != null));
            Assert.That(run.Owned, Is.Empty, "the augments of the run are gone (9-1), the picks stay (9-2)");
            Assert.That(run.State.MaxHp, Is.EqualTo(1000));

            var next = new RunSession(RunFixture.Trial, 12).PrepareBattle();
            Assert.That(RunSkills(next), Is.Empty);
            Assert.That(next.Player.Modifiers.Where(modifier => modifier.Source.Kind == StatSourceKind.Run), Is.Empty);
        }

        /// <summary>포기하면 어느 차례에서든 진 런으로 끝난다. 떠 있던 3택은 버리고, 끝난 런은 다시 포기할 수 없다(규칙 9-1).</summary>
        [Test]
        public void R9_1_Abandon_EndsTheRunFromAnyPhase()
        {
            var inBattle = new RunSession(RunFixture.Trial, 5);
            Assert.That(inBattle.Abandon(), Is.True);
            Assert.That(inBattle.Phase, Is.EqualTo(RunPhase.Lost));
            Assert.That(inBattle.Abandon(), Is.False);

            var onOffer = new RunSession(RunFixture.Trial, 5);
            onOffer.FinishBattle(Result.Win, 900);
            Assert.That(onOffer.Abandon(), Is.True);
            Assert.That(onOffer.Phase, Is.EqualTo(RunPhase.Lost));
            Assert.That(onOffer.Offer, Is.Null);
            Assert.That(onOffer.Choices(), Is.Empty);
            Assert.That(() => onOffer.PrepareBattle(), Throws.InvalidOperationException);

            var won = RunFixture.WinAll(RunFixture.Trial, 5);
            Assert.That(won.Abandon(), Is.False);
            Assert.That(won.Phase, Is.EqualTo(RunPhase.Won));
        }

        /// <summary>한 판의 결과는 한 번만 넣는다. 3택을 기다리는 중이나 끝난 런에 결과를 넣으면 거절한다.</summary>
        [Test]
        public void FinishBattle_Twice_IsRejected()
        {
            var run = new RunSession(RunFixture.Trial, 6);
            run.FinishBattle(Result.Win, 900);
            var offered = run.State;

            Assert.That(() => run.FinishBattle(Result.Win, 900), Throws.InvalidOperationException);
            Assert.That(run.State, Is.SameAs(offered));

            var lost = new RunSession(RunFixture.Trial, 6);
            lost.FinishBattle(Result.Lose, 0);
            Assert.That(() => lost.FinishBattle(Result.Lose, 0), Throws.InvalidOperationException);
        }

        /// <summary>끝난 런도 저장한 상태에서 잇는다. 낼 선택이 없고 판을 만들 수 없다.</summary>
        [Test]
        public void R4_9_EndedRun_RestoresAsEnded()
        {
            foreach (var ended in new[] { RunFixture.WinAll(RunFixture.Trial, 7), Lost(7) })
            {
                var restored = RunSession.Restore(RunFixture.Trial, ended.State);
                Assert.That(restored.IsOver, Is.True);
                Assert.That(restored.Phase, Is.EqualTo(ended.Phase));
                Assert.That(restored.Choices(), Is.Empty);
                Assert.That(restored.Picks, Is.EqualTo(ended.Picks));
                Assert.That(() => restored.PrepareBattle(), Throws.InvalidOperationException);
            }

            RunSession Lost(int seed)
            {
                var run = new RunSession(RunFixture.Trial, seed);
                run.FinishBattle(Result.Win, 900);
                run.Submit(RunChoice.Pick(0));
                run.FinishBattle(Result.Lose, 0);
                return run;
            }
        }

        // ---------- 11 규칙 3: HP 가 이어진다 ----------

        [Test]
        public void Hp_CarriesOver_WinHeals_AndMaxHpCardRaisesIt()
        {
            var data = new RunFixture { Augments = Stats3 + StatCards() + "]}" }.Read();
            var run = new RunSession(data, 1);
            Assert.That(run.State.Hp, Is.EqualTo(1000));
            Assert.That(run.State.MaxHp, Is.EqualTo(1000));

            run.FinishBattle(Result.Win, 600);
            Assert.That(run.State.Hp, Is.EqualTo(650), "5% of 1000 is healed after a win");
            Pick(run, "aug_hp");
            Assert.That(run.State.MaxHp, Is.EqualTo(1100));
            Assert.That(run.State.Hp, Is.EqualTo(750), "max HP +100 raises the HP by 100");

            run.FinishBattle(Result.Win, 1090);
            Assert.That(run.State.Hp, Is.EqualTo(1100), "the heal stops at max HP");
            Pick(run, "aug_atk");
            Assert.That(run.State.Hp, Is.EqualTo(1100));

            Assert.That(() => run.FinishBattle(Result.Win, 0), Throws.ArgumentException);
            Assert.That(() => run.FinishBattle(Result.None, 10), Throws.ArgumentException);
        }

        // ---------- 시험 런 ----------

        /// <summary>시험 런을 자동전투로 끝까지 돌린다. 판마다 그 판의 전투 시드로 만들고, 런 카드가 판에 들어간다.</summary>
        [Test]
        public void TrialRun_PlaysThroughWithAutoBattle()
        {
            var endings = new List<RunPhase>();
            for (var seed = 1; seed <= 30; seed++)
            {
                var run = new RunSession(RunFixture.Trial, seed);
                while (!run.IsOver)
                {
                    if (run.Phase == RunPhase.Battle)
                    {
                        var setup = run.PrepareBattle();
                        Assert.That(RunSkills(setup).Count, Is.EqualTo(run.Owned.Count(card => RunFixture.Trial.Catalog[card.AugmentId].IsSkill)));
                        var (result, hp) = Fight(setup);
                        run.FinishBattle(result, hp);
                    }
                    else
                    {
                        run.Submit(run.Choices()[seed % 3]);
                        if (run.Phase == RunPhase.Replace) run.Submit(run.Choices()[0]);
                    }
                }

                Assert.That(run.Picks.Count, Is.EqualTo(run.Phase == RunPhase.Won ? 4 : run.State.BattleIndex));
                endings.Add(run.Phase);
            }

            Assert.That(endings, Has.Some.EqualTo(RunPhase.Won));
        }

        // ---------- 도우미 ----------

        private static string StatCards() =>
            RunFixture.StatCard("aug_atk", "Common", "Atk", "Percent", "10") + "," + RunFixture.StatCard("aug_hp", "Common", "Hp", "Percent", "10") + "," +
            RunFixture.StatCard("aug_crit", "Rare", "CritRate", "Flat", "5");

        /// <summary>능동 스킬은 회복 하나와 스탯 셋. 회복을 가질 때까지, 그리고 칸이 남는 동안 늘 첫 장으로 나온다.</summary>
        private static RunData OnlyHealData(int battles = 5) => new RunFixture
        {
            Augments = Stats3 + RunFixture.SkillCard("aug_heal", "ActiveSkill", "Common", "skill_heal") + "," + StatCards() + "]}",
            Run = RunFixture.Plan(5, Enumerable.Repeat("trial-1-battle.json", battles).ToArray())
        }.Read();

        private static RunData ThreeActivesData() => new RunFixture
        {
            Augments = Stats3 + RunFixture.SkillCard("aug_heal", "ActiveSkill", "Common", "skill_heal") + "," +
                RunFixture.SkillCard("aug_venom", "ActiveSkill", "Common", "skill_venom") + "," + RunFixture.SkillCard("aug_war_cry", "ActiveSkill", "Rare", "skill_war_cry") + "," +
                StatCards() + "]}",
            Run = RunFixture.Plan(5, Enumerable.Repeat("trial-1-battle.json", 12).ToArray())
        }.Read();

        /// <summary>새 능동 스킬을 보이는 대로 골라 런 칸 둘을 채운 런. 그런 런이 아니면 null 이다.</summary>
        private static RunSession FillActiveSlots(RunData data, int seed)
        {
            var run = new RunSession(data, seed);
            while (!run.IsOver && run.Owned.Count(card => card.SlotIndex.HasValue) < data.RunSlotCount)
            {
                run.FinishBattle(Result.Win, run.State.Hp);
                if (run.IsOver) return null;
                var fresh = run.Offer.AugmentIds.FirstOrDefault(id => data.Catalog[id].Kind == AugmentKind.ActiveSkill && run.Owned.All(card => card.AugmentId != id));
                run.Submit(fresh == null ? RunChoice.Skip : RunChoice.Pick(run.Offer.AugmentIds.ToList().IndexOf(fresh)));
            }

            return run.IsOver || run.State.BattleIndex >= data.BattleCount - 1 ? null : run;
        }

        private static void Pick(RunSession run, string id)
        {
            var at = run.Offer.AugmentIds.ToList().IndexOf(id);
            Assert.That(at, Is.GreaterThanOrEqualTo(0), id + " must be on the offer: " + string.Join(",", run.Offer.AugmentIds));
            Assert.That(run.Submit(RunChoice.Pick(at)), Is.True);
        }

        /// <summary>시드마다 첫 판을 이긴 뒤의 첫 3택.</summary>
        private static List<IReadOnlyList<string>> FirstOffers(RunData data, int seeds)
        {
            var offers = new List<IReadOnlyList<string>>();
            for (var seed = 1; seed <= seeds; seed++)
            {
                var run = new RunSession(data, seed);
                run.FinishBattle(Result.Win, run.State.Hp);
                offers.Add(run.Offer.AugmentIds);
            }

            return offers;
        }

        private static void AssertShare(int count, int total, double expected)
        {
            var limit = 4 * Math.Sqrt(expected * (1 - expected) / total);
            Assert.That((double)count / total, Is.EqualTo(expected).Within(limit));
        }

        private static List<string> RunSkills(BattleSetup setup) => setup.Player.Skills.Where(skill => skill.Source == SkillSource.Run).Select(skill => skill.Def.Id).ToList();

        /// <summary>런이 정한 칸과 전투가 준 칸이 같다.</summary>
        private static void AssertBattleSlots(RunSession run)
        {
            var battle = new BattleSimulation(run.PrepareBattle(), new TemporaryBattleRules());
            var player = battle.State.Units[0];
            foreach (var card in run.Owned.Where(card => card.SlotIndex.HasValue))
            {
                var def = run.Data.Catalog[card.AugmentId];
                var skill = player.Skills.Single(instance => instance.Source == SkillSource.Run && (instance.Def == def.Skill || instance.Def == def.EvolvedSkill));
                Assert.That(skill.SlotIndex, Is.EqualTo(card.SlotIndex), card.AugmentId);
            }
        }

        private static (Result, int) Fight(BattleSetup setup)
        {
            var battle = new BattleSimulation(setup, new TemporaryBattleRules());
            while (battle.Step() != StepResult.Ended) { }
            return (battle.State.Result, battle.State.Units[0].CurrentHp);
        }

        private static string Describe(RunSession run) =>
            run.Phase + " " + run.State.BattleIndex + " hp=" + run.State.Hp + " " +
            string.Join(";", run.Picks.Select(pick => pick.OfferIndex + ":" + pick.AugmentId + ":" + pick.Level + ":" + pick.ReplacedAugmentId)) + " | " +
            string.Join(";", run.Owned.Select(card => card.AugmentId + ":" + card.Level + ":" + card.Order + ":" + card.SlotIndex));
    }
}
