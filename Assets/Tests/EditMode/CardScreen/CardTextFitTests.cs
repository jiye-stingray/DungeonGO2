using System.Collections.Generic;
using System.Linq;
using DungeonGO2.Battle.View.Screen;
using DungeonGO2.CardScreen;
using DungeonGO2.Run;
using DungeonGO2.Tests.EditMode.Run;
using NUnit.Framework;
using UnityEditor;

namespace DungeonGO2.Tests.EditMode.CardScreen
{
    /// <summary>
    /// 카드 14장과 진화 10장의 모든 문구가 구운 글꼴로 한 줄에 들어가고 글꼴에 없는 글자가 없다.
    /// 문구는 데이터(augment-texts.json)에서 오므로 데이터를 고치면 여기서 걸린다. 폭은 CardScreenPainter 의 자리에서 잰 값이다.
    /// </summary>
    public sealed class CardTextFitTests
    {
        /// <summary>카드 글자 줄: 그림 칸 오른쪽(카드 x+37)에서 카드 안쪽 오른쪽 끝 5px 앞까지.</summary>
        private const int CardTextWidth = 118;
        /// <summary>레벨 칩: 카드 x+36 에서 안쪽 오른쪽 끝(x+157)까지.</summary>
        private const int ChipWidth = 121;
        /// <summary>위 막대 아랫줄 제목: 제목 자리에서 건너뛰기 버튼 2px 앞까지. 고른 뒤에는 버튼이 없어 오른쪽 끝(x177)까지.</summary>
        private static readonly int OfferTitleWidth = CardScreenPainter.SkipButton.x - 2 - CardScreenPainter.TopBarTitleX;
        private const int PickedTitleWidth = 177 - CardScreenPainter.TopBarTitleX;
        /// <summary>교체 화면 칸 줄의 스킬 이름: x+30 에서 "버림" 표(xMax-50) 앞까지.</summary>
        private const int RowNameWidth = 78;
        private const int ReplaceLabelWidth = CardScreenPainter.ReplaceLabelWidth;
        /// <summary>런 결과 창 한 줄: 창 x+24 에서 창 오른쪽 6px 앞까지.</summary>
        private const int ResultLineWidth = 110;

        private static BattleScreenArt Art => AssetDatabase.LoadAssetAtPath<BattleScreenArt>("Assets/Data/BattleScreen/BattleScreenArt.asset");
        private static PixelFont Font(BakedFont baked) => new PixelFont(baked.metrics, baked.atlas);

        private static AugmentCatalog Catalog => RunFixture.Trial.Catalog;
        private static AugmentTexts Texts => RunFixture.Texts;
        /// <summary>스탯 카드를 가장 많이 쌓을 수 있는 수: 3택마다 같은 카드를 고를 때(마지막 판 뒤에는 3택이 없다).</summary>
        private static int MaxStacks => RunFixture.Trial.BattleCount - 1;

        /// <summary>한 카드가 3택에 뜰 수 있는 모든 모양: 새 카드, 교체가 필요한 새 능동, 레벨업, 진화, 스탯 쌓기.</summary>
        private static IEnumerable<CardFace> AllFaces()
        {
            var max = Catalog.Config.MaxLevel;
            foreach (var card in Catalog.Augments)
            {
                yield return CardFace.Of(new OfferCard(card, 0, 1, false, null, false), Texts);
                if (card.Kind == AugmentKind.ActiveSkill) yield return CardFace.Of(new OfferCard(card, 0, 1, false, null, true), Texts);
                if (card.IsSkill)
                {
                    for (var level = 1; level < max - 1; level++) yield return CardFace.Of(new OfferCard(card, level, level + 1, false, null, false), Texts);
                    yield return CardFace.Of(new OfferCard(card, max - 1, max, true, null, false), Texts);
                }
                else
                {
                    for (var level = 1; level < MaxStacks; level++) yield return CardFace.Of(new OfferCard(card, level, level + 1, false, null, false), Texts);
                }
            }
        }

        [Test]
        public void Every_card_is_covered()
        {
            Assert.That(Catalog.Augments.Count, Is.EqualTo(14));
            Assert.That(AllFaces().Count(face => face.Evolves), Is.EqualTo(10));
        }

        [Test]
        public void Card_names_lines_and_chips_fit_on_one_line()
        {
            var g7 = Font(Art.galmuri7);
            var g9 = Font(Art.galmuri9);
            var g11 = Font(Art.galmuri11);
            var problems = new List<string>();
            foreach (var face in AllFaces())
            {
                Check(problems, g11, face.Name, CardTextWidth, face.Card.Id + " name");
                Check(problems, g9, face.Line, CardTextWidth, face.Card.Id + " line");
                var chip = face.Chip.Sum(part => Width(g7, part.Text)) + 4 * (face.Chip.Count - 1) + 6;
                if (face.Chip.Count > 0 && chip > ChipWidth) problems.Add($"{face.Card.Id} chip '{string.Join(" ", face.Chip.Select(part => part.Text))}' is {chip}px > {ChipWidth}");
                foreach (var part in face.Chip) Glyphs(problems, g7, part.Text, face.Card.Id + " chip");
                Check(problems, g9, face.PickedTitle, PickedTitleWidth, face.Card.Id + " picked title");
                Check(problems, g9, face.PickedRibbon, 40, face.Card.Id + " ribbon");
            }

            Assert.That(problems, Is.Empty, string.Join("\n", problems));
        }

