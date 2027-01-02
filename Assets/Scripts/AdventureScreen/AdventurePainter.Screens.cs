using System;
using System.Collections.Generic;
using System.Linq;
using DungeonGO2.Battle.View;
using DungeonGO2.Battle.View.Screen;
using DungeonGO2.CardScreen;
using UnityEngine;

namespace DungeonGO2.AdventureScreen
{
    public sealed partial class AdventurePainter
    {
        // ---------------------------------------------------------------- 1. 갈림길 (1안 문 그림)

        /// <summary>문 가운데 x. 문 셋이면 30, 90, 150, 둘이면 50, 130, 하나면 90.</summary>
        public static int[] DoorCenters(int count) => count >= 3 ? new[] { 30, 90, 150 } : count == 2 ? new[] { 50, 130 } : new[] { 90 };

        /// <summary>명패 폭. 문 셋이면 56, 아니면 72.</summary>
        public static int PlaqueWidth(int count) => count >= 3 ? 56 : 72;

        /// <summary>문의 누르는 자리: 표시 칸부터 명패 아래까지.</summary>
        public static RectInt DoorTap(int index, int count)
        {
            var w = PlaqueWidth(count);
            return new RectInt(DoorCenters(count)[index] - w / 2, HudHeight + 4, w, 156);
        }

        private const int PathY = 222;

        private static string KindName(DoorKind kind)
        {
            switch (kind)
            {
                case DoorKind.Battle: return "전투";
                case DoorKind.Elite: return "엘리트";
                case DoorKind.Event: return "이벤트";
                case DoorKind.Treasure: return "보물";
                case DoorKind.Rest: return "쉼터";
                default: return "보스";
            }
        }

        private Sprite KindIcon(DoorKind kind)
        {
            switch (kind)
            {
                case DoorKind.Event: return Art("icon_node_event");
                case DoorKind.Treasure: return Art("chest_full_open_anim_f0");
                case DoorKind.Rest: return Art("icon_node_rest");
                default: return _b.attackIcon;
            }
        }

        /// <summary>적 이름을 처음 나온 차례로 묶어 "고블린 2" 처럼.</summary>
        private static IEnumerable<string> FoeCounts(IEnumerable<FoeView> foes)
        {
            var list = foes.ToList();
            return list.Select(foe => foe.Name).Distinct().Select(name => $"{name} {list.Count(foe => foe.Name == name)}");
        }

        /// <summary>명패의 둘째 줄부터(3줄까지).</summary>
        public static IReadOnlyList<string> DoorLines(DoorView door)
        {
            switch (door.Kind)
            {
                case DoorKind.Battle:
                case DoorKind.Boss:
                    return FoeCounts(door.Foes).ToList();
                case DoorKind.Elite:
                    var lines = new List<string> { door.Trait ?? "", door.Foes.Count > 0 ? door.Foes[0].Name : "" };
                    if (door.Foes.Count > 1) lines.Add("+ " + string.Join(" ", FoeCounts(door.Foes.Skip(1))));
                    return lines;
                case DoorKind.Event: return new[] { "무슨 일이", "생길까" };
                case DoorKind.Treasure: return new[] { "코인이나", "회복" };
                default: return new[] { "쉬기나", "단련" };
            }
        }

        /// <summary>명패 아래 얻는 것 칩. 엘리트가 줄 유물이 남아 있지 않으면 유물 대신 코인이다.</summary>
        public static IReadOnlyList<ChipPiece> DoorReward(DoorView door)
        {
            switch (door.Kind)
            {
                case DoorKind.Battle: return new[] { ChipPiece.Plain("카드"), ChipPiece.Gold("코인") };
                case DoorKind.Elite: return new[] { ChipPiece.Gold(door.Relic != null ? "유물" : "코인"), ChipPiece.Plain("카드") };
                case DoorKind.Boss: return new[] { ChipPiece.Gold("모험 승리") };
                default: return new ChipPiece[0];
            }
        }

        private void DrawCrossroad(CrossroadView view, AdventureUi ui, RectInt visible)
        {
            Field(visible, HudHeight, 3, false);
            RunHud(view.Bar, ui);
            var n = view.Doors.Count;
            var centers = DoorCenters(n);
            var pw = PlaqueWidth(n);
            for (var i = 0; i < n && i < centers.Length; i++)
            {
                var door = view.Doors[i];
                var cx = centers[i];
                var elite = door.Kind == DoorKind.Elite || door.Kind == DoorKind.Boss;
                var leafY = HudHeight + 64 - 32;
                _p.Sprite(Art("doors_frame_top"), cx - 16, leafY - 16, Order);
                _p.Sprite(Art(ui.OpenedDoor == i ? "doors_leaf_open" : "doors_leaf_closed"), cx - 16, leafY, Order);
                var icon = door.Kind == DoorKind.Elite ? door.Relic?.Icon ?? Art("coin_anim_f0") : KindIcon(door.Kind);
                WindowBox(cx - 10, HudHeight + 4, icon, 20, elite ? Palette.Red : Palette.Stone3);

                var floorY = HudHeight + 64 + 22;
                if (door.Foes.Count > 0) MonsterRow(door.Foes, cx, floorY, pw);

                var px = cx - pw / 2;
                var py = floorY + 4;
                const int ph = 70;
                CardFace(px, py, pw, ph, Face.Card, Lit(AdventureButton.Door, i), elite);
                _p.Text(G9, KindName(door.Kind), cx, py + 5, Palette.Outline, Order, TextAlign.Center);
                var lines = DoorLines(door);
                for (var l = 0; l < lines.Count && l < 3; l++)
                {
                    var color = door.Kind == DoorKind.Elite && l == 0 ? Palette.DarkRed : Palette.Outline;
                    _p.Text(G7, lines[l], cx, py + 18 + 10 * l, color, Order, TextAlign.Center);
                }

                var reward = DoorReward(door);
                if (reward.Count > 0) Chip(cx - ChipWidth(reward) / 2, py + ph - 17, reward);
                Target(DoorTap(i, n), AdventureButton.Door, i);
            }

            PathPanel(view, PathY);
            BarTooltip(view.Bar, ui);
        }

