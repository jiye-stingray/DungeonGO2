using System;
using System.Collections.Generic;
using System.Linq;
using DungeonGO2.Battle;
using DungeonGO2.CardScreen;
using DungeonGO2.Run;
using DungeonGO2.Tests.EditMode.Run;
using NUnit.Framework;

namespace DungeonGO2.Tests.EditMode.CardScreen
{
    /// <summary>카드 화면 흐름: 시간, 입력 막기, 한 번 눌러 고르기, 건너뛰기 두 번, 교체와 취소, 진화. 런에는 Submit 으로만 간다.</summary>
    public sealed class CardFlowTests
    {
        private static readonly CardTimings T = new CardTimings();
        private static float Open => T.Settled(3) + T.InputBlockSeconds;

        [Test]
        public void Cards_come_up_in_turn_and_input_opens_after_the_block()
        {
            var run = CardRuns.FirstOffer(1);
            var flow = new CardFlow(run, RunFixture.Texts, T, 0f);

            Assert.That(flow.CardDrop(0), Is.EqualTo(T.EnterRisePx));
            Assert.That(flow.CardDrop(1), Is.Null, "두 번째 카드는 아직 나오지 않았다");
            flow.Update(T.Settled(3) + 0.001f);
            Assert.That(Enumerable.Range(0, 3).Select(flow.CardDrop), Is.All.EqualTo(0));
            Assert.That(flow.InputOpen, Is.False, "자리 잡은 뒤에도 잠깐 막는다");
            Assert.That(flow.TapCard(0), Is.False);
            Assert.That(flow.TapSkip(), Is.False);
            Assert.That(run.Phase, Is.EqualTo(RunPhase.Offer));

            flow.Update(0f + Open);
            Assert.That(flow.InputOpen, Is.True);
        }

        [Test]
        public void One_tap_picks_the_card()
        {
            var run = CardRuns.FirstOffer(1);
            var expected = run.Preview(1);
            var flow = Opened(run);

            Assert.That(flow.TapCard(1), Is.True);
            Assert.That(flow.Stage, Is.EqualTo(CardStage.Picked));
            Assert.That(flow.Picked, Is.EqualTo(1));
            Assert.That(run.Phase, Is.EqualTo(RunPhase.Battle));
            Assert.That(run.Picks.Last().AugmentId, Is.EqualTo(expected.Card.Id));
            Assert.That(flow.TapCard(0), Is.False, "고른 뒤에는 다시 고를 수 없다");
            Assert.That(flow.Done, Is.False);
            flow.Update(0f + Open + T.AdvanceSeconds);
            Assert.That(flow.Done, Is.True);
        }

        [Test]
        public void Skip_needs_a_second_tap_within_the_arm_time()
        {
            var run = CardRuns.FirstOffer(2);
            var flow = Opened(run);
            var now = 0f + Open;

            Assert.That(flow.TapSkip(), Is.True);
            Assert.That(flow.SkipArmed, Is.True);
            Assert.That(run.Phase, Is.EqualTo(RunPhase.Offer), "한 번 누르면 아직 넘어가지 않는다");

            flow.Update(now += T.SkipArmSeconds + 0.001f);
            Assert.That(flow.SkipArmed, Is.False, "대기 시간이 지나면 풀린다");
            flow.TapSkip();
            flow.Update(now += 0.5f);
            Assert.That(flow.TapSkip(), Is.True);
            Assert.That(flow.Skipped, Is.True);
            Assert.That(flow.Picked, Is.Null);
            Assert.That(run.Phase, Is.EqualTo(RunPhase.Battle));
            Assert.That(run.Picks.Last().AugmentId, Is.Null);
            Assert.That(flow.Title, Is.EqualTo("승리! 카드를 고르세요"), "건너뛰면 제목은 그대로다");
        }

        [Test]
        public void Tapping_a_card_after_one_skip_tap_picks_the_card()
        {
            var run = CardRuns.FirstOffer(3);
            var flow = Opened(run);
            flow.TapSkip();
            Assert.That(flow.TapCard(0), Is.True);
            Assert.That(flow.SkipArmed, Is.False);
            Assert.That(flow.Skipped, Is.False);
        }

