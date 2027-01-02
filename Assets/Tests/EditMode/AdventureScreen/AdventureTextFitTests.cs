using System.Collections.Generic;
using System.Linq;
using DungeonGO2.Adventure;
using DungeonGO2.AdventureScreen;
using DungeonGO2.Battle;
using DungeonGO2.Battle.View;
using DungeonGO2.Battle.View.Screen;
using DungeonGO2.CardScreen;
using DungeonGO2.Tests.EditMode.Adventure;
using DungeonGO2.Tests.EditMode.Battle;
using NUnit.Framework;
using UnityEditor;

namespace DungeonGO2.Tests.EditMode.AdventureScreen
{
    /// <summary>
    /// 모험 화면에서 가장 긴 문구가 제 칸에 드는지 구운 글꼴로 잰다. 폭 한도는 시안 명세(spec.md)의 것이다.
    /// 몬스터·특성 이름은 지금 데이터(#54)의 것을 모두 넣고, 유물은 relics.json 을 읽는다.
    /// </summary>
    public sealed class AdventureTextFitTests
    {
        private PixelFont _g7, _g9, _g11;

        private static readonly string[] Monsters = { "슬라임", "고블린", "해골", "가면 오크", "오크 전사", "슬라임 킹" };
        private static readonly string[] Traits = { "단단한", "재빠른", "독을 품은", "성난" };

        [OneTimeSetUp]
        public void Load()
        {
            var art = AssetDatabase.LoadAssetAtPath<BattleScreenArt>("Assets/Data/BattleScreen/BattleScreenArt.asset");
            _g7 = new PixelFont(art.galmuri7.metrics, art.galmuri7.atlas);
            _g9 = new PixelFont(art.galmuri9.metrics, art.galmuri9.atlas);
            _g11 = new PixelFont(art.galmuri11.metrics, art.galmuri11.atlas);
        }

        private static void Fits(PixelFont font, string text, int max, string where)
        {
            foreach (var c in text.Where(c => c != '\n')) Assert.IsTrue(font.Has(c), $"{where}: '{c}' 가 {font.Name} 에 없다 ({text})");
            var w = font.Measure(text).x;
            Assert.LessOrEqual(w, max, $"{where}: \"{text}\" {w}px > {max}px");
        }

        private static void Lines(PixelFont font, string text, int width, int maxLines, string where)
        {
            var lines = TextWrap.Lines(font, text, width);
            Assert.LessOrEqual(lines.Count, maxLines, $"{where}: \"{text}\" 가 {lines.Count}줄");
            foreach (var line in lines) Fits(font, line, width, where);
        }

        /// <summary>#54 의 판 구성 열 개(전투 일곱, 엘리트 둘, 보스 하나). 엘리트는 맨 앞이 엘리트다.</summary>
        private static readonly (string Kind, string[] Foes)[] Encounters =
        {
            ("Battle", new[] { "슬라임", "슬라임" }), ("Battle", new[] { "고블린", "고블린" }), ("Battle", new[] { "슬라임", "고블린" }),
            ("Battle", new[] { "해골", "슬라임" }), ("Battle", new[] { "가면 오크", "가면 오크" }), ("Battle", new[] { "해골", "고블린", "고블린" }),
            ("Battle", new[] { "슬라임", "슬라임", "슬라임", "슬라임", "슬라임" }),
            ("Elite", new[] { "오크 전사" }), ("Elite", new[] { "오크 전사", "고블린" }),
            ("Boss", new[] { "슬라임 킹", "슬라임", "슬라임" })
        };

        [Test]
        public void DoorPlaques_FitTheLongestLineOfEveryEncounterAndTrait()
        {
            var lines = new List<string>();
            foreach (var (kind, foes) in Encounters)
            {
                var door = AdventureSamples.Door(kind == "Elite" ? DoorKind.Elite : kind == "Boss" ? DoorKind.Boss : DoorKind.Battle);
                door.Foes = foes.Select(name => new FoeView { MonsterId = name, Name = name }).ToList();
                foreach (var trait in kind == "Elite" ? Traits : new string[] { null })
                {
                    door.Trait = trait;
                    var plaque = AdventurePainter.DoorLines(door);
                    Assert.LessOrEqual(plaque.Count, 3, "명패는 3줄까지");
                    lines.AddRange(plaque);
                }

                Assert.LessOrEqual(AdventurePainter.MonsterStep(foes.Length, 56) * (foes.Length - 1) + 16, 56, "문 앞 몬스터 줄이 명패 폭 안");
            }

            foreach (var line in lines)
            {
                Fits(_g7, line, 48, "문 셋의 명패");
                Fits(_g7, line, 64, "문 둘의 명패");
            }

            foreach (var kind in new[] { "전투", "엘리트", "이벤트", "보물", "쉼터", "보스" }) Fits(_g9, kind, 48, "명패 첫 줄");
            Assert.LessOrEqual(_g7.Measure("모험 승리").x + 6, 56 - 6, "보스 문의 얻는 것 칩");
        }