        /// <summary>몬스터 사이 간격. 12px 씩 겹쳐 세우고, 그러면 명패 폭을 넘는 마릿수(구성 최대인 다섯 마리)는 명패 폭 안에 들게 좁힌다.</summary>
        public static int MonsterStep(int count, int width) => count <= 1 ? 0 : System.Math.Min(12, (width - 16) / (count - 1));

        /// <summary>몬스터를 발 기준으로 세워 가운데 정렬한다.</summary>
        private void MonsterRow(IReadOnlyList<FoeView> foes, int cx, int floorY, int width)
        {
            var step = MonsterStep(foes.Count, width);
            var x0 = cx - (step * (foes.Count - 1) + 16) / 2;
            for (var i = 0; i < foes.Count; i++)
            {
                var sprite = Monster(foes[i].MonsterId);
                if (sprite == null) continue;
                _p.Sprite(sprite, x0 + step * i, floorY - PixelSnap.Height(sprite), Order);
            }
        }

        /// <summary>"이번 스테이지의 길": 방 칸 22×22 다섯을 점선으로 잇는다.</summary>
        private void PathPanel(CrossroadView view, int y)
        {
            PixelShapes.Panel(_p, 0, y, ScreenLayout.Width, 78, Order);
            _p.Text(G7, $"스테이지 {view.Bar.Stage} 의 길", 6, y + 5, Palette.Stone3, Order);
            var count = view.Path.Count;
            var xs = Enumerable.Range(0, count).Select(i => 12 + 34 * i).ToArray();
            for (var i = 0; i + 1 < count; i++)
            {
                for (var dx = xs[i] + 22; dx < xs[i + 1] - 1; dx += 3) _p.Rect(dx, y + 32, 2, 1, Palette.Stone2, Order);
            }

            for (var i = 0; i < count; i++)
            {
                var step = view.Path[i];
                var last = i == count - 1;
                var boss = last && view.Bar.BossStage;
                var frame = step.State == PathState.Done ? Palette.Stone2 : step.State == PathState.Now ? Palette.White : Palette.Stone1;
                if (last) frame = boss ? Palette.Plum : Palette.Red;
                WindowBox(xs[i], y + 22, null, 22, frame);
                if (last) PathFace(boss, xs[i] + 3, y + 25);
                else if (step.State == PathState.Now) _p.Sprite(Art("icon_node_event"), xs[i] + 3, y + 25, Order);
                else if (step.Kind.HasValue) _p.Sprite(KindIcon(step.Kind.Value), xs[i] + 3, y + 25, Order, false, step.State == PathState.Done ? _dark : null);

                string label;
                if (step.State == PathState.Now) label = "지금";
                else if (last) label = boss ? "보스" : "엘리트";
                else if (step.Kind.HasValue) label = KindName(step.Kind.Value);
                else label = "?";
                var color = step.State == PathState.Now ? Palette.Gold : Palette.Stone3;
                _p.Text(G7, label, xs[i] + 11, y + 48, color, Order, TextAlign.Center);
            }
        }

        /// <summary>길 판 마지막 칸의 얼굴 16×16: 엘리트는 오크 전사, 보스는 슬라임 킹 그림의 윗부분.</summary>
        private void PathFace(bool boss, int x, int y)
        {
            var sprite = Art(boss ? "big_zombie_idle_anim_f0" : "orc_warrior_idle_anim_f0");
            if (sprite == null) return;
            // 잘라 쓰는 자리는 그림 안의 원본 px(왼쪽 위 기준)이다. 그림 아래로 넘치는 줄은 비운다.
            var top = boss ? 6 : 5;
            var left = boss ? (PixelSnap.Width(sprite) - 16) / 2 : 0;
            var height = System.Math.Min(16, PixelSnap.Height(sprite) - top);
            _p.SpritePart(sprite, new RectInt(left, top, 16, height), x, y, Order);
        }

        // ---------------------------------------------------------------- 장면 (이벤트·쉼터·보물)

        /// <summary>x 10, 폭 160, 높이 64 의 밝은 작은 방. 가운데에 장면 그림, 가운데에서 40px 왼쪽에 플레이어.</summary>
        private void Vignette(int y, SceneArt scene)
        {
            const int x = 10, w = 160, h = 64;
            Rounded(x, y, w, h, Palette.Outline);
            var rx = x + 1;
            var ry = y + 1;
            var rw = w - 2;
            var rh = h - 2;
            for (var tx = -1; tx < w; tx += 16)
            {
                var left = System.Math.Max(0, -tx);
                var width = System.Math.Min(16, rw - tx) - left;
                if (width <= 0) continue;
                RoomTile(_b.wallMid, rx + tx + left, ry, left, width, 16);
                RoomTile(_b.wallTopMid, rx + tx + left, ry, left, width, 16);
                RoomTile(_b.wallMid, rx + tx + left, ry + 16, left, width, 16);
                RoomTile(_b.wallMid, rx + tx + left, ry + 32, left, width, 16);
                RoomTile(Art(tx % 48 != 0 ? "floor_1" : "floor_3"), rx + tx + left, ry + 48, left, width, rh - 48);
            }

            var cx = rx + rw / 2;
            switch (scene)
            {
                case SceneArt.BloodAltar:
                case SceneArt.Spring:
                    var color = scene == SceneArt.BloodAltar ? "red" : "blue";
                    _p.Sprite(Art("wall_fountain_top_1"), cx - 8, ry, Order);
                    _p.Sprite(Art($"wall_fountain_mid_{color}_anim_f0"), cx - 8, ry + 16, Order);
                    _p.Sprite(Art($"wall_fountain_basin_{color}_anim_f0"), cx - 8, ry + 32, Order);
                    break;
                case SceneArt.Smith:
                    var dwarf = Art("dwarf_m_idle_anim_f0");
                    _p.Sprite(dwarf, cx + 4, ry + 60 - PixelSnap.Height(dwarf), Order);
                    _p.Sprite(Art("weapon_hammer"), cx - 10, ry + 60 - 24, Order);
                    break;
                case SceneArt.Mimic: _p.Sprite(Art("chest_mimic_open_anim_f0"), cx - 8, ry + 44, Order); break;
                case SceneArt.OpenChest: _p.Sprite(Art("chest_full_open_anim_f2"), cx - 8, ry + 44, Order); break;
                case SceneArt.Campfire: _p.Sprite(Art("icon_node_rest"), cx - 8, ry + 44, Order); break;
            }

            var knight = Art("knight_m_idle_anim_f0");
            _p.Sprite(knight, cx - 40, ry + 60 - PixelSnap.Height(knight), Order);
        }