        [Test]
        public void A_new_active_skill_flashes_to_its_slot_before_the_bottom_changes()
        {
            var (run, index) = CardRuns.Find(card => card.IsNew && card.Card.Kind == AugmentKind.ActiveSkill && !card.NeedsReplace);
            var flow = Opened(run);
            var now = 0f + Open;
            flow.TapCard(index);

            Assert.That(flow.FlashProgress, Is.EqualTo(0f));
            Assert.That(flow.Shown, Is.SameAs(flow.Before));
            Assert.That(flow.SlotLit, Is.False);
            flow.Update(now + T.FlashTravelSeconds);
            Assert.That(flow.FlashProgress, Is.EqualTo(1f));
            Assert.That(flow.Shown, Is.SameAs(flow.After));
            Assert.That(flow.SlotLit, Is.True);
            var slot = flow.After.Slots.ToList().FindIndex(view => view.Card != null && view.Card.AugmentId == flow.Cards[index].Card.Id);
            Assert.That(flow.Before.Slots[slot].IsEmpty, Is.True, "빈칸에 들어갔다");
            flow.Update(now + T.FlashTravelSeconds + T.SlotLitSeconds);
            Assert.That(flow.SlotLit, Is.False);
            Assert.That(flow.Title, Is.EqualTo(flow.Cards[index].Name + " 획득!"));
        }

        [Test]
        public void A_passive_lights_up_at_once()
        {
            var (run, index) = CardRuns.Find(card => card.IsNew && card.Card.Kind == AugmentKind.Passive);
            var flow = Opened(run);
            flow.TapCard(index);
            Assert.That(flow.FlashProgress, Is.Null);
            Assert.That(flow.SlotLit, Is.True);
            Assert.That(flow.Shown, Is.SameAs(flow.After));
            Assert.That(flow.After.Passives.Count, Is.EqualTo(flow.Before.Passives.Count + 1));
        }

        [Test]
        public void Replace_can_be_cancelled_and_then_done()
        {
            var (run, index) = CardRuns.Find(card => card.NeedsReplace);
            var flow = Opened(run);
            var face = flow.Cards[index];
            Assert.That(face.Chip.Select(part => part.Text), Is.EqualTo(new[] { "칸이 가득 · 교체" }));

            Assert.That(flow.TapCard(index), Is.True);
            Assert.That(flow.Stage, Is.EqualTo(CardStage.Replace));
            Assert.That(run.Phase, Is.EqualTo(RunPhase.Replace));
            Assert.That(flow.Title, Is.EqualTo("칸 교체 · 버릴 스킬 고르기"));
            Assert.That(flow.TapReplace(), Is.False, "버릴 칸을 고르기 전에는 교체가 안 된다");
            var locked = flow.Before.Slots.ToList().FindIndex(slot => slot.Locked);
            Assert.That(flow.TapSlot(locked), Is.False, "잠긴 칸은 버릴 수 없다");

            Assert.That(flow.TapCancel(), Is.True);
            Assert.That(flow.Stage, Is.EqualTo(CardStage.Offer));
            Assert.That(run.Phase, Is.EqualTo(RunPhase.Offer));
            Assert.That(flow.InputOpen, Is.True, "취소 뒤에는 다시 막지 않는다");

            flow.TapCard(index);
            var runSlot = flow.Before.Slots.ToList().FindIndex(slot => slot.Card != null);
            Assert.That(flow.TapSlot(runSlot), Is.True);
            Assert.That(flow.TapSlot(runSlot), Is.True);
            Assert.That(flow.ChosenSlot, Is.Null, "다시 누르면 풀린다");
            flow.TapSlot(runSlot);
            var dropped = flow.Before.Slots[runSlot].Card.AugmentId;

            Assert.That(flow.TapReplace(), Is.True);
            Assert.That(flow.Stage, Is.EqualTo(CardStage.Picked));
            Assert.That(flow.ReplacedSlot, Is.EqualTo(runSlot));
            Assert.That(run.Phase, Is.EqualTo(RunPhase.Battle));
            Assert.That(run.Picks.Last().ReplacedAugmentId, Is.EqualTo(dropped));
            Assert.That(flow.After.Slots[runSlot].Card.AugmentId, Is.EqualTo(face.Card.Id));
            Assert.That(flow.StoneFrame, Is.True, "버린 칸의 돌 색은 그 프레임에만 보인다");
            flow.Update(0f + Open + 0.016f);
            Assert.That(flow.StoneFrame, Is.False);
            Assert.That(flow.FlashProgress, Is.Null, "교체는 번쩍임 없이 바로 바뀐다");
        }

