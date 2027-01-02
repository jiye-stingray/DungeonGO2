using DungeonGO2.AdventureScreen;
using NUnit.Framework;
using UnityEngine;

namespace DungeonGO2.Tests.EditMode.AdventureScreen
{
    /// <summary>한 화면 안의 누르기 규칙(<see cref="AdventureUi"/>)을 화면 없이 본다.</summary>
    public sealed class AdventureUiTests
    {
        private static AdventureTarget At(AdventureButton button, int index = -1) => new AdventureTarget(new RectInt(0, 0, 1, 1), button, index);

        private static AdventurePick? Next(AdventureUi ui, float now)
        {
            ui.MarkDrawn();
            return ui.Update(now);
        }

        [Test]
        public void TapsDuringTheBlock_AreIgnored()
        {
            var ui = new AdventureUi(new AdventureTimings());
            ui.Show(new EventView(), 10f);
            ui.Activate(At(AdventureButton.Option, 0), 10.29f);
            Assert.IsNull(Next(ui, 11f), "0.3초 안의 탭은 무시한다");
            ui.Activate(At(AdventureButton.Option, 0), 10.3f);
            Assert.AreEqual(new AdventurePick(PickKind.Option, 0), Next(ui, 10.3f));
        }

        [Test]
        public void ThePickComesOutOnlyAfterTheChosenBorderWasDrawn()
        {
            var ui = new AdventureUi(new AdventureTimings());
            ui.Show(new EventView(), 0f);
            ui.Activate(At(AdventureButton.Option, 1), 1f);
            Assert.IsNull(ui.Update(1f), "누른 칸의 테두리를 한 번 그리기 전에는 넘기지 않는다");
            Assert.AreEqual(AdventureButton.Option, ui.Chosen?.Button);
            Assert.AreEqual(new AdventurePick(PickKind.Option, 1), Next(ui, 1f));
            Assert.IsNull(Next(ui, 2f), "한 번만 넘긴다");
        }

        [Test]
        public void WhileAPickIsPending_OtherTapsAreIgnored()
        {
            var ui = new AdventureUi(new AdventureTimings());
            ui.Show(new CrossroadView(), 0f);
            ui.Activate(At(AdventureButton.Door, 0), 1f);
            ui.Activate(At(AdventureButton.Door, 2), 1.1f);
            Assert.AreEqual(0, ui.OpenedDoor);
            Assert.IsNull(Next(ui, 1.2f), "문짝이 열리는 0.25초 동안은 넘기지 않는다");
            Assert.AreEqual(new AdventurePick(PickKind.Door, 0), Next(ui, 1.25f));
        }

        [Test]
        public void Skip_NeedsTwoTapsWithinTwoSeconds()
        {
            var ui = new AdventureUi(new AdventureTimings());
            ui.Show(new RelicPickView(), 0f);
            ui.Activate(At(AdventureButton.Skip), 1f);
            Assert.IsTrue(ui.SkipArmed(1f));
            Assert.IsNull(Next(ui, 3.5f), "2초가 지나면 풀린다");
            Assert.IsFalse(ui.SkipArmed(3.5f));
            ui.Activate(At(AdventureButton.Skip), 3.5f);
            Assert.IsNull(Next(ui, 3.5f));
            ui.Activate(At(AdventureButton.Skip), 5.4f);
            Assert.AreEqual(new AdventurePick(PickKind.SkipRelic), Next(ui, 5.4f));
        }

        [Test]
        public void TrainListAndConfirmWindow_StartANewBlock()
        {
            var ui = new AdventureUi(new AdventureTimings());
            ui.Show(new CampView { Scene = SceneArt.Campfire }, 0f);
            ui.Activate(At(AdventureButton.Second), 1f);
            Assert.IsTrue(ui.TrainOpen);
            Assert.IsNull(Next(ui, 1f), "단련을 눌러도 아직 아무것도 정하지 않는다");
            ui.Activate(At(AdventureButton.TrainRow, 0), 1.2f);
            Assert.IsNull(Next(ui, 1.2f), "목록이 막 열린 0.3초 안의 탭은 무시한다");
            ui.Activate(At(AdventureButton.Back), 1.31f);
            Assert.IsFalse(ui.TrainOpen, "뒤로");

            ui.Show(new StartView { Summary = "스테이지 1 · 방 1 · HP 1/1" }, 0f);
            ui.Activate(At(AdventureButton.NewRun), 1f);
            Assert.IsTrue(ui.ConfirmOpen, "진행 중인 모험이 있으면 확인 창");
            ui.Activate(At(AdventureButton.ConfirmGiveUp), 1.1f);
            Assert.IsNull(Next(ui, 1.1f));
            ui.Activate(At(AdventureButton.ConfirmGiveUp), 1.31f);
            Assert.AreEqual(new AdventurePick(PickKind.NewRun, 0), Next(ui, 1.31f));
        }