        /// <summary>작은 방의 타일 한 장을 방 안쪽에서 잘라 놓는다.</summary>
        private void RoomTile(Sprite sprite, int x, int y, int left, int width, int height)
        {
            if (sprite == null) return;
            var h = System.Math.Min(height, PixelSnap.Height(sprite));
            if (left == 0 && width >= 16 && h >= PixelSnap.Height(sprite)) _p.Sprite(sprite, x, y, Order);
            else _p.SpritePart(sprite, new RectInt(left, 0, width, h), x, y, Order);
        }

        /// <summary>장면 제목(가운데 90, 124)과 글(가운데, 3줄까지).</summary>
        private void EventPage(string title, string body)
        {
            const int titleY = 124;
            _p.Text(G11, title, 90, titleY, Palette.Gold, Order, TextAlign.Center);
            Para(G9, body, 90, titleY + 16, Palette.White, 160, 13, 3, TextAlign.Center);
        }

        // ---------------------------------------------------------------- 2. 이벤트

        public const int ChoiceY = 186;
        public const int ChoiceHeight = 32;
        public const int ChoiceGap = 7;

        public static RectInt ChoiceRect(int index) => new RectInt(10, ChoiceY + index * (ChoiceHeight + ChoiceGap), 160, ChoiceHeight);

        public static readonly RectInt ContinueButton = new RectInt(10, 258, 160, 30);

        private void DrawEvent(EventView view, AdventureUi ui, RectInt visible)
        {
            Field(visible, HudHeight, 1, true);
            RunHud(view.Bar, ui);
            Vignette(54, view.Scene);
            EventPage(view.Title, view.Body);
            if (view.Result != null)
            {
                var r = view.Result;
                CardFace(10, ChoiceY, 160, 52, Face.Card);
                _p.Text(G9, r.Headline, 90, ChoiceY + 6, Palette.Outline, Order, TextAlign.Center);
                _p.Text(G11, r.Change, 90, ChoiceY + 20, Palette.Outline, Order, TextAlign.Center);
                if (r.Chips.Count > 0) Chip(90 - ChipWidth(r.Chips) / 2, ChoiceY + 35, r.Chips);
                var b = ContinueButton;
                var face = PixelShapes.Button(_p, b.x, b.y, b.width, b.height, ButtonKind.Blue, Lit(AdventureButton.Continue), Order);
                _p.Text(G11, r.Fights ? "싸운다" : "계속", 90, face.y + 8, Palette.Outline, Order, TextAlign.Center);
                Target(b, AdventureButton.Continue);
            }
            else
            {
                for (var i = 0; i < view.Options.Count; i++)
                {
                    var rect = ChoiceRect(i);
                    var option = view.Options[i];
                    ChoiceRow(rect, option, Lit(AdventureButton.Option, i));
                    if (option.Enabled) Target(rect, AdventureButton.Option, i);
                }
            }

            BarTooltip(view.Bar, ui);
        }

        /// <summary>선택지 한 칸. 고를 수 없으면 돌 면, 이름 #d3bfa9, 이유 칩 주황, 오른쪽 위 자물쇠.</summary>
        private void ChoiceRow(RectInt r, ChoiceView option, bool lit)
        {
            var on = option.Enabled;
            CardFace(r.x, r.y, r.width, r.height, on ? Face.Card : Face.Off, lit && on);
            _p.Text(G9, option.Label, r.x + 7, r.y + 5, on ? Palette.Outline : Palette.Stone4, Order);
            Chip(r.x + 6, r.y + 18, on ? option.Chips : new[] { ChipPiece.Warning(option.Reason ?? "") });
            if (on) return;
            Rounded(r.x + r.width - 18, r.y + 3, 13, 13, Palette.Outline);
            _p.Rect(r.x + r.width - 17, r.y + 4, 11, 11, Palette.Stone2, Order);
            _p.Sprite(_b.badgeLock, r.x + r.width - 16, r.y + 5, Order);
        }

        // ---------------------------------------------------------------- 3·4. 쉼터와 보물

        public static readonly RectInt FirstChoice = new RectInt(10, 176, 160, 50);
        public static readonly RectInt SecondChoice = new RectInt(10, 238, 160, 50);

        public static RectInt TrainRect(int index) => new RectInt(10, 72 + index * 36, 160, 32);

        public static readonly RectInt BackButton = new RectInt(10, 262, 56, 28);
        public static readonly RectInt TrainPrevButton = new RectInt(84, 262, 28, 28);
        public static readonly RectInt TrainNextButton = new RectInt(142, 262, 28, 28);