        [Test]
        public void Evolving_card_shows_the_evolved_name_and_the_slot_evolves()
        {
            var (run, index) = CardRuns.Find(card => card.Evolves);
            var flow = Opened(run);
            var face = flow.Cards[index];
            Assert.That(face.Name, Is.EqualTo(RunFixture.Texts.Name(face.Card, evolved: true)));
            Assert.That(face.Line, Is.EqualTo(RunFixture.Texts.Evolved(face.Card)));
            Assert.That(face.Chip.Select(part => part.Text), Is.EqualTo(new[] { $"Lv{flow.Run.Preview(index).Level} → 진화", "원래 " + face.Card.Name }));

            flow.TapCard(index);
            Assert.That(flow.Title, Is.EqualTo(face.Name + " 진화!"));
            var owned = run.Owned.Single(card => card.AugmentId == face.Card.Id);
            Assert.That(run.IsEvolved(owned), Is.True);
            var shown = flow.After.Slots.Select(slot => slot.Card?.AugmentId).Concat(flow.After.Passives.Select(cell => cell.Card?.AugmentId));
            Assert.That(shown, Does.Contain(face.Card.Id));
            var evolvedSkill = face.Card.EvolvedSkill.Id;
            Assert.That(flow.After.Slots.Select(slot => slot.Skill?.Id).Concat(flow.After.Passives.Select(cell => cell.Skill.Id)), Does.Contain(evolvedSkill));
        }

        [Test]
        public void Level_up_chip_reads_the_real_level_values()
        {
            var (run, index) = CardRuns.Find(card => !card.IsNew && !card.Evolves && card.Card.IsSkill);
            var offer = run.Preview(index);
            var face = CardFace.Of(offer, RunFixture.Texts);
            var texts = RunFixture.Texts;
            var label = texts[offer.Card.Id].ChangeLabel;
            var change = texts.Change(offer.Card, offer.Level) + " → " + texts.Change(offer.Card, offer.NextLevel);
            Assert.That(face.Chip.Select(part => part.Text), Is.EqualTo(new[] { "Lv" + offer.NextLevel, label.Length > 0 ? label + " " + change : change }));
            Assert.That(face.PickedTitle, Is.EqualTo($"{face.Name} Lv{offer.NextLevel}!"));
        }

        [Test]
        public void Stacked_stat_card_counts_and_still_says_got()
        {
            var (run, index) = CardRuns.Find(card => !card.IsNew && !card.Card.IsSkill);
            var offer = run.Preview(index);
            var face = CardFace.Of(offer, RunFixture.Texts);
            Assert.That(face.Chip[0].Text, Is.EqualTo(offer.NextLevel + "개째"));
            Assert.That(face.PickedTitle, Is.EqualTo(face.Name + " 획득!"));
        }

