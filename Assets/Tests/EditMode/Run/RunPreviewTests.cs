using System;
using System.Linq;
using DungeonGO2.Battle;
using DungeonGO2.Run;
using NUnit.Framework;

namespace DungeonGO2.Tests.EditMode.Run
{
    /// <summary>화면이 고르기 전에 보는 창구: 3택 한 장을 고르면 무엇이 되는지(Preview), 다음 판의 칸과 패시브(PreviewBattle).</summary>
    public class RunPreviewTests
    {
        /// <summary>미리 본 것이 실제로 고른 결과와 같다. 여러 런 시드에서 3택 자리마다 같은 상태에서 고르고 견준다.</summary>
        [Test]
        public void Preview_MatchesWhatSubmitDoes()
        {
            var data = RunFixture.Trial;
            var seen = new bool[4];
            for (var seed = 0; seed < 300; seed++)
            {
                var run = new RunSession(data, seed);
                var pick = seed % 3;
                while (!run.IsOver)
                {
                    if (run.Phase == RunPhase.Battle)
                    {
                        run.FinishBattle(Result.Win, run.State.Hp);
                        continue;
                    }

                    if (run.Phase == RunPhase.Replace)
                    {
                        run.Submit(run.Choices()[0]);
                        continue;
                    }

                    for (var slot = 0; slot < run.Offer.AugmentIds.Count; slot++)
                    {
                        var preview = run.Preview(slot);
                        var copy = RunSession.Restore(data, run.State);
                        Assert.That(copy.Submit(RunChoice.Pick(slot)), Is.True);
                        if (preview.NeedsReplace)
                        {
                            seen[0] = true;
                            Assert.That(copy.Phase, Is.EqualTo(RunPhase.Replace));
                            Assert.That(preview.IsNew && preview.SlotIndex == null && preview.Card.Kind == AugmentKind.ActiveSkill, Is.True);
                            continue;
                        }

                        var owned = copy.Owned.Single(card => card.AugmentId == preview.Card.Id);
                        Assert.That(copy.Phase, Is.EqualTo(RunPhase.Battle));
                        Assert.That(owned.Level, Is.EqualTo(preview.NextLevel));
                        Assert.That(preview.Level, Is.EqualTo(run.Owned.SingleOrDefault(card => card.AugmentId == preview.Card.Id)?.Level ?? 0));
                        Assert.That(owned.SlotIndex, Is.EqualTo(preview.SlotIndex));
                        Assert.That(preview.Evolves, Is.EqualTo(copy.IsEvolved(owned)));
                        if (preview.Evolves) seen[1] = true;
                        if (!preview.IsNew && !preview.Evolves) seen[2] = true;
                        if (preview.IsNew) seen[3] = true;
                    }

                    run.Submit(RunChoice.Pick(pick));
                }
            }

            Assert.That(seen, Is.All.True, "replace, evolve, level up and new were all seen");
        }

        [Test]
        public void Preview_OnlyWhileAnOfferIsOpen()
        {
            var run = new RunSession(RunFixture.Trial, 7);
            Assert.Throws<InvalidOperationException>(() => run.Preview(0));
            run.FinishBattle(Result.Win, run.State.Hp);
            Assert.Throws<ArgumentOutOfRangeException>(() => run.Preview(3));
            Assert.That(run.Preview(0).Card.Id, Is.EqualTo(run.Offer.AugmentIds[0]));
        }

        /// <summary>다음 판은 런 카드를 입고 런의 HP 로 시작하는 플레이어다. 3택 중에는 방금 이긴 판 다음 판이다.</summary>
        [Test]
        public void PreviewBattle_IsTheNextBattleWithTheCards()
        {
            var data = RunFixture.Trial;
            var run = RunFixture.WinAll(data, 11, untilBattle: 2);
            Assert.That(run.Phase, Is.EqualTo(RunPhase.Battle));
            var next = run.PrepareBattle();
            var preview = run.PreviewBattle();
            Assert.That(preview.BattleId, Is.EqualTo(next.BattleId));
            Assert.That(preview.Player.Skills.Select(skill => skill.Def.Id + ":" + skill.Def.Level), Is.EqualTo(next.Player.Skills.Select(skill => skill.Def.Id + ":" + skill.Def.Level)));
            Assert.That(preview.Player.StartHp, Is.EqualTo(next.Player.StartHp), "다음 판과 같은 HP 로 시작한다");

            run.FinishBattle(Result.Win, 1);
            Assert.That(run.Phase, Is.EqualTo(RunPhase.Offer));
            Assert.That(run.PreviewBattle().Player.StartHp, Is.EqualTo(run.State.Hp), "다친 채 이긴 런의 HP 로 시작한다");

            var lost = RunFixture.WinAll(data, 11, untilBattle: 2);
            lost.FinishBattle(Result.Lose, 0);
            Assert.That(lost.PreviewBattle().Player.StartHp, Is.Not.EqualTo(0), "진 런의 미리보기도 싸울 수 있는 판이다");
            Assert.That(run.PreviewBattle().BattleId, Is.EqualTo(data.Battle(3, 0).BattleId));
            Assert.That(run.PreviewBattle().Player.Skills.Count(skill => skill.Source == SkillSource.Run), Is.EqualTo(run.Owned.Count(card => data.Catalog[card.AugmentId].IsSkill)));
        }
    }
}