        [Test]
        public void RunBar_FitsFourDigitNumbers()
        {
            Fits(_g9, "스테이지 3", 50, "런 막대 스테이지");
            Fits(_g9, "방 5/5", 30, "런 막대 방");
            Fits(_g9, "9999", 30, "런 막대 코인");
            Fits(_g7, "9999/9999", 48, "런 막대 HP");
            for (var i = 0; i < 5; i++) Fits(_g7, i == 2 ? "지금" : "이벤트", 32, "길 판 이름");
        }

        [Test]
        public void Relics_FitTheirCardTheTitleAndTheTooltip()
        {
            foreach (var relic in MonsterRelicData.Relics.Relics)
            {
                var (name, description) = (relic.Name, relic.Description);
                Fits(_g11, name, 80, "유물 카드 이름(획득! 띠 옆)");
                Fits(_g9, name + " 획득!", 177 - CardScreenPainter.TopBarTitleX, "유물 고르기 제목(고른 뒤라 건너뛰기가 없다)");
                Lines(_g9, description, 118, 2, "유물 카드 효과");
                Lines(_g9, description, RelicTooltip.TextWidth, 2, "유물 설명 창");
            }

            Fits(_g7, "얻은 곳: 스테이지 3 엘리트", RelicTooltip.TextWidth, "설명 창 덧붙임");
            Assert.LessOrEqual(_g7.Measure("최대 HP").x + _g7.Measure("9999 → 9999").x + 4 + 6, 121, "유리 검 칩");
        }

        [Test]
        public void Choices_FitTheLongestChipsAndReasons()
        {
            int Chip(params string[] parts) => parts.Sum(part => _g7.Measure(part).x) + 4 * (parts.Length - 1) + 6;
            Assert.LessOrEqual(Chip("60%", "코인 +50", "/", "40%", "일반 전투"), 148);
            Assert.LessOrEqual(Chip("HP -200 (20%)", "Atk +15%", "이번 모험"), 148);
            Assert.LessOrEqual(Chip("HP 가 모자라다 · HP -9999 (20%)"), 148);
            Assert.LessOrEqual(Chip("코인이 모자라다 · 코인 -999"), 148);
            Assert.LessOrEqual(Chip("HP", "9999 → 9999", "/ 9999"), 121, "쉬기 칩");
            Assert.LessOrEqual(Chip("단련할 카드가 없다"), 121);
            Assert.LessOrEqual(Chip("스탯 카드는 단련할 수 없다"), 124, "단련 줄 칩");
            Assert.LessOrEqual(Chip("철벽 치기"), 124, "단련 줄 진화 칩");
            Assert.LessOrEqual(Chip("피해 160% → 192%"), 124, "단련 줄 레벨업 칩");
            Assert.LessOrEqual(Chip("보호막 120% → 144%"), 124, "단련 줄 레벨업 칩");
            foreach (var name in new[] { "방패 치기", "전체 베기", "공격 단련", "피의 수확" })
                Assert.LessOrEqual(_g9.Measure(name).x + 4 + _g7.Measure("Lv2 → 진화").x, AdventurePainter.TrainRect(0).width - 31 - 5, $"단련 줄 이름과 레벨: {name}");
            Fits(_g9, "< 1/2 >", 90, "단련 목록 쪽 넘기기");
            Fits(_g9, "HP 를 최대의 30% 회복", 118, "큰 선택지 설명");
            Fits(_g9, "발로 찬다 (자리 확인용 예시)", 146, "선택지 이름");
        }

        [Test]
        public void StartAndResult_FitTheLongestNoticeAndLine()
        {
            foreach (var notice in new[] { SaveNotice.RestoredPrevious, SaveNotice.StartedOver, SaveNotice.RunDiscarded })
                Lines(_g9, AdventurePainter.NoticeText(notice), 150, 3, "저장 알림 띠");
            Lines(_g9, AdventurePainter.ConfirmText("스테이지 3 · 방 5"), 140, 4, "포기 확인 창");
            Fits(_g7, "스테이지 3 · 방 5 · HP 9999/9999", 130, "이어하기 요약");
            foreach (var trait in Traits)
            {
                foreach (var name in Monsters) Lines(_g9, $"스테이지 3 · 방 5 에서 {trait} {name}에게 쓰러졌다", 150, 2, "결과 한 줄");
            }
        }