        private void DrawCamp(CampView view, AdventureUi ui, RectInt visible)
        {
            Field(visible, HudHeight, 1, true);
            RunHud(view.Bar, ui);
            if (view.IsRest && ui.TrainOpen) DrawTrain(view, ui);
            else
            {
                Vignette(54, view.Scene);
                EventPage(view.Title, view.Body);
                BigChoice(FirstChoice, view.First, AdventureButton.First);
                BigChoice(SecondChoice, view.Second, AdventureButton.Second);
            }

            BarTooltip(view.Bar, ui);
        }

        private Sprite BigIconSprite(BigIcon icon) =>
            icon == BigIcon.Potion ? Art("flask_big_red") : icon == BigIcon.Train ? _b.SkillIcon("skill_smash", false) : null;

        /// <summary>쉼터·보물의 큰 선택지 160×50. 카드 한 장과 같은 짜임.</summary>
        private void BigChoice(RectInt r, BigChoiceView choice, AdventureButton button)
        {
            var on = choice.Enabled;
            var material = on ? null : _stone;
            CardFace(r.x, r.y, r.width, r.height, on ? Face.Card : Face.Off, on && Lit(button));
            WindowBox(r.x + 5, r.y + 5, BigIconSprite(choice.Icon), 26, Palette.Stone3, material);
            if (choice.Icon == BigIcon.Coins) CoinPile(r.x + 10, r.y + 10, material);
            var text = on ? Palette.Outline : Palette.Stone4;
            _p.Text(G11, choice.Name, r.x + 37, r.y + 6, text, Order);
            _p.Text(G9, choice.Description, r.x + 37, r.y + 21, text, Order);
            Chip(r.x + 36, r.y + 33, on ? choice.Chips : new[] { ChipPiece.Warning(choice.Reason ?? "") });
            if (on) Target(r, button);
        }

        /// <summary>단련할 카드 목록. 한 쪽에 다섯 줄이고, 넘치면 아래에 쪽 넘기기가 생긴다. 줄의 순서는 목록 전체의 순서다.</summary>
        private void DrawTrain(CampView view, AdventureUi ui)
        {
            // 제목은 벽 윗면의 밝은 띠에 걸리므로 런 막대와 같은 판을 깔아 읽히게 한다.
            const string title = "단련할 카드를 고르세요";
            var w = G9.Measure(title).x;
            PixelShapes.Panel(_p, 90 - w / 2 - 6, 52, w + 12, 17, Order);
            _p.Text(G9, title, 90, 56, Palette.Gold, Order, TextAlign.Center);
            var first = ui.TrainPage * AdventureUi.TrainRowsPerPage;
            for (var i = first; i < Math.Min(view.TrainRows.Count, first + AdventureUi.TrainRowsPerPage); i++)
            {
                var row = view.TrainRows[i];
                var r = TrainRect(i - first);
                var on = row.Enabled;
                CardFace(r.x, r.y, r.width, r.height, on ? Face.Card : Face.Off, on && Lit(AdventureButton.TrainRow, i));
                WindowBox(r.x + 4, r.y + 3, row.Icon, 22, Palette.Stone3, on ? null : _stone);
                _p.Text(G9, row.Name, r.x + 31, r.y + 4, on ? Palette.Outline : Palette.Stone4, Order);
                if (on && !string.IsNullOrEmpty(row.Level)) _p.Text(G7, row.Level, r.xMax - 5, r.y + 5, Palette.Outline, Order, TextAlign.Right);
                Chip(r.x + 30, r.y + 16, on ? row.Chips : new[] { ChipPiece.Plain(row.Reason ?? "") });
                if (on) Target(r, AdventureButton.TrainRow, i);
            }

            var b = BackButton;
            var face = PixelShapes.Button(_p, b.x, b.y, b.width, b.height, ButtonKind.Stone, Lit(AdventureButton.Back), Order);
            _p.Text(G9, "뒤로", b.x + b.width / 2, face.y + 7, Palette.White, Order, TextAlign.Center);
            Target(b, AdventureButton.Back);

            var pages = ui.TrainPages;
            if (pages <= 1)
            {
                _p.Text(G7, "누르면 바로 단련한다", 120, 270, Palette.Stone3, Order, TextAlign.Center);
                return;
            }

            if (ui.TrainPage > 0) PageButton(TrainPrevButton, "<", AdventureButton.TrainPrev);
            if (ui.TrainPage < pages - 1) PageButton(TrainNextButton, ">", AdventureButton.TrainNext);
            var mid = (TrainPrevButton.xMax + TrainNextButton.x) / 2;
            _p.Text(G9, $"{ui.TrainPage + 1}/{pages}", mid, 270, Palette.White, Order, TextAlign.Center);
        }

        private void PageButton(RectInt b, string label, AdventureButton button)
        {
            var face = PixelShapes.Button(_p, b.x, b.y, b.width, b.height, ButtonKind.Stone, Lit(button), Order);
            _p.Text(G9, label, b.x + b.width / 2, face.y + 7, Palette.White, Order, TextAlign.Center);
            Target(b, button);
        }

        // ---------------------------------------------------------------- 5. 유물 고르기

        public static readonly RectInt SkipButton = new RectInt(134, 3, 43, 18);

        public static RectInt RelicCardRect(int index) => new RectInt(10, index == 0 ? 40 : 124, 160, 64);