        /// <summary>
        /// 패시브 줄은 펫의 전투 스킬을 장착 칸 순서로 놓고, 그 뒤에 런 패시브를 얻은 순서로 놓는다(09 규칙 3-4, 증강 규칙 5-5).
        /// 칸 순서가 펫 이름 순서나 파일 순서와 다르게 시작 구성을 짠다.
        /// </summary>
        [Test]
        public void Passive_row_puts_pets_by_slot_then_run_passives_by_order([Values(1, 7, 42)] int seed)
        {
            var start = RunFixture.TrialStart.Replace("\"pets\":[]", "\"pets\":[\"pet_pebble\",\"pet_freya\",\"pet_moss\"]");
            var data = new RunFixture { Run = RunFixture.Plan(start, 10, RunFixture.TrialBattles) }.Read();
            var run = new RunSession(data, seed);
            while (!run.IsOver && run.Owned.Count(card => data.Catalog[card.AugmentId].Kind == AugmentKind.Passive) < 2)
            {
                if (run.Phase == RunPhase.Battle)
                {
                    run.FinishBattle(Result.Win, run.State.Hp);
                    continue;
                }

                var passive = run.Offer.AugmentIds.ToList().FindIndex(id => data.Catalog[id].Kind == AugmentKind.Passive);
                run.Submit(passive >= 0 ? RunChoice.Pick(passive) : RunChoice.Skip);
            }

            Assume.That(run.IsOver, Is.False, "this seed offers two passive cards before the run ends");
            var owned = run.Owned.Where(card => data.Catalog[card.AugmentId].Kind == AugmentKind.Passive).OrderBy(card => card.Order).Select(card => card.AugmentId);
            var row = Loadout.Of(run).Passives;

            Assert.That(row.Select(cell => cell.Pet?.Id ?? cell.Card.AugmentId),
                Is.EqualTo(new[] { "pet_pebble", "pet_freya", "pet_moss" }.Concat(owned)));
            Assert.That(row.Take(3).Select(cell => cell.Skill.Id), Is.EqualTo(new[] { "pet_pebble_battle", "pet_freya_battle", "pet_moss_battle" }));
        }

        [Test]
        public void Slots_and_passives_match_the_battle([Values(1, 5, 42, 918273)] int seed)
        {
            var run = new RunSession(RunFixture.Trial, seed);
            var checkedBattles = 0;
            while (!run.IsOver)
            {
                if (run.Phase == RunPhase.Battle)
                {
                    var loadout = Loadout.Of(run);
                    var battle = new BattleSimulation(run.PrepareBattle(), new TemporaryBattleRules());
                    var player = battle.State.Units[0];
                    var slots = Enumerable.Range(0, loadout.Slots.Count)
                        .Select(slot => player.Skills.FirstOrDefault(skill => skill.SlotIndex == slot)?.Def.Id).ToList();
                    Assert.That(loadout.Slots.Select(view => view.Skill?.Id), Is.EqualTo(slots), "칸마다 같은 스킬");
                    Assert.That(loadout.Slots.Where(view => !view.IsEmpty).Select(view => view.Skill.Level),
                        Is.EqualTo(slots.Where(id => id != null).Select(id => player.Skills.First(skill => skill.Def.Id == id).Level)), "칸마다 같은 레벨");
                    var passives = player.Skills.Where(skill => skill.Def.Kind == SkillKind.Passive).Select(skill => skill.Def.Id);
                    Assert.That(loadout.Passives.Select(cell => cell.Skill.Id), Is.EqualTo(passives), "패시브 줄과 판의 패시브가 같은 순서로 같다");
                    run.FinishBattle(Result.Win, run.State.Hp);
                    checkedBattles++;
                    continue;
                }

                var cards = Enumerable.Range(0, run.Offer.AugmentIds.Count).Select(run.Preview).ToList();
                var pick = cards.FindIndex(card => !card.IsNew && card.Card.IsSkill);
                if (pick < 0) pick = cards.FindIndex(card => card.Card.IsSkill);
                run.Submit(RunChoice.Pick(Math.Max(0, pick)));
                if (run.Phase == RunPhase.Replace) run.Submit(run.Choices().First(choice => choice.Kind == RunChoiceKind.Replace));
            }

            Assert.That(checkedBattles, Is.EqualTo(RunFixture.Trial.BattleCount));
        }

        /// <summary>레벨업 카드의 한 줄 설명은 얻게 될 레벨의 값이다. 방패 치기는 레벨 2 에서 피해와 함께 기절 확률도 오른다.</summary>
        [Test]
        public void A_level_up_card_describes_the_level_it_becomes()
        {
            var card = RunFixture.Trial.Catalog["aug_shield_bash"];
            int Stun(int level) => card.Skill.AtLevel(level).Effects.OfType<ApplyStatusEffect>().Single().Chance;
            Assert.That(Stun(2), Is.Not.EqualTo(Stun(1)), "this test needs a level 2 stun chance that differs from level 1");

            var face = CardFace.Of(new OfferCard(card, 1, 2, false, null, false), RunFixture.Texts);

            StringAssert.Contains(Stun(2) + "%", face.Line);
            StringAssert.DoesNotContain(Stun(1) + "%", face.Line);
        }

