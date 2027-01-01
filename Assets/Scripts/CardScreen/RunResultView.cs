using System;
using System.Collections.Generic;
using System.Linq;
using DungeonGO2.Battle.View.Screen;
using DungeonGO2.Run;
using UnityEngine;

namespace DungeonGO2.CardScreen
{
    /// <summary>런 결과 창의 한 줄: 3택 하나에서 한 일.</summary>
    public sealed class RunResultLine
    {
        public RunResultLine(string text, Sprite icon, bool skipped)
        {
            Text = text;
            Icon = icon;
            Skipped = skipped;
        }

        public string Text { get; }
        public Sprite Icon { get; }
        public bool Skipped { get; }
    }

    /// <summary>
    /// 끝난 런의 결과 창에 보일 값. 얻은 카드 목록은 런의 고른 기록(<see cref="RunSession.Picks"/>)이다(규칙 9-2).
    /// 창은 전투 결과 창(ScreenLayout.ResultWindow)과 같은 폭·모양이고 목록 줄 수만큼 높아진다.
    /// </summary>
    public sealed class RunResultView
    {
        public const int ListTop = 62;
        public const int LineStep = 14;

        private RunResultView(bool won, string summary, IReadOnlyList<RunResultLine> cards)
        {
            Won = won;
            Summary = summary;
            Cards = cards;
        }

        public bool Won { get; }
        public string Summary { get; }
        public IReadOnlyList<RunResultLine> Cards { get; }

        public static RunResultView Of(RunSession run, CardScreenArt art)
        {
            if (run == null) throw new ArgumentNullException(nameof(run));
            if (!run.IsOver) throw new InvalidOperationException("the run is not over");
            var catalog = run.Data.Catalog;
            var lines = run.Picks.Select(pick =>
            {
                if (pick.Skipped) return new RunResultLine("건너뜀", null, true);
                var card = catalog[pick.AugmentId];
                var evolved = card.IsSkill && pick.Level >= catalog.Config.MaxLevel;
                string text;
                if (evolved) text = card.EvolvedSkill.Name + " 진화";
                else if (pick.Level == 1) text = card.Name + " 획득";
                else text = card.IsSkill ? card.Name + " Lv" + pick.Level : card.Name + " " + pick.Level + "개째";
                return new RunResultLine(text, art != null ? art.CardIcon(card, evolved) : null, false);
            }).ToList();
            var won = run.Phase == RunPhase.Won;
            var summary = won ? run.Data.BattleCount + "판을 모두 이겼다" : (run.State.BattleIndex + 1) + "번째 판에서 쓰러졌다";
            return new RunResultView(won, summary, lines);
        }

        /// <summary>창의 자리. 목록 줄 수만큼 높고, 위 막대 아래와 아래 빈칸 사이 가운데에 놓는다.</summary>
        public static RectInt Window(int lines)
        {
            var width = ScreenLayout.ResultWindow.width;
            var height = ListTop + LineStep * Math.Max(1, lines) + 8 + 24 + 8;
            var y = Math.Max(ScreenLayout.TopBar.yMax + 4, (ScreenLayout.Height - ScreenLayout.SafeBottom - height) / 2);
            return new RectInt(ScreenLayout.ResultWindow.x, y, width, height);
        }

        /// <summary>"처음부터" 버튼. 전투 결과 창의 "계속" 버튼과 같은 크기다.</summary>
        public static RectInt Button(int lines)
        {
            var box = Window(lines);
            return new RectInt(box.x + 30, box.yMax - 32, 80, 24);
        }
    }
}