        [Test]
        public void Fixed_words_fit()
        {
            var g7 = Font(Art.galmuri7);
            var g9 = Font(Art.galmuri9);
            var g11 = Font(Art.galmuri11);
            var g14 = Font(Art.galmuri14);
            var problems = new List<string>();
            Check(problems, g9, "승리! 카드를 고르세요", OfferTitleWidth, "offer title");
            Check(problems, g9, "엘리트 승리!", OfferTitleWidth, "elite title");
            Check(problems, g9, "칸 교체 · 버릴 스킬 고르기", PickedTitleWidth, "replace title");
            Check(problems, g7, "건너뛰기", 37, "skip");
            Check(problems, g7, "한 번 더", 37, "skip armed");
            Check(problems, g9, "한 번 더 누르면 카드 없이 넘어간다", ScreenLayout.Width - 4, "skip hint");
            Check(problems, g9, "이 스킬과 바꾼다", ScreenLayout.Width - 20, "replace hint");
            Check(problems, g7, "잠긴 칸은 캐릭터·무기 스킬이라 못 바꾼다", ScreenLayout.Width - 4, "locked hint");
            Check(problems, g7, "버린 스킬은 레벨까지 사라진다", ScreenLayout.Width - 4, "drop hint");
            Check(problems, g11, "취소", 54, "cancel");
            Check(problems, g9, "버릴 칸을 고르세요", ReplaceLabelWidth, "replace idle");
            Check(problems, g9, "버림", 30, "dropped tag");
            Check(problems, g7, "빈칸", 27, "empty slot");
            Check(problems, g14, "런 승리!", ScreenLayout.ResultWindow.width - 8, "run won");
            Check(problems, g14, "런 패배", ScreenLayout.ResultWindow.width - 8, "run lost");
            Check(problems, g11, "처음부터", 76, "restart");
            Check(problems, g9, "얻은 카드", ResultLineWidth, "cards");
            Check(problems, g9, "5판을 모두 이겼다", ScreenLayout.ResultWindow.width - 8, "summary won");
            Check(problems, g9, "5번째 판에서 쓰러졌다", ScreenLayout.ResultWindow.width - 8, "summary lost");
            Assert.That(problems, Is.Empty, string.Join("\n", problems));
        }

        [Test]
        public void Replace_rows_and_button_fit_every_skill_name()
        {
            var g7 = Font(Art.galmuri7);
            var g9 = Font(Art.galmuri9);
            var problems = new List<string>();
            var locked = Loadout.Of(new RunSession(RunFixture.Trial, 1)).Slots.Where(slot => slot.Locked).Select(slot => slot.Skill);
            var skills = Catalog.Augments.Where(card => card.Kind == AugmentKind.ActiveSkill).SelectMany(card => new[] { card.Skill, card.EvolvedSkill }).Concat(locked);
            foreach (var skill in skills)
            {
                Check(problems, g9, skill.Name, RowNameWidth, skill.Id + " row");
                var text = CardScreenPainter.ReplaceLabel(g9, skill.Name);
                var label = g9.Measure(text, outline: true).x;
                if (label > ReplaceLabelWidth) problems.Add($"{skill.Id} replace label '{text}' is {label}px > {ReplaceLabelWidth}");
            }

            foreach (var sub in new[] { "캐릭터 스킬 · 바꿀 수 없음", "무기 스킬 · 바꿀 수 없음", "진화 · 능동", "Lv2 · 능동" }) Check(problems, g7, sub, 104, "row sub");
            Assert.That(problems, Is.Empty, string.Join("\n", problems));
        }

        [Test]
        public void Run_result_lines_fit()
        {
            var g9 = Font(Art.galmuri9);
            var problems = new List<string>();
            var max = Catalog.Config.MaxLevel;
            foreach (var card in Catalog.Augments)
            {
                Check(problems, g9, card.Name + " 획득", ResultLineWidth, card.Id);
                if (card.IsSkill)
                {
                    Check(problems, g9, card.Name + " Lv" + (max - 1), ResultLineWidth, card.Id);
                    Check(problems, g9, card.EvolvedSkill.Name + " 진화", ResultLineWidth, card.Id);
                }
                else
                {
                    Check(problems, g9, card.Name + " " + MaxStacks + "개째", ResultLineWidth, card.Id);
                }
            }

            Assert.That(problems, Is.Empty, string.Join("\n", problems));
        }

        private static int Width(PixelFont font, string text) => font.Measure(text).x;

        private static void Check(List<string> problems, PixelFont font, string text, int width, string what)
        {
            var measured = Width(font, text);
            if (measured > width) problems.Add($"{what} '{text}' is {measured}px > {width} ({font.Name})");
            Glyphs(problems, font, text, what);
        }

        private static void Glyphs(List<string> problems, PixelFont font, string text, string what)
        {
            var missing = text.Where(c => !font.Has(c)).Distinct().ToList();
            if (missing.Count > 0) problems.Add($"{what} '{text}' has characters the font lacks: {string.Join(" ", missing)} ({font.Name})");
        }
    }
}
