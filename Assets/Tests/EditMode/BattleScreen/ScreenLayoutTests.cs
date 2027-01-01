using System.Collections.Generic;
using System.Linq;
using DungeonGO2.Battle.View;
using DungeonGO2.Battle.View.Screen;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace DungeonGO2.Tests.EditMode.BattleScreen
{
    /// <summary>
    /// 적 1~5마리와 보스 판에서 유닛 그림과 머리 위 줄(HP, 쉴드, 보스 에너지, 보스 HP 숫자, 상태 칩)이 서로 겹치지 않고 전장 안에 든다.
    /// 그림 크기는 실제 그림의 불투명 상자(sprite-boxes.json)로 잰다.
    /// </summary>
    public class ScreenLayoutTests
    {
        private const int StatusChips = 3;

        private static BattleScreenArt ScreenArt => AssetDatabase.LoadAssetAtPath<BattleScreenArt>("Assets/Data/BattleScreen/BattleScreenArt.asset");
        private static BattlePlaybackArt PlaybackArt => AssetDatabase.LoadAssetAtPath<BattlePlaybackArt>("Assets/Data/BattlePlayback/BattlePlaybackArt.asset");

        /// <summary>대기·달리기·맞음 프레임을 모두 합친 상자. 화면도 이 상자로 HUD 자리를 잰다.</summary>
        private static SpriteBox Frames(SpriteBoxes boxes, string sourceId)
        {
            var unit = PlaybackArt.units.First(candidate => candidate.sourceId == sourceId);
            return boxes.Union(unit.idle.Concat(unit.run).Append(unit.hit));
        }

        private static IEnumerable<TestCaseData> Cases()
        {
            foreach (var normal in new[] { "mon_slime_01", "mon_slime_guard" })
            {
                for (var count = 1; count <= ScreenLayout.MaxEnemies; count++)
                {
                    yield return new TestCaseData(normal, count, -1).SetName($"{normal} ×{count}");
                    yield return new TestCaseData(normal, count, 0).SetName($"{normal} ×{count} boss first");
                    if (count > 1) yield return new TestCaseData(normal, count, count - 1).SetName($"{normal} ×{count} boss last");
                }
            }
        }

        [TestCaseSource(nameof(Cases))]
        public void UnitsAndTheirHeads_DoNotOverlapAndStayOnTheField(string normal, int count, int bossOrder)
        {
            var boxes = new SpriteBoxes(ScreenArt.spriteBoxes);
            // 보스 HP 숫자와 플레이어 HP 글자는 긴 값으로 잰다. 플레이어 HP 는 다섯 자리(99999/99999)까지 잰다.
            var g7 = new PixelFont(ScreenArt.galmuri7.metrics, ScreenArt.galmuri7.atlas);
            var bossHp = g7.Measure("9999", outline: true);
            var playerHp = g7.Measure("99999/99999", outline: true);
            var units = new List<(string Name, RectInt[] Rects)>();

            var player = Frames(boxes, "player");
            var block = ScreenLayout.PlayerBlockOf(player, 3, StatusChips);
            units.Add(("player", new[]
            {
                ScreenLayout.InkRect(ScreenLayout.PlayerFeet, player), new RectInt(block.Hp.x, block.Hp.y - 2, block.Hp.width, block.Hp.height + 2),
                block.Energy, block.Statuses.Value,
                ScreenLayout.PlayerNumberOf(block, playerHp)
            }));
            // 펫 셋. 칸마다 세 그림 중 어느 것이 서도 되게 세 그림의 대기·달리기(돌진) 프레임을 합친 상자로 잰다.
            // 아군 표시는 발밑 그림자처럼 그림 아래 줄에 걸치므로, 그림과 표시를 합친 한 덩어리로 잰다.
            // 펫은 스킬을 쓸 때 오른쪽(적이나 플레이어 쪽)으로 돌진하므로 그 거리까지 잰다.
            var lunge = AssetDatabase.LoadAssetAtPath<BattlePlaybackSettings>("Assets/Data/BattlePlayback/BattlePlaybackSettings.asset").lungePx;
            var pet = boxes.Union(new[] { "imp", "angel", "tiny_slug" }.Select(key => PlaybackArt.units.First(unit => unit.sourceId == key)).SelectMany(unit => unit.idle.Concat(unit.run)));
            for (var slot = 0; slot < 3; slot++)
            {
                var feet = ScreenLayout.PetFeet(slot);
                var ink = ScreenLayout.InkRect(feet, pet);
                var mark = ScreenLayout.AllyMarkOf(feet);
                var xMin = Mathf.Min(ink.xMin, mark.xMin);
                var yMin = Mathf.Min(ink.yMin, mark.yMin);
                var footprint = new RectInt(xMin, yMin, Mathf.Max(ink.xMax + lunge, mark.xMax) - xMin, Mathf.Max(ink.yMax, mark.yMax) - yMin);
                units.Add(($"pet slot {slot} at {feet}", new[] { footprint }));
            }

            for (var order = 0; order < count; order++)
            {
                var boss = order == bossOrder;
                var box = Frames(boxes, boss ? "mon_slime_king" : normal).Flipped;
                var feet = ScreenLayout.EnemyFeet(order, count, bossOrder);
                var head = ScreenLayout.EnemyHeadOf(feet, box, boss, true, boss ? 3 : 0, boss ? bossHp.y : 0, StatusChips);
                // HP 줄은 쉴드 줄(윗변을 같이 쓰며 2px 위)까지 한 덩어리로 잰다.
                var hpAndShield = new RectInt(head.Hp.x, head.Hp.y - 2, head.Hp.width, head.Hp.height + 2);
                var rects = new List<RectInt> { ScreenLayout.InkRect(feet, box), hpAndShield, head.Statuses.Value };
                if (head.Energy.HasValue) rects.Add(head.Energy.Value);
                if (head.Number.HasValue) rects.Add(new RectInt(head.Number.Value.x - bossHp.x / 2, head.Number.Value.y, bossHp.x, bossHp.y));
                units.Add(($"enemy {order}{(boss ? " (boss)" : "")} at {feet}", rects.ToArray()));
            }

            var field = ScreenLayout.Field;
            foreach (var (name, rects) in units)
            {
                foreach (var rect in rects)
                {
                    Assert.That(rect.xMin >= field.xMin && rect.xMax <= field.xMax && rect.yMin >= field.yMin && rect.yMax <= field.yMax,
                        $"{name}: {rect} 가 전장 {field} 밖으로 나간다");
                }
            }

            foreach (var (name, rects) in units)
            {
                for (var a = 0; a < rects.Length; a++)
                {
                    for (var b = a + 1; b < rects.Length; b++)
                    {
                        Assert.IsFalse(rects[a].Overlaps(rects[b]), $"{name}: 같은 유닛의 {rects[a]} 와 {rects[b]} 가 겹친다");
                    }
                }
            }

            for (var a = 0; a < units.Count; a++)
            {
                for (var b = a + 1; b < units.Count; b++)
                {
                    foreach (var ra in units[a].Rects)
                    {
                        foreach (var rb in units[b].Rects)
                        {
                            Assert.IsFalse(ra.Overlaps(rb), $"{units[a].Name} {ra} 와 {units[b].Name} {rb} 가 겹친다");
                        }
                    }
                }
            }
        }

        [TestCase(1080, 1920, 0, 0, 6, 0)]
        [TestCase(720, 1280, 0, 0, 4, 0)]
        [TestCase(1170, 2532, 141, 102, 6, 0)]
        [TestCase(1536, 2048, 0, 0, 6, 0)]
        [TestCase(1080, 2400, 0, 0, 6, 0)]
        public void Fit_UsesOneIntegerZoomAndKeepsTheCanvasInTheSafeArea(int width, int height, int insetTop, int insetBottom, int zoom, int shift)
        {
            var safe = new Rect(0, insetBottom, width, height - insetTop - insetBottom);
            var fit = ScreenFit.For(width, height, safe);
            Assert.AreEqual(zoom, fit.Zoom, fit.ToString());
            Assert.AreEqual(shift, fit.ShiftPx, fit.ToString());

            var origin = fit.CanvasOrigin;
            Assert.GreaterOrEqual(origin.x, 0, "캔버스가 화면 폭 안이다");
            Assert.GreaterOrEqual(origin.y, insetTop, "윗줄이 노치 아래다");
            var canvasBottom = origin.y + ScreenLayout.Height * fit.Zoom;
            Assert.LessOrEqual(canvasBottom - ScreenLayout.SafeBottom * fit.Zoom, height - insetBottom, "버튼이 홈 표시줄 위다");
        }

        [Test]
        public void Fit_MovesTheCanvasDownUnderATallNotch()
        {
            // 남는 높이가 적고 노치가 깊은 화면: 가운데 두면 윗줄이 노치에 걸려 캔버스를 내린다.
            var fit = ScreenFit.For(1080, 2040, new Rect(0, 0, 1080, 2040 - 120));
            Assert.AreEqual(6, fit.Zoom);
            Assert.GreaterOrEqual(fit.CanvasOrigin.y, 120, fit.ToString());
            Assert.Greater(fit.ShiftPx, 0, fit.ToString());
        }

        [Test]
        public void Fit_ZoomsOutWhenNoShiftSatisfiesBothInsets()
        {
            var fit = ScreenFit.For(1080, 1920, new Rect(0, 150, 1080, 1920 - 150 - 150));
            Assert.Less(fit.Zoom, 6, fit.ToString());
            Assert.GreaterOrEqual(fit.CanvasOrigin.y, 150, fit.ToString());
        }

        /// <summary>화면에 뜨는 문구와 스킬 이름의 글자가 구운 글꼴마다 모두 들어 있다. 없는 글자는 빈칸으로 찍힌다.</summary>
        [Test]
        public void Fonts_HaveEveryCharacterTheScreenShows()
        {
            var texts = new List<string>
            {
                "에너지가 모자라요", "에너지 3 필요", "내 턴 · 행동을 고르세요", "에너지 2 · 공격으로 모으세요", "내 턴", "적의 턴 · 누르면 건너뛰기",
                "자동 전투 중", "행동 불가", "승리", "패배", "다시", "나가기", "계속", "전체", "공격", "라운드 30", "x1 x2 x3", "AUTO",
                "12라운드 만에 이겼다", "30라운드 안에 못 이겼다", "7라운드에서 쓰러졌다", "승리!", "자동", "120/120", "남은 적 5", "판 고르기", "적 5 · 보스 · 스킬 4", "+120", "MISS", "-1234", "+56"
            };
            var skills = System.IO.File.ReadAllText("Assets/Data/Battle/skills.json");
            texts.AddRange(System.Text.RegularExpressions.Regex.Matches(skills, "\"name\": *\"([^\"]*)\"").Select(match => match.Groups[1].Value));
            texts.AddRange(System.IO.Directory.GetFiles("Assets/Data/Battle", "*-battle.json").Select(System.IO.Path.GetFileNameWithoutExtension));

            var art = ScreenArt;
            foreach (var baked in art.Fonts)
            {
                var font = new PixelFont(baked.metrics, baked.atlas);
                var missing = texts.SelectMany(text => text).Where(c => c != ' ' && !font.Has(c)).Distinct().ToArray();
                CollectionAssert.IsEmpty(missing, font.Name + " 에 없는 글자");
            }
        }
    }
}