        private void DrawRelicPick(RelicPickView view, AdventureUi ui, RectInt visible, float now)
        {
            Field(visible, 24, 1, true);
            var picked = ui.PickedRelic;
            var armed = ui.SkipArmed(now);

            PixelShapes.Panel(_p, 0, 0, ScreenLayout.Width, 24, Order);
            CardScreenPainter.TopBarPlace(_p, G7, "스테이지", view.Where, Order);
            var title = picked.HasValue ? view.Offers[picked.Value].Relic.Name + " 획득!" : "유물을 고르세요";
            _p.Text(G9, title, CardScreenPainter.TopBarTitleX, CardScreenPainter.TopBarTitleY, Palette.Gold, Order);
            if (!picked.HasValue)
            {
                var b = SkipButton;
                var face = PixelShapes.Button(_p, b.x, b.y, b.width, b.height, armed ? ButtonKind.Red : ButtonKind.Stone, Lit(AdventureButton.Skip), Order);
                var label = _p.TextSprite(G7, armed ? "한 번 더" : "건너뛰기", Palette.White, armed ? Palette.Outline : (Color32?)null);
                _p.Sprite(label, face.x + (face.width - PixelSnap.Width(label)) / 2, face.y + 4 - (armed ? 1 : 0), Order);
                Target(b, AdventureButton.Skip);
            }

            for (var i = 0; i < view.Offers.Count && i < 2; i++)
            {
                var r = RelicCardRect(i);
                var dim = picked.HasValue && picked.Value != i;
                if (dim) _p.Tint = _dark;
                RelicCard(r, view.Offers[i], picked == i, !picked.HasValue && Lit(AdventureButton.RelicCard, i));
                _p.Tint = null;
                if (!picked.HasValue) Target(r, AdventureButton.RelicCard, i);
            }

            if (view.Offers.Count == 1) _p.Text(G9, "남은 유물이 하나뿐이다", 90, 140, Palette.Stone3, Order, TextAlign.Center);

            PixelShapes.Panel(_p, 0, 216, ScreenLayout.Width, 104, Order);
            _p.Text(G7, "가진 유물", 6, 222, Palette.Stone3, Order);
            var mine = view.Owned.ToList();
            if (picked.HasValue) mine.Add(view.Offers[picked.Value].Relic);
            for (var i = 0; i < mine.Count; i++)
            {
                var x = 6 + 20 * i;
                const int y = 234;
                var fresh = picked.HasValue && i == mine.Count - 1 && ui.NewRelicLit(now);
                _p.Rect(x, y, 18, 18, Palette.Outline, Order);
                _p.Rect(x + 1, y + 1, 16, 16, fresh ? Palette.White : Palette.Stone2, Order);
                _p.Rect(x + 2, y + 2, 14, 14, Palette.Stone1, Order);
                _p.Sprite(mine[i].Icon, x + 1, y + 1, Order);
            }

            string note;
            Color32 color;
            if (picked.HasValue)
            {
                note = "다음 전투부터 듣는다";
                color = Palette.Stone4;
            }
            else if (armed)
            {
                note = "한 번 더 누르면 유물 없이 넘어간다";
                color = Palette.Orange;
            }
            else
            {
                note = "유물은 모험이 끝날 때까지 남는다";
                color = Palette.Stone3;
            }

            _p.Text(G9, note, 90, 264, color, Order, TextAlign.Center);
        }

        private void RelicCard(RectInt r, RelicOfferView offer, bool picked, bool lit)
        {
            var relic = offer.Relic;
            CardFace(r.x, r.y, r.width, r.height, Face.Relic, lit);
            WindowBox(r.x + 5, r.y + 5, relic.Icon, 26, Palette.Gold);
            _p.Text(G11, relic.Name, r.x + 37, r.y + 6, Palette.Outline, Order);
            Para(G9, relic.Description, r.x + 37, r.y + 21, Palette.Outline, 118, 12, 2);
            if (offer.Chips.Count > 0) Chip(r.x + 36, r.y + 46, offer.Chips);
            if (!picked) return;
            var label = _p.TextSprite(G9, "획득!", Palette.Outline);
            var rw = PixelSnap.Width(label) + 6;
            Rounded(r.x + r.width - rw - 4, r.y - 6, rw, 12, Palette.Outline);
            _p.Rect(r.x + r.width - rw - 3, r.y - 5, rw - 2, 10, Palette.White, Order);
            _p.Sprite(label, r.x + r.width - rw - 1, r.y - 4, Order);
        }

        // ---------------------------------------------------------------- 7. 모험 결과

        private static readonly RectInt ResultPanel = new RectInt(8, 16, 164, 280);
        public static readonly RectInt HomeButton = new RectInt(30, 256, 120, 30);

        public static RectInt ResultCardCell(int index) => new RectInt(16 + 21 * (index % 7), 124 + 32 * (index / 7), 20, 20);

        public static RectInt ResultRelicCell(int index) => new RectInt(16 + 21 * index, 202, 20, 20);