        [Test]
        public void ChallengeList_PicksOnlyOpenLevelsAndNewRunCarriesTheLevel()
        {
            var ui = new AdventureUi(new AdventureTimings());
            ui.Show(new StartView { OpenUpTo = 2 }, 0f);
            Assert.AreEqual(0, ui.Challenge, "화면이 뜨면 보통이다");
            ui.Activate(At(AdventureButton.ChallengePicker), 1f);
            Assert.IsTrue(ui.ChallengeListOpen);
            ui.Activate(At(AdventureButton.ChallengeRow, 2), 1.2f);
            Assert.AreEqual(0, ui.Challenge, "창이 막 열린 0.3초 안의 탭은 무시한다");
            ui.Activate(At(AdventureButton.ChallengeRow, 3), 1.4f);
            Assert.AreEqual(0, ui.Challenge, "열리지 않은 단계는 고르지 않는다");
            ui.Activate(At(AdventureButton.ChallengeRow, 2), 1.5f);
            Assert.AreEqual(2, ui.Challenge);
            Assert.IsNull(Next(ui, 1.5f), "줄을 눌러도 모험을 시작하지 않는다");
            ui.Activate(At(AdventureButton.ChallengeDone), 1.6f);
            Assert.IsFalse(ui.ChallengeListOpen);
            ui.Activate(At(AdventureButton.NewRun), 1.7f);
            Assert.IsNull(Next(ui, 1.7f), "창을 닫은 0.3초 안의 탭은 무시한다");
            ui.Activate(At(AdventureButton.NewRun), 2f);
            Assert.AreEqual(new AdventurePick(PickKind.NewRun, 2), Next(ui, 2f), "새로 시작은 고른 단계로 시작한다");

            ui.Show(new StartView { OpenUpTo = 2 }, 3f);
            Assert.AreEqual(0, ui.Challenge, "다시 뜨면 보통으로 돌아간다");
        }

        [Test]
        public void LockedChallengePicker_DoesNotOpen()
        {
            var ui = new AdventureUi(new AdventureTimings());
            ui.Show(new StartView { OpenUpTo = 0 }, 0f);
            ui.Activate(At(AdventureButton.ChallengePicker), 1f);
            Assert.IsFalse(ui.ChallengeListOpen, "깬 적이 없으면 창이 열리지 않는다");
            ui.Activate(At(AdventureButton.ChallengeRow, 1), 1.1f);
            Assert.AreEqual(0, ui.Challenge);
        }

        [Test]
        public void TreasureSecondChoice_TakesTheHeal()
        {
            var ui = new AdventureUi(new AdventureTimings());
            ui.Show(new CampView { Scene = SceneArt.OpenChest }, 0f);
            ui.Activate(At(AdventureButton.Second), 1f);
            Assert.IsFalse(ui.TrainOpen);
            Assert.AreEqual(new AdventurePick(PickKind.TakeHeal), Next(ui, 1f));
        }

        [Test]
        public void TooltipTaps_OnlyCloseOrSwitch()
        {
            var ui = new AdventureUi(new AdventureTimings());
            ui.Show(new AdventureResultView(), 0f);
            ui.Activate(At(AdventureButton.ResultCard, 3), 1f);
            Assert.AreEqual(TooltipSource.ResultCard, ui.Tooltip);
            ui.Activate(At(AdventureButton.ResultRelic, 0), 1.1f);
            Assert.AreEqual(TooltipSource.ResultRelic, ui.Tooltip, "다른 칸을 누르면 그 칸의 창으로 바꾼다");
            ui.Activate(At(AdventureButton.Home), 1.2f);
            Assert.AreEqual(TooltipSource.None, ui.Tooltip);
            Assert.IsNull(Next(ui, 2f), "창을 닫는 탭은 처음으로를 고르지 않는다");
        }
    }
}