        /// <summary>문구 파일의 newChip 은 처음 얻는 카드의 빈 칩 자리에만 보인다. 레벨업 카드는 원래 칩이다.</summary>
        [Test]
        public void A_new_chip_shows_only_on_a_new_card()
        {
            var withChip = RunFixture.Trial.Catalog.Augments.Where(card => RunFixture.Texts[card.Id].NewChip != null).ToList();
            Assert.That(withChip, Is.Not.Empty, "a card text has newChip");
            foreach (var card in withChip)
            {
                var first = CardFace.Of(new OfferCard(card, 0, 1, false, null, false), RunFixture.Texts);
                Assert.That(first.Chip.Select(part => part.Text), Is.EqualTo(new[] { RunFixture.Texts.NewChip(card) }), card.Id);

                var levelUp = CardFace.Of(new OfferCard(card, 1, 2, false, null, false), RunFixture.Texts);
                Assert.That(levelUp.Chip.Select(part => part.Text), Has.No.Member(RunFixture.Texts.NewChip(card)), card.Id);
                Assert.That(levelUp.Chip.Last().Text, Does.Contain(RunFixture.Texts.Change(card, 2)), card.Id);
            }

            var plain = RunFixture.Trial.Catalog.Augments.First(card => RunFixture.Texts[card.Id].NewChip == null && card.Kind != AugmentKind.ActiveSkill);
            Assert.That(CardFace.Of(new OfferCard(plain, 0, 1, false, null, false), RunFixture.Texts).Chip, Is.Empty, "newChip 이 없는 새 카드는 칩이 없다");
        }

        [Test]
        public void The_flow_refuses_a_run_that_is_not_offering()
        {
            var run = new RunSession(RunFixture.Trial, 1);
            Assert.Throws<InvalidOperationException>(() => new CardFlow(run, RunFixture.Texts, T, 0f));
        }

        [Test]
        public void Time_cannot_go_back()
        {
            var flow = new CardFlow(CardRuns.FirstOffer(1), RunFixture.Texts, T, 5f);
            Assert.Throws<ArgumentException>(() => flow.Update(4f));
        }

        [Test]
        public void The_screen_run_matches_the_bare_run_for_the_same_choices([Values(1, 7, 42, 918273)] int seed)
        {
            var screen = new RunSession(RunFixture.Trial, seed);
            var bare = new RunSession(RunFixture.Trial, seed);
            var rng = new Random(seed);
            var now = 0f;
            while (!screen.IsOver)
            {
                if (screen.Phase == RunPhase.Battle)
                {
                    var hp = Math.Max(1, screen.State.Hp - rng.Next(0, 30));
                    screen.FinishBattle(Result.Win, hp);
                    bare.FinishBattle(Result.Win, hp);
                    continue;
                }

                var flow = new CardFlow(screen, RunFixture.Texts, T, now);
                flow.Update(now += Open + 0.01f);
                var roll = rng.Next(0, 8);
                if (roll == 0)
                {
                    flow.TapSkip();
                    flow.TapSkip();
                    bare.Submit(RunChoice.Skip);
                }
                else
                {
                    var index = rng.Next(0, flow.Cards.Count);
                    flow.TapCard(index);
                    bare.Submit(RunChoice.Pick(index));
                    if (flow.Stage == CardStage.Replace)
                    {
                        if (rng.Next(0, 2) == 0)
                        {
                            flow.TapCancel();
                            bare.Submit(RunChoice.Cancel);
                            flow.TapSkip();
                            flow.TapSkip();
                            bare.Submit(RunChoice.Skip);
                        }
                        else
                        {
                            var slot = screen.Choices().First(choice => choice.Kind == RunChoiceKind.Replace).Index;
                            flow.TapSlot(slot);
                            flow.TapReplace();
                            bare.Submit(RunChoice.Replace(slot));
                        }
                    }
                }

                Assert.That(flow.Stage, Is.EqualTo(CardStage.Picked));
                flow.Update(now += T.AdvanceSeconds + 0.01f);
                Assert.That(flow.Done, Is.True);
                Assert.That(CardRuns.Describe(screen), Is.EqualTo(CardRuns.Describe(bare)), "3택마다 보유·칸·HP 가 같다");
            }

            Assert.That(CardRuns.Describe(screen), Is.EqualTo(CardRuns.Describe(bare)));
        }