        private void DrawResult(AdventureResultView view, AdventureUi ui, RectInt visible)
        {
            Field(visible, 0, 1, true);
            var box = ResultPanel;
            PixelShapes.Panel(_p, box.x, box.y, box.width, box.height, Order);
            ChallengeTab(AdventureViewBuilder.ChallengeTitle(view.Challenge), view.Challenge > 0, box.y);
            _p.Text(G14, view.Won ? "모험 승리!" : "모험 실패", 90, box.y + 10, view.Won ? Palette.Gold : Palette.Stone4, Order, TextAlign.Center);
            Para(G9, view.Line, 90, box.y + 30, Palette.White, 150, 12, 2, TextAlign.Center);

            var yy = box.y + 30 + 12 * 2 + 4;
            _p.Text(G7, "간 거리", box.x + 8, yy, Palette.Stone3, Order);
            _p.Text(G9, $"{view.RoomsGone} / {view.TotalRooms} 방", box.xMax - 8, yy - 1, Palette.White, Order, TextAlign.Right);
            const int pipStage = 45, pipRoom = 8;
            var px = 90 - ((pipStage - 6) * view.Stages + 12) / 2;
            for (var i = 0; i < view.TotalRooms; i++)
            {
                string kind;
                if (i < view.RoomsGone - (view.Won ? 0 : 1)) kind = "done";
                else if (!view.Won && i == view.RoomsGone - 1) kind = "elite";
                else kind = "todo";
                _p.Sprite(Art("pip_" + kind), px + i / view.RoomsPerStage * pipStage + i % view.RoomsPerStage * pipRoom, yy + 13, Order);
            }

            for (var s = 0; s < view.Stages; s++) _p.Text(G7, (s + 1).ToString(), px + s * pipStage + 19, yy + 23, Palette.Stone2, Order, TextAlign.Center);

            yy += 38;
            _p.Text(G7, "얻은 카드", box.x + 8, yy, Palette.Stone3, Order);
            _p.Text(G7, $"{view.Cards.Count}장", box.xMax - 8, yy, Palette.Stone4, Order, TextAlign.Right);
            for (var i = 0; i < view.Cards.Count && i < 14; i++)
            {
                var card = view.Cards[i];
                var cell = ResultCardCell(i);
                var open = ui.Tooltip == TooltipSource.ResultCard && ui.TooltipIndex == i;
                WindowBox(cell.x, cell.y, card.Icon, 20, open ? Palette.White : card.Evolved ? Palette.Gold : Palette.Stone3);
                _p.Text(G7, card.Label, cell.x + 10, cell.y + 22, card.Evolved ? Palette.Gold : Palette.Stone4, Order, TextAlign.Center);
                Target(cell, AdventureButton.ResultCard, i);
            }

            yy += 12 + 32 * 2 + 2;
            _p.Text(G7, "얻은 유물", box.x + 8, yy, Palette.Stone3, Order);
            for (var i = 0; i < view.Relics.Count; i++)
            {
                var cell = ResultRelicCell(i);
                var open = ui.Tooltip == TooltipSource.ResultRelic && ui.TooltipIndex == i;
                WindowBox(cell.x, cell.y, view.Relics[i].Icon, 20, open ? Palette.White : Palette.Gold);
                Target(cell, AdventureButton.ResultRelic, i);
            }

            yy += 40;
            if (view.Opened != null) OpenedBand(view.Opened, yy - 4);
            else _p.Text(G7, "눌러서 이름과 효과를 본다", 90, yy, Palette.Stone2, Order, TextAlign.Center);
            var b = HomeButton;
            var face = PixelShapes.Button(_p, b.x, b.y, b.width, b.height, ButtonKind.Blue, Lit(AdventureButton.Home), Order);
            _p.Text(G11, "처음으로", 90, face.y + 8, Palette.Outline, Order, TextAlign.Center);
            Target(b, AdventureButton.Home);

            if (ui.Tooltip == TooltipSource.ResultCard && ui.TooltipIndex >= 0 && ui.TooltipIndex < view.Cards.Count)
            {
                var card = view.Cards[ui.TooltipIndex];
                var cell = ResultCardCell(ui.TooltipIndex);
                RelicTooltip.Draw(_p, G9, G7, cell.x + 10, cell.yMax + 4, card.Name, card.Description, null, Order);
            }
            else if (ui.Tooltip == TooltipSource.ResultRelic && ui.TooltipIndex >= 0 && ui.TooltipIndex < view.Relics.Count)
            {
                var relic = view.Relics[ui.TooltipIndex];
                var cell = ResultRelicCell(ui.TooltipIndex);
                RelicTooltip.Draw(_p, G9, G7, cell.x + 10, cell.yMax + 4, relic.Name, relic.Description, relic.Origin, Order);
            }
        }

        /// <summary>결과 창 윗변에 붙은 작은 판(그 모험의 단계). 벽 윗면 줄 위에 있어 판을 바탕으로 깐다. 보통은 회색, 도전 단계는 금색이다.</summary>
        private void ChallengeTab(string text, bool challenge, int panelTop)
        {
            var w = G7.Measure(text).x + 12;
            PixelShapes.Panel(_p, 90 - w / 2, panelTop - 14, w, 15, Order);
            _p.Text(G7, text, 90, panelTop - 10, challenge ? Palette.Gold : Palette.Stone4, Order, TextAlign.Center);
        }

        /// <summary>결과 창에서 새로 열린 단계를 알리는 금색 띠(K 귀퉁이 2단, 테두리 1px 금색).</summary>
        private void OpenedBand(string text, int y)
        {
            const int h = 18;
            Rounded(16, y, 148, h, Palette.Outline);
            Rounded(17, y + 1, 146, h - 2, Palette.Gold);
            Rounded(18, y + 2, 144, h - 4, Palette.Outline);
            _p.Text(G9, text, 90, y + 4, Palette.Gold, Order, TextAlign.Center);
        }

        // ---------------------------------------------------------------- 8. 시작

        public static readonly RectInt ContinueRunButton = new RectInt(20, 186, 140, 44);
        public static readonly RectInt NewRunButtonWithRun = new RectInt(20, 238, 140, 30);
        public static readonly RectInt NewRunButton = new RectInt(20, 200, 140, 34);
        private const int NoticeY = 6;
        private static readonly RectInt ConfirmBox = new RectInt(14, 100, 152, 0);

        /// <summary>저장 알림의 글(11-1 의 셋).</summary>
        public static string NoticeText(SaveNotice notice)
        {
            switch (notice)
            {
                case SaveNotice.RestoredPrevious: return "마지막 저장을 읽지 못해 그 앞 저장으로 이어 갑니다.";
                case SaveNotice.StartedOver: return "저장을 읽지 못해 처음부터 시작합니다. 읽지 못한 파일은 지우지 않고 남겨 두었습니다.";
                case SaveNotice.RunDiscarded: return "게임이 바뀌어 진행 중이던 모험을 이어 갈 수 없습니다. 캐릭터와 펫은 그대로입니다.";
                default: return null;
            }
        }

        /// <summary>포기 확인 창의 글.</summary>
        public static string ConfirmText(string place) => $"{place} 까지 간\n지금 모험을 패배로 끝낸다.\n되돌릴 수 없다.";

        /// <summary>포기 확인 창의 버튼 둘(취소, 포기하고 시작).</summary>
        public RectInt[] ConfirmButtons(string place)
        {
            var h = ConfirmHeight(place);
            var y = ConfirmBox.y + h - 34;
            var x = ConfirmBox.x + (ConfirmBox.width - (56 + 80) - 6) / 2;
            return new[] { new RectInt(x, y, 56, 28), new RectInt(x + 56 + 6, y, 80, 28) };
        }