        /// <summary>도전 단계의 글은 challenges.json 을 읽어 잰다. 단계 창의 줄은 조건을 두 줄 안에 적는다.</summary>
        [Test]
        public void Challenges_FitThePickerTheListAndTheBadges()
        {
            var book = ChallengeBook.Read(AdventureFixture.Bytes("Adventure", "challenges.json"));
            var rowText = AdventurePainter.ChallengeRowRect(0).width - 42;
            Lines(_g7, "조건 없음", rowText, 2, "단계 창 보통 줄");
            for (var level = 0; level <= book.MaxLevel; level++)
            {
                var name = AdventureViewBuilder.ChallengeName(level);
                Fits(_g9, name, 32, "단계 창 줄 이름");
                Fits(_g9, name + " >", 60, "도전 단계 자리의 고른 단계");
                if (level > 0) Lines(_g7, string.Join(" · ", book.Added[level - 1].Select(condition => condition.Text)), rowText, 2, $"단계 창 {level}단계 줄");
                Fits(_g11, AdventurePainter.ContinueTitle(level), 136, "이어하기 제목");
                Fits(_g7, AdventureViewBuilder.ChallengeBadge(level), 176 - (100 + 48) - 2, "런 막대 도전 단계(HP 숫자 오른쪽, 숫자는 48px 까지)");
                Fits(_g7, AdventureViewBuilder.ChallengeTitle(level), 150, "결과 창 위 도전 단계");
                Fits(_g9, AdventureViewBuilder.OpenedText(book, level), 140, "결과 창 새 단계 알림");
            }

            Fits(_g9, "도전 단계", 60, "도전 단계 자리 이름");
            Fits(_g7, AdventureViewBuilder.ChallengeLockedText, 136, "잠긴 도전 단계 자리");
            Fits(_g7, "고른 단계까지의 조건이 모두 붙는다", 156, "단계 창 안내");
            Fits(_g7, "잠김", 30, "단계 창 잠긴 줄");
        }

        /// <summary>결과 샘플의 "스테이지 N · 방 M" 은 진행 점(들어간 방 수)과 같은 방을 가리킨다.</summary>
        [Test]
        public void ResultSample_LineNamesTheRoomOfItsPips()
        {
            var art = AssetDatabase.LoadAssetAtPath<AdventureScreenArt>("Assets/Data/AdventureScreen/AdventureScreenArt.asset");
            var view = (AdventureResultView)new AdventureSamples(art).Make("result_lose");
            var stage = (view.RoomsGone - 1) / view.RoomsPerStage + 1;
            var room = (view.RoomsGone - 1) % view.RoomsPerStage + 1;
            StringAssert.StartsWith($"스테이지 {stage} · 방 {room} ", view.Line);
        }

        /// <summary>쉼터 샘플의 "고를 수 있는 카드 N장" 은 단련 목록에서 고를 수 있는 줄 수와 같다.</summary>
        [Test]
        public void RestSamples_CountTheirTrainableRows()
        {
            var samples = new AdventureSamples(AssetDatabase.LoadAssetAtPath<AdventureScreenArt>("Assets/Data/AdventureScreen/AdventureScreenArt.asset"));
            foreach (var name in new[] { "rest_main", "rest_many" })
            {
                var view = (CampView)samples.Make(name);
                var count = view.TrainRows.Count(row => row.Enabled);
                Assert.AreEqual($"{count}장", view.Second.Chips.Last().Text, name);
            }
        }

        /// <summary>새 몬스터 넷의 전투 화면 그림은 몬스터 id 로 찾는 재생 그림 표에 있다.</summary>
        [Test]
        public void NewMonsters_HaveTheirPackSpritesInTheBattleScreen()
        {
            var art = AssetDatabase.LoadAssetAtPath<BattlePlaybackArt>("Assets/Data/BattlePlayback/BattlePlaybackArt.asset");
            var expected = new Dictionary<string, string>
            {
                ["mon_slime_01"] = "swampy_anim_f0", ["mon_goblin"] = "goblin_idle_anim_f0", ["mon_skeleton"] = "skelet_idle_anim_f0",
                ["mon_masked_orc"] = "masked_orc_idle_anim_f0", ["mon_orc_warrior"] = "orc_warrior_idle_anim_f0", ["mon_slime_king"] = "big_zombie_idle_anim_f0"
            };
            foreach (var pair in expected)
            {
                var sprites = art.For(pair.Key, Side.Enemy);
                Assert.AreNotSame(art.defaultEnemy, sprites, pair.Key + " 의 그림이 있다");
                Assert.AreEqual(4, sprites.idle.Length, pair.Key);
                Assert.AreEqual(pair.Value, sprites.idle[0].name, pair.Key);
            }
        }

        /// <summary>유물 여섯과 모험 화면의 새 그림이 모험 그림 묶음에 있다.</summary>
        [Test]
        public void AdventureArt_HasEveryRelicIcon()
        {
            var art = AssetDatabase.LoadAssetAtPath<AdventureScreenArt>("Assets/Data/AdventureScreen/AdventureScreenArt.asset");
            var relicIcons = MonsterRelicData.Relics.Relics.Select(relic => relic.IconKey);
            foreach (var key in relicIcons.Concat(new[] { "icon_node_event", "icon_node_rest", "pip_done", "pip_now", "pip_todo", "pip_elite", "pip_boss", "doors_leaf_open" }))
            {
                Assert.IsNotNull(art.Get(key), key);
                Assert.AreEqual(key, art.Get(key).name);
            }
        }

        [Test]
        public void Give_up_dialog_promises_no_reward_the_game_does_not_give()
        {
            StringAssert.DoesNotContain("보상", AdventurePainter.ConfirmText("스테이지 3 · 방 5"), "포기해도 지금은 보상을 주지 않는다");
        }
    }
}