        [Test]
        public void A_run_already_replacing_opens_on_the_replace_screen_holding_its_card()
        {
            var (run, index) = CardRuns.Find(card => card.NeedsReplace);
            Assert.That(run.Submit(RunChoice.Pick(index)), Is.True);
            Assert.That(run.Phase, Is.EqualTo(RunPhase.Replace));

            var flow = Opened(run);
            Assert.That(flow.Stage, Is.EqualTo(CardStage.Replace), "교체 화면에서 시작한다");
            Assert.That(flow.Picked, Is.EqualTo(index), "고른 카드를 든 채다");
            Assert.That(flow.Title, Is.EqualTo("칸 교체 · 버릴 스킬 고르기"));

            Assert.That(flow.TapCancel(), Is.True);
            Assert.That(flow.Stage, Is.EqualTo(CardStage.Offer));
            Assert.That(run.Phase, Is.EqualTo(RunPhase.Offer));
            Assert.That(flow.TapCard(index), Is.True);
            var runSlot = flow.Before.Slots.ToList().FindIndex(slot => slot.Card != null && !slot.Locked);
            flow.TapSlot(runSlot);
            Assert.That(flow.TapReplace(), Is.True);
            Assert.That(flow.Stage, Is.EqualTo(CardStage.Picked));
        }

        private static CardFlow Opened(RunSession run)
        {
            var flow = new CardFlow(run, RunFixture.Texts, T, 0f);
            flow.Update(0f + Open);
            return flow;
        }
    }

    /// <summary>원하는 카드가 3택에 뜬 런을 시험 런의 시드를 돌며 찾는다.</summary>
    internal static class CardRuns
    {
        public static RunSession FirstOffer(int seed)
        {
            var run = new RunSession(RunFixture.Trial, seed);
            run.FinishBattle(Result.Win, run.State.Hp);
            return run;
        }

        /// <summary>
        /// 이미 가진 카드, 그다음 능동 스킬을 먼저 골라 칸을 채우고 레벨을 올린다. 교체가 뜨면 첫 런 칸을 버린다.
        /// 원하는 카드가 뜬 3택에서 멈춘다.
        /// </summary>
        public static (RunSession run, int index) Find(Func<OfferCard, bool> want)
        {
            for (var seed = 1; seed <= 2000; seed++)
            {
                var run = new RunSession(RunFixture.Trial, seed);
                while (!run.IsOver)
                {
                    if (run.Phase == RunPhase.Battle)
                    {
                        run.FinishBattle(Result.Win, run.State.Hp);
                        continue;
                    }

                    if (run.Phase == RunPhase.Replace)
                    {
                        run.Submit(run.Choices().First(choice => choice.Kind == RunChoiceKind.Replace));
                        continue;
                    }

                    var cards = Enumerable.Range(0, run.Offer.AugmentIds.Count).Select(run.Preview).ToList();
                    var found = cards.FindIndex(card => want(card));
                    if (found >= 0) return (run, found);
                    var pick = cards.FindIndex(card => !card.IsNew && card.Card.IsSkill);
                    if (pick < 0) pick = cards.FindIndex(card => card.Card.Kind == AugmentKind.ActiveSkill);
                    run.Submit(RunChoice.Pick(Math.Max(0, pick)));
                }
            }

            Assert.Fail("no seed offered the wanted card");
            return (null, -1);
        }

        /// <summary>런 결과를 비교하기 좋은 글 한 줄로.</summary>
        public static string Describe(RunSession run) =>
            $"{run.Phase} battle={run.State.BattleIndex} hp={run.State.Hp}/{run.State.MaxHp} picks=" +
            string.Join(",", run.Picks.Select(pick => $"{pick.OfferIndex}:{pick.AugmentId}:{pick.Level}:{pick.ReplacedAugmentId}")) + " owned=" +
            string.Join(",", run.Owned.Select(card => $"{card.AugmentId}:{card.Level}:{card.SlotIndex}"));
    }
}