        private int ConfirmHeight(string place) => 34 + 13 * TextWrap.Lines(G9, ConfirmText(place), 140).Count + 36;

        private void DrawStart(StartView view, AdventureUi ui, RectInt visible)
        {
            var dialog = ui.ConfirmOpen || ui.ChallengeListOpen;
            _p.Tint = dialog ? _dark : null;
            Field(visible, 0, 3, false, 2, 8);
            _p.Text(G14, "DungeonGO2", 90, 110, Palette.Gold, Order, TextAlign.Center, Palette.Outline);
            _p.Text(G7, "(가제)", 90, 130, Palette.Stone4, Order, TextAlign.Center, Palette.Outline);
            if (view.Character != null) _p.Sprite(view.Character, 82, 170 - PixelSnap.Height(view.Character), Order);
            var petX = new[] { 64, 100, 46, 118 };
            for (var i = 0; i < view.Pets.Count && i < petX.Length; i++)
            {
                if (view.Pets[i] != null) _p.Sprite(view.Pets[i], petX[i], 170 - PixelSnap.Height(view.Pets[i]), Order);
            }

            if (view.HasRun)
            {
                var b = ContinueRunButton;
                var face = PixelShapes.Button(_p, b.x, b.y, b.width, b.height, ButtonKind.Blue, !dialog && Lit(AdventureButton.ContinueRun), Order);
                _p.Text(G11, ContinueTitle(view.RunChallenge), 90, face.y + 6, Palette.Outline, Order, TextAlign.Center);
                _p.Text(G7, view.Summary, 90, face.y + 24, Palette.Outline, Order, TextAlign.Center);
                if (!dialog) Target(b, AdventureButton.ContinueRun);
                b = NewRunButtonWithRun;
                face = PixelShapes.Button(_p, b.x, b.y, b.width, b.height, ButtonKind.Stone, !dialog && Lit(AdventureButton.NewRun), Order);
                _p.Text(G11, "새로 시작", 90, face.y + 7, Palette.White, Order, TextAlign.Center);
                if (!dialog) Target(b, AdventureButton.NewRun);
            }
            else
            {
                var b = NewRunButton;
                var face = PixelShapes.Button(_p, b.x, b.y, b.width, b.height, ButtonKind.Blue, !dialog && Lit(AdventureButton.NewRun), Order);
                _p.Text(G11, "새로 시작", 90, face.y + 9, Palette.Outline, Order, TextAlign.Center);
                if (!dialog) Target(b, AdventureButton.NewRun);
            }

            if (view.Challenges.Count > 0) ChallengePicker(view, ui, view.HasRun ? ChallengePickerWithRun : ChallengePickerAlone, !dialog);

            var notice = NoticeText(view.Notice);
            if (notice != null && !ui.NoticeClosed)
            {
                var h = NoticeBand(notice, NoticeY);
                if (!dialog) Target(new RectInt(4, NoticeY, 172, h), AdventureButton.Notice);
            }

            _p.Tint = null;
            if (ui.ConfirmOpen) Confirm(view.Place);
            else if (ui.ChallengeListOpen) ChallengeList(view, ui);
        }

        /// <summary>이어하기 버튼의 제목. 그 모험의 단계를 붙인다("이어하기 · 보통", "이어하기 · 도전 3").</summary>
        public static string ContinueTitle(int challenge) => "이어하기 · " + AdventureViewBuilder.ChallengeBadge(challenge);

        public static readonly RectInt ChallengePickerAlone = new RectInt(20, 242, 140, 24);
        public static readonly RectInt ChallengePickerWithRun = new RectInt(20, 276, 140, 24);

        /// <summary>
        /// 새로 시작 아래의 도전 단계 자리. 깬 적이 없으면 돌 패널에 잠긴 까닭만 적고 누를 자리가 없다.
        /// 열려 있으면 돌 버튼에 "도전 단계" 와 고른 단계를 적고, 누르면 단계 창이 열린다.
        /// </summary>
        private void ChallengePicker(StartView view, AdventureUi ui, RectInt b, bool live)
        {
            if (view.ChallengeLocked)
            {
                PixelShapes.Panel(_p, b.x, b.y + 2, b.width, b.height - 4, Order, Palette.Stone1, Palette.Stone2);
                _p.Text(G7, view.LockedText, 90, b.y + 8, Palette.Stone3, Order, TextAlign.Center);
                return;
            }

            var face = PixelShapes.Button(_p, b.x, b.y, b.width, b.height, ButtonKind.Stone, live && Lit(AdventureButton.ChallengePicker), Order);
            _p.Text(G9, "도전 단계", face.x + 6, face.y + 5, Palette.White, Order);
            _p.Text(G9, AdventureViewBuilder.ChallengeName(ui.Challenge) + " >", face.xMax - 6, face.y + 5, ui.Challenge > 0 ? Palette.Gold : Palette.Stone4, Order, TextAlign.Right);
            if (live) Target(b, AdventureButton.ChallengePicker);
        }

        private static readonly RectInt ChallengeBox = new RectInt(8, 22, 164, 0);
        private const int ChallengeRowTop = 50, ChallengeRowStep = 30, ChallengeRowHeight = 28;

        /// <summary>단계 창의 한 줄 자리(0 이 보통).</summary>
        public static RectInt ChallengeRowRect(int level) => new RectInt(ChallengeBox.x + 4, ChallengeBox.y + ChallengeRowTop + ChallengeRowStep * level, ChallengeBox.width - 8, ChallengeRowHeight);

        /// <summary>단계 창의 정하기 버튼.</summary>
        public static RectInt ChallengeDoneButton(int rows) => new RectInt(50, ChallengeBox.y + ChallengeRowTop + ChallengeRowStep * rows + 4, 80, 28);

        /// <summary>
        /// 도전 단계 창. 보통부터 가장 높은 단계까지 한 줄씩, 줄마다 그 단계가 더하는 조건을 적는다.
        /// 고른 단계까지의 줄은 금색 띠로 묶어 쌓인 조건을 보이고, 고른 줄은 흰 테두리다. 잠긴 줄은 어둡고 눌리지 않는다.
        /// </summary>
        private void ChallengeList(StartView view, AdventureUi ui)
        {
            var rows = view.Challenges;
            var done = ChallengeDoneButton(rows.Count);
            var box = ChallengeBox;
            PixelShapes.Panel(_p, box.x, box.y, box.width, done.yMax + 8 - box.y, Order);
            _p.Text(G11, "도전 단계", 90, box.y + 8, Palette.Gold, Order, TextAlign.Center);
            _p.Text(G7, "고른 단계까지의 조건이 모두 붙는다", 90, box.y + 26, Palette.Stone4, Order, TextAlign.Center);
            for (var i = 0; i < rows.Count; i++)
            {
                var row = rows[i];
                var r = ChallengeRowRect(i);
                var chosen = row.Level == ui.Challenge;
                var stacked = row.Open && row.Level > 0 && row.Level <= ui.Challenge;
                if (chosen) _p.Rect(r.x - 1, r.y - 1, r.width + 2, r.height + 2, Palette.White, Order);
                _p.Rect(r.x, r.y, r.width, r.height, Palette.Outline, Order);
                _p.Rect(r.x + 1, r.y + 1, r.width - 2, r.height - 2, row.Open ? Palette.Stone2 : Palette.Stone1, Order);
                if (stacked) _p.Rect(r.x + 1, r.y + 1, 2, r.height - 2, Palette.Gold, Order);
                var nameColor = !row.Open ? Palette.Stone3 : chosen || stacked ? Palette.Gold : Palette.White;
                _p.Text(G9, row.Name, r.x + 6, r.y + 4, nameColor, Order);
                if (!row.Open) _p.Text(G7, "잠김", r.x + 6, r.y + 17, Palette.Stone3, Order);
                Para(G7, row.Added, r.x + 38, r.y + 5, row.Open ? Palette.White : Palette.Stone3, r.width - 42, 10, 2);
                if (row.Open) Target(r, AdventureButton.ChallengeRow, row.Level);
            }

            var face = PixelShapes.Button(_p, done.x, done.y, done.width, done.height, ButtonKind.Blue, Lit(AdventureButton.ChallengeDone), Order);
            _p.Text(G11, "정하기", 90, face.y + 7, Palette.Outline, Order, TextAlign.Center);
            Target(done, AdventureButton.ChallengeDone);
        }

        /// <summary>저장 알림 띠: K 귀퉁이 2단, 테두리 1px 주황, 면 K, 느낌표, 글 3줄까지. 높이를 돌려준다.</summary>
        private int NoticeBand(string text, int y)
        {
            var lines = TextWrap.Lines(G9, text, 150);
            var h = 10 + 12 * lines.Count;
            Rounded(4, y, 172, h, Palette.Outline);
            Rounded(5, y + 1, 170, h - 2, Palette.Orange);
            Rounded(6, y + 2, 168, h - 4, Palette.Outline);
            _p.Rect(10, y + 5, 3, 7, Palette.Orange, Order);
            _p.Rect(10, y + 13, 3, 2, Palette.Orange, Order);
            Para(G9, text, 18, y + 5, Palette.White, 150, 12, 3);
            return h;
        }

        /// <summary>저장 실패 띠. 저장 알림 띠와 같은 모양으로 보이는 화면의 아래쪽에 띄우고, 막지 않아 누를 자리가 없다.</summary>
        private void WarningBand(string text, RectInt visible)
        {
            var h = 10 + 12 * TextWrap.Lines(G9, text, 150).Count;
            _p.OrderOffset = WarningOrderOffset;
            NoticeBand(text, Math.Min(ScreenLayout.Height, visible.yMax) - h - 6);
            _p.OrderOffset = 0;
        }

        /// <summary>저장 실패 띠를 카드 화면과 전투 화면보다 위에 그리려고 순서에 더하는 값.</summary>
        public const int WarningOrderOffset = 1000;

        /// <summary>포기 확인 창. 뒤는 팩 색표 안에서 한 단계 어둡게 그린 뒤다.</summary>
        private void Confirm(string place)
        {
            var text = ConfirmText(place);
            var h = ConfirmHeight(place);
            var box = ConfirmBox;
            PixelShapes.Panel(_p, box.x, box.y, box.width, h, Order);
            _p.Text(G11, "모험을 포기할까요?", 90, box.y + 8, Palette.Gold, Order, TextAlign.Center);
            Para(G9, text, 90, box.y + 26, Palette.White, 140, 13, 4, TextAlign.Center);
            var buttons = ConfirmButtons(place);
            var cancel = buttons[0];
            var face = PixelShapes.Button(_p, cancel.x, cancel.y, cancel.width, cancel.height, ButtonKind.Stone, Lit(AdventureButton.ConfirmCancel), Order);
            _p.Text(G9, "취소", cancel.x + cancel.width / 2, face.y + 7, Palette.White, Order, TextAlign.Center);
            Target(cancel, AdventureButton.ConfirmCancel);
            var giveUp = buttons[1];
            face = PixelShapes.Button(_p, giveUp.x, giveUp.y, giveUp.width, giveUp.height, ButtonKind.Red, Lit(AdventureButton.ConfirmGiveUp), Order);
            _p.Text(G9, "포기하고 시작", giveUp.x + giveUp.width / 2, face.y + 7, Palette.White, Order, TextAlign.Center, Palette.Outline);
            Target(giveUp, AdventureButton.ConfirmGiveUp);
        }
    }
}
