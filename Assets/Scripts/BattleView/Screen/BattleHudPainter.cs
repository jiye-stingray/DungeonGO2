using System;
using System.Collections.Generic;
using System.Linq;
using DungeonGO2.Battle.Playback;
using UnityEngine;

namespace DungeonGO2.Battle.View.Screen
{
    /// <summary>누를 수 있는 자리 하나. 판 고르기 줄은 Index 가 그 줄이다.</summary>
    public readonly struct HudTarget
    {
        public HudTarget(RectInt rect, HudButton button, int index, int? unitId)
        {
            Rect = rect;
            Button = button;
            Index = index;
            UnitId = unitId;
        }

        public RectInt Rect { get; }
        public HudButton Button { get; }
        public int Index { get; }
        /// <summary>적을 탭하는 자리면 그 적.</summary>
        public int? UnitId { get; }
    }

    /// <summary>
    /// 시안 A 의 HUD 를 그린다: 위 막대(라운드, 행동 순서, 배속, 자동), 전장(벽, 바닥, 펫, 유닛 둘레의 HP·쉴드·에너지·상태 칩, 타겟 링),
    /// 아래 판(패시브, 안내, 일반 공격, 스킬 4칸), 에너지 부족 알림, 결과 창, 판 고르기. 유닛 그림과 데미지 숫자는 재생(BattlePlaybackDirector)이 그린다.
    /// 그리는 순서와 픽셀은 시안 폴더의 scripts/mock.py layout_A 를 따른다.
    /// </summary>
    public sealed class BattleHudPainter : IDisposable
    {
        // 정렬 순서. 유닛은 1000 − 발의 세계 y(840~1160), 이펙트 2000, 숫자 3000 이다.
        public const int FloorOrder = -1000;
        public const int RingOrder = -500;
        public const int OverlayOrder = 1500;
        public const int PanelOrder = 4000;
        public const int ToastOrder = 5000;
        public const int ResultOrder = 6000;

        private readonly PixelPainter _p;
        private readonly BattleScreenArt _art;
        private readonly SpriteBoxes _boxes;
        private readonly Material _stone;
        private readonly List<HudTarget> _targets = new List<HudTarget>();
        /// <summary>마지막으로 잰 플레이어 HP 글자와 그 크기. 값이 바뀔 때만 다시 잰다.</summary>
        private string _playerHpText;
        private Vector2Int _playerHpSize;
        /// <summary>이번에 그린 유닛마다 머리 위 줄의 맨 위 가운데. 잠깐 뜨는 글자를 그 위에 둔다.</summary>
        private readonly Dictionary<int, Vector2Int> _headTops = new Dictionary<int, Vector2Int>();

        public BattleHudPainter(Transform canvasRoot, BattleScreenArt art, Material spriteMaterial)
        {
            _art = art ? art : throw new ArgumentNullException(nameof(art));
            _p = new PixelPainter(canvasRoot, spriteMaterial);
            _boxes = new SpriteBoxes(art.spriteBoxes);
            G7 = Load(art.galmuri7);
            G9 = Load(art.galmuri9);
            G11 = Load(art.galmuri11);
            G11B = Load(art.galmuri11Bold);
            G14 = Load(art.galmuri14);
            if (art.stoneShader != null) _stone = new Material(art.stoneShader) { name = "Sprite Stone", hideFlags = HideFlags.DontSave };
        }

        public PixelFont G7 { get; }
        public PixelFont G9 { get; }
        public PixelFont G11 { get; }
        public PixelFont G11B { get; }
        public PixelFont G14 { get; }
        public SpriteBoxes Boxes => _boxes;
        public PixelPainter Painter => _p;
        /// <summary>마지막으로 그린 프레임에서 누를 수 있는 자리. 나중에 그린 것(위에 있는 것)이 뒤에 온다.</summary>
        public IReadOnlyList<HudTarget> Targets => _targets;

        /// <summary>canvas 점을 누르면 무엇이 눌리는가. 위에 그린 것부터 본다.</summary>
        public HudTarget? HitTest(Vector2Int canvas)
        {
            for (var i = _targets.Count - 1; i >= 0; i--)
            {
                if (_targets[i].Rect.Contains(canvas)) return _targets[i];
            }

            return null;
        }

        public void Draw(HudScene s, ScreenFit fit)
        {
            _p.Begin();
            _targets.Clear();
            _headTops.Clear();

            DrawField(fit.VisibleCanvas);
            if (s.Units != null && s.Hud != null) DrawBattle(s);
            DrawTopBar(s);
            DrawRelics(s);
            DrawBottom(s);
            if (s.Toast != null) DrawToast(s.Toast);
            if (s.Result != null || s.Picks != null)
            {
                // 창 뒤의 버튼과 유닛은 어두운 막 아래라 누를 수 없다.
                _targets.Clear();
                if (s.Result != null) DrawResult(s.Result, s.Pressed, fit.VisibleCanvas);
                if (s.Picks != null) DrawPicks(s.Picks, s.PickPressed, fit.VisibleCanvas);
            }
            _p.End();
        }

        public void Dispose()
        {
            _p.Dispose();
            if (_stone != null)
            {
                if (Application.isPlaying) UnityEngine.Object.Destroy(_stone);
                else UnityEngine.Object.DestroyImmediate(_stone);
            }
        }

        // ---------------------------------------------------------------- 전장

        /// <summary>벽 두 줄과 바닥(<see cref="BattleField"/>).</summary>
        private void DrawField(RectInt visible)
        {
            foreach (var tile in BattleField.Tiles(_art, visible)) Tile(tile.Sprite, tile.X, tile.Y, tile.Width);
        }

        private void Tile(Sprite sprite, int x, int y, int width)
        {
            if (sprite == null) return;
            if (width >= 16) _p.Sprite(sprite, x, y, FloorOrder);
            else _p.SpritePart(sprite, new RectInt(0, 0, width, PixelSnap.Height(sprite)), x, y, FloorOrder);
        }

        private void DrawBattle(HudScene s)
        {
            var hud = s.Hud;
            var enemies = s.Units.Where(unit => unit.Side == Side.Enemy).ToArray();
            var showRings = hud.ActionTargets.Count > 1 ? hud.ActionTargets : (IReadOnlyList<int>)(hud.FocusId.HasValue ? new[] { hud.FocusId.Value } : new int[0]);

            foreach (var companion in s.Companions) DrawCompanion(companion);

            foreach (var unit in s.Units)
            {
                if (!s.Feet.TryGetValue(unit.UnitId, out var feet) || !s.UnitBoxes.TryGetValue(unit.UnitId, out var box)) continue;
                if (unit.Side == Side.Enemy) box = box.Flipped;
                var hudUnit = unit.UnitId < hud.Units.Count ? hud.Units[unit.UnitId] : null;
                var statuses = hudUnit?.Statuses.Where(status => _art.StatusIcon(status.IconKey) != null).ToArray() ?? new HudStatus[0];

                if (unit.Side == Side.Ally) DrawPlayer(unit, hudUnit, statuses, box, s);
                else if (unit.IsAlive) DrawEnemy(unit, hudUnit, statuses, feet, box, showRings.Contains(unit.UnitId), s);
            }

            DrawNotices(s);
        }

        /// <summary>
        /// 펫 발밑의 아군 표시: 파란 납작한 타원(가로 12, 세로 3)과 검은 테두리 점. 적의 타겟 고리(노랑)와 색과 모양이 다르다.
        /// 펫 자리도 누를 자리다. 눌러도 타겟이 되지 않지만 빈 전장(건너뛰기)으로 치지 않는다.
        /// </summary>
        private void DrawCompanion(CompanionView companion)
        {
            var mark = ScreenLayout.AllyMarkOf(companion.Feet);
            _p.Rect(mark.x + 2, mark.y, mark.width - 4, 1, Palette.Outline, RingOrder);
            _p.Rect(mark.x, mark.y + 1, mark.width, 1, Palette.Outline, RingOrder);
            _p.Rect(mark.x + 1, mark.y + 1, mark.width - 2, 1, Palette.Blue, RingOrder);
            _p.Rect(mark.x + 2, mark.y + 2, mark.width - 4, 1, Palette.Outline, RingOrder);
            _p.Rect(mark.x + 3, mark.y, mark.width - 6, 1, Palette.Blue, RingOrder);
            _targets.Add(new HudTarget(companion.Tap, HudButton.None, -1, null));
        }

        private void DrawPlayer(UnitSnapshot unit, HudUnit hud, HudStatus[] statuses, SpriteBox box, HudScene s)
        {
            var block = ScreenLayout.PlayerBlockOf(box, hud?.MaxEnergy ?? 0, statuses.Length);
            _headTops[unit.UnitId] = block.Top;
            var hpText = $"{unit.Hp}/{unit.MaxHp}";
            if (hpText != _playerHpText)
            {
                _playerHpText = hpText;
                _playerHpSize = G7.Measure(hpText, outline: true);
            }

            var number = ScreenLayout.PlayerNumberOf(block, _playerHpSize);
            // 플레이어 둘레(긴 HP 숫자까지)와 펫도 누를 자리다. 눌러도 하는 일은 없지만 빈 전장(건너뛰기)으로 치지 않는다.
            var bottom = block.Energy.yMax;
            var right = Math.Max(block.Hp.xMax, number.xMax);
            _targets.Add(new HudTarget(new RectInt(block.Hp.x, block.Top.y, right - block.Hp.x, bottom - block.Top.y), HudButton.None, -1, null));
            if (block.Statuses.HasValue) StatusRow(block.Statuses.Value.x, block.Statuses.Value.y, statuses);
            PixelShapes.HpBar(_p, block.Hp.x, block.Hp.y, block.Hp.width, block.Hp.height, unit.Hp, unit.MaxHp, unit.Shield, OverlayOrder);
            _p.Text(G7, hpText, number.x, number.y, Palette.White, OverlayOrder, TextAlign.Left, Palette.Outline);
            if (hud?.Energy != null && hud.MaxEnergy > 0)
            {
                PixelShapes.Cells(_p, block.Energy.x, block.Energy.y, hud.MaxEnergy, hud.Energy.Value, 9, 6, OverlayOrder);
            }
        }

        private void DrawEnemy(UnitSnapshot unit, HudUnit hud, HudStatus[] statuses, Vector2Int feet, SpriteBox box, bool ring, HudScene s)
        {
            var boss = unit.UnitType == UnitType.Boss;
            if (ring && _art.targetRing != null)
            {
                var w = PixelSnap.Width(_art.targetRing);
                _p.Sprite(_art.targetRing, feet.x - w / 2, feet.y - 4, RingOrder);
            }

            var hpText = boss ? G7.Measure(unit.Hp.ToString(), outline: true).y : 0;
            var maxEnergy = boss && hud?.Energy != null ? hud.MaxEnergy : 0;
            var head = ScreenLayout.EnemyHeadOf(feet, box, boss, unit.Shield > 0, maxEnergy, hpText, statuses.Length);
            _headTops[unit.UnitId] = head.Top;
            PixelShapes.HpBar(_p, head.Hp.x, head.Hp.y, head.Hp.width, head.Hp.height, unit.Hp, unit.MaxHp, unit.Shield, OverlayOrder);
            if (head.Energy.HasValue)
            {
                PixelShapes.Cells(_p, head.Energy.Value.x, head.Energy.Value.y, maxEnergy, hud.Energy.Value, 8, 5, OverlayOrder);
            }

            if (head.Number.HasValue)
            {
                _p.Text(G7, unit.Hp.ToString(), head.Number.Value.x, head.Number.Value.y, Palette.White, OverlayOrder, TextAlign.Center, Palette.Outline);
            }

            if (head.Statuses.HasValue) StatusRow(head.Statuses.Value.x, head.Statuses.Value.y, statuses);

            // 탭 자리: 그림 상자와 머리 위 줄을 덮고, 작은 적도 손가락이 닿게 폭 20·높이 24 이상이다.
            var ink = ScreenLayout.InkRect(feet, box);
            var top = Mathf.Min(ink.y, head.Top.y);
            var left = Mathf.Min(ink.x, head.Hp.x, feet.x - 10);
            var right = Mathf.Max(ink.xMax, head.Hp.xMax, feet.x + 10);
            var rect = new RectInt(left, top, right - left, Mathf.Max(feet.y - top + 2, 24));
            _targets.Add(new HudTarget(rect, HudButton.None, -1, unit.UnitId));
        }

        /// <summary>칩 하나 = 8×8 아이콘 + #222222 5×7 위 3×5 숫자. 스택형은 노란 스택 수, 아니면 흰 남은 턴이다. 칩 폭 12.</summary>
        private void StatusRow(int x, int y, IReadOnlyList<HudStatus> statuses)
        {
            for (var i = 0; i < statuses.Count; i++)
            {
                var status = statuses[i];
                var cx = x + i * ScreenLayout.StatusChipWidth;
                _p.Rect(cx + 7, y + 1, 5, 7, Palette.Outline, OverlayOrder);
                _p.Sprite(_art.StatusIcon(status.IconKey), cx, y, OverlayOrder);
                var number = status.ChipNumber;
                if (!number.HasValue) continue;
                var digits = status.ShowsStacks ? _art.digitsYellow : _art.digits;
                _p.Sprite(digits[Mathf.Clamp(number.Value, 0, 9)], cx + 8, y + 2, OverlayOrder);
            }
        }

        private void DrawNotices(HudScene s)
        {
            foreach (var notice in s.Notices)
            {
                if (!_headTops.TryGetValue(notice.Key, out var top)) continue;
                var height = G9.Measure(notice.Value, outline: true).y;
                _p.Text(G9, notice.Value, top.x, top.y - height - 1, Palette.Mist, ToastOrder - 1, TextAlign.Center, Palette.Outline);
            }
        }

        // ---------------------------------------------------------------- 위 막대

        // ---------------------------------------------------------------- 유물 줄

        /// <summary>유물 칸 하나의 자리: x = 2 + 19·i, y 26, 18×18.</summary>
        public static RectInt RelicCell(int index) => new RectInt(2 + 19 * index, 26, 18, 18);

        /// <summary>유물 칸의 누르는 자리. 칸 사이 1px 은 왼쪽 칸이 맡는다.</summary>
        public static RectInt RelicTap(int index, int count) => new RectInt(2 + 19 * index, 26, index < count - 1 ? 19 : 18, 18);

        /// <summary>유물 설명 창의 윗변.</summary>
        public const int RelicTooltipY = 48;

        /// <summary>위 막대 바로 아래 벽 위의 유물 줄과, 연 칸의 설명 창. 시안 mock_adv.py 의 relic_strip 과 같다.</summary>
        private void DrawRelics(HudScene s)
        {
            var relics = s.Relics;
            if (relics == null) return;
            for (var i = 0; i < relics.Count; i++)
            {
                var cell = RelicCell(i);
                var lit = s.RelicLit.Contains(i);
                _p.Rect(cell.x, cell.y, 18, 18, Palette.Outline, PanelOrder);
                _p.Rect(cell.x + 1, cell.y + 1, 16, 16, lit || i == s.OpenRelic ? Palette.White : Palette.Stone2, PanelOrder);
                _p.Rect(cell.x + 2, cell.y + 2, 14, 14, Palette.Stone1, PanelOrder);
                if (relics[i].Icon != null) _p.Sprite(relics[i].Icon, cell.x + 1, cell.y + 1, PanelOrder);
                if (lit && _art.relicSpark != null)
                {
                    _p.Sprite(_art.relicSpark, cell.x + 14, cell.y - 2, PanelOrder);
                    _p.Sprite(_art.relicSpark, cell.x - 2, cell.y + 14, PanelOrder);
                }

                _targets.Add(new HudTarget(RelicTap(i, relics.Count), HudButton.Relic, i, null));
            }

            if (s.OpenRelic < 0 || s.OpenRelic >= relics.Count) return;
            var open = relics[s.OpenRelic];
            var anchor = RelicCell(s.OpenRelic);
            RelicTooltip.Draw(_p, G9, G7, anchor.x + 9, RelicTooltipY, open.Name, open.Description, open.Origin, ToastOrder);
        }

        private void DrawTopBar(HudScene s)
        {
            var bar = ScreenLayout.TopBar;
            PixelShapes.Panel(_p, bar.x, bar.y, bar.width, bar.height, PanelOrder);
            _p.Text(G7, "라운드", 3, 3, Palette.Stone3, PanelOrder);
            var round = s.Hud?.Round ?? 0;
            _p.Text(G11, round > 0 ? round.ToString() : "-", 14, 11, Palette.White, PanelOrder, TextAlign.Center);

            if (s.Hud != null && s.Units != null)
            {
                var alive = s.Units.ToDictionary(unit => unit.UnitId, unit => unit.IsAlive);
                var turns = s.Hud.UpcomingTurns(id => alive.TryGetValue(id, out var a) && a, ScreenLayout.MaxPortraits);
                for (var i = 0; i < turns.Count; i++)
                {
                    var id = turns[i];
                    if (!s.UnitSprites.TryGetValue(id, out var sprite)) continue;
                    var unit = s.Units[id];
                    Portrait(ScreenLayout.Portrait(i), sprite, unit.Side == Side.Enemy, id == s.Hud.ActorId, s.Hud.Units[id].CannotAct);
                }
            }

            var speed = ScreenLayout.SpeedButton;
            var face = PixelShapes.Button(_p, speed.x, speed.y, speed.width, speed.height, ButtonKind.Stone, s.Pressed == HudButton.Speed, PanelOrder);
            _p.Text(G9, "x" + s.Speed, face.x + face.width / 2, face.y + 3, Palette.White, PanelOrder, TextAlign.Center);
            _targets.Add(new HudTarget(speed, HudButton.Speed, -1, null));

            var auto = ScreenLayout.AutoButton;
            face = PixelShapes.Button(_p, auto.x, auto.y, auto.width, auto.height, s.AutoBattle ? ButtonKind.Gold : ButtonKind.Stone, s.Pressed == HudButton.Auto, PanelOrder);
            _p.Text(G7, "자동", face.x + face.width / 2, face.y + 4, s.AutoBattle ? Palette.Outline : Palette.White, PanelOrder, TextAlign.Center);
            _targets.Add(new HudTarget(auto, HudButton.Auto, -1, null));
        }

        /// <summary>16×16 칸: 바깥 #222222, 안쪽 테두리(지금 차례는 금색), 면, 그림 상자 위쪽 12×11 얼굴(적은 좌우 뒤집음), 맨 아래 진영 줄.</summary>
        private void Portrait(RectInt at, Sprite sprite, bool enemy, bool current, bool stone)
        {
            _p.Rect(at.x, at.y, 16, 16, Palette.Outline, PanelOrder);
            _p.Rect(at.x + 1, at.y + 1, 14, 14, current ? Palette.Gold : Palette.Stone2, PanelOrder);
            _p.Rect(at.x + 2, at.y + 2, 12, 12, Palette.Stone1, PanelOrder);
            var box = _boxes.Of(sprite);
            var cx = (box.Left + box.Right) / 2;
            var face = new RectInt(cx - 6, box.Top, 12, Mathf.Min(11, box.Height - box.Top));
            _p.SpritePart(sprite, face, at.x + 2, at.y + 2, PanelOrder, enemy, stone ? _stone : null);
            _p.Rect(at.x + 2, at.y + 13, 12, 1, enemy ? Palette.Red : Palette.Blue, PanelOrder);
        }

        // ---------------------------------------------------------------- 아래 판

        private void DrawBottom(HudScene s)
        {
            var panel = ScreenLayout.BottomPanel;
            PixelShapes.Panel(_p, panel.x, panel.y, panel.width, panel.height, PanelOrder);

            for (var i = 0; i < s.Passives.Count && i < ScreenLayout.MaxPassives; i++)
            {
                var passive = s.Passives[i];
                var at = ScreenLayout.Passive(i);
                _p.Rect(at.x, at.y, 18, 18, Palette.Outline, PanelOrder);
                _p.Rect(at.x + 1, at.y + 1, 16, 16, passive.Lit ? Palette.White : Palette.Stone2, PanelOrder);
                _p.Rect(at.x + 2, at.y + 2, 14, 14, Palette.Stone1, PanelOrder);
                if (passive.FromPet && passive.PetSprite != null) PixelShapes.PetIcon(_p, _boxes, passive.PetSprite, at, PanelOrder);
                else _p.Sprite(_art.PassiveIcon(passive.SkillId), at.x + 1, at.y + 1, PanelOrder);
                if (passive.RoundsLeft.HasValue)
                {
                    _p.Text(G7, passive.RoundsLeft.Value.ToString(), at.xMax - 1, at.yMax - 8, Palette.White, PanelOrder + 1, TextAlign.Right, Palette.Outline);
                }
            }

            _p.Text(G9, s.Hint ?? "", ScreenLayout.Width / 2, ScreenLayout.HintY, s.AutoBattle ? Palette.Gold : Palette.White, PanelOrder, TextAlign.Center);

            var attack = ScreenLayout.AttackButton;
            var face = PixelShapes.Button(_p, attack.x, attack.y, attack.width, attack.height, ButtonKind.Red, s.Pressed == HudButton.Attack, PanelOrder);
            _p.Sprite(_art.attackIcon, face.x + (face.width - 16) / 2, face.y + 3, PanelOrder);
            var label = _p.TextSprite(G9, "공격", Palette.White, Palette.Outline);
            _p.Sprite(label, face.x + (face.width - PixelSnap.Width(label)) / 2, face.yMax - PixelSnap.Height(label) - 2, PanelOrder);
            _targets.Add(new HudTarget(attack, HudButton.Attack, -1, null));

            for (var i = 0; i < 4; i++)
            {
                var slot = i < s.Slots.Length ? s.Slots[i] : null;
                SkillSlot(i, slot, s.Pressed == HudButton.Skill0 + i);
            }
        }

        private void SkillSlot(int index, SkillSlotView slot, bool pressed)
        {
            var at = ScreenLayout.SkillSlot(index);
            if (slot?.InstanceId == null)
            {
                // 빈 칸: 눌린 돌 버튼 모양으로 비어 있음을 보인다.
                PixelShapes.Button(_p, at.x, at.y, at.width, at.height, ButtonKind.Stone, true, PanelOrder);
                return;
            }

            var ok = slot.Affordable;
            var face = PixelShapes.Button(_p, at.x, at.y, at.width, at.height, ok ? ButtonKind.Blue : ButtonKind.Stone, pressed, PanelOrder);
            _p.Sprite(_art.SkillIcon(slot.SkillId, !ok), face.x + (face.width - 16) / 2, face.y + 3, PanelOrder);

            // 코스트 배지: 오른쪽 아래 11×9.
            var bx = at.x + at.width - 11;
            var by = at.y + at.height - 9;
            _p.Rect(bx, by, 11, 9, Palette.Outline, PanelOrder);
            _p.Rect(bx + 1, by + 1, 9, 7, Palette.Stone1, PanelOrder);
            _p.Sprite(_art.badgeEnergy, bx + 1, by + 1, PanelOrder);
            _p.Text(G7, slot.Cost.ToString(), bx + 6, by + 1, ok ? Palette.Gold : Palette.Red, PanelOrder);

            if (slot.Locked) _p.Sprite(_art.badgeLock, at.x, at.y - 2, PanelOrder);
            if (slot.AllEnemies)
            {
                var all = _p.TextSprite(G7, "전체", Palette.White);
                var w = PixelSnap.Width(all);
                _p.Rect(at.x + at.width - w - 3, at.y - 3, w + 3, 10, Palette.Outline, PanelOrder);
                _p.Sprite(all, at.x + at.width - w - 1, at.y - 2, PanelOrder);
            }

            _targets.Add(new HudTarget(at, HudButton.Skill0 + index, index, null));
        }

        // ---------------------------------------------------------------- 알림, 결과, 판 고르기

        /// <summary>#222222 면에 빨간 윗선 패널, 위는 Galmuri11 흰색, 아래는 Galmuri9 노란색.</summary>
        private void DrawToast(string[] lines)
        {
            var first = _p.TextSprite(G11, lines[0], Palette.White);
            var second = lines.Length > 1 ? _p.TextSprite(G9, lines[1], Palette.Gold) : null;
            var w = Mathf.Max(PixelSnap.Width(first), PixelSnap.Width(second)) + 12;
            var x = ScreenLayout.Width / 2 - w / 2;
            var y = ScreenLayout.ToastY;
            PixelShapes.Panel(_p, x, y, w, ScreenLayout.ToastHeight, ToastOrder, Palette.Outline, Palette.Red);
            _p.Sprite(first, x + (w - PixelSnap.Width(first)) / 2, y + 4, ToastOrder);
            if (second != null) _p.Sprite(second, x + (w - PixelSnap.Width(second)) / 2, y + 18, ToastOrder);
        }

        private void DrawResult(ResultView result, HudButton pressed, RectInt visible)
        {
            _p.Rect(visible.x, visible.y, visible.width, visible.height, Palette.Dim, ResultOrder);
            var win = result.Result == Result.Win;
            var box = ScreenLayout.ResultWindow;
            var x = box.x;
            var y = box.y;
            var center = ScreenLayout.Width / 2;
            PixelShapes.Panel(_p, x, y, box.width, box.height, ResultOrder);
            _p.Text(G14, win ? "승리!" : "패배", center, y + 10, win ? Palette.Gold : Palette.Red, ResultOrder, TextAlign.Center, Palette.Outline);

            if (win)
            {
                _p.Sprite(_art.chest, center - 8, y + 32, ResultOrder);
                _p.Text(G9, $"{result.Round}라운드 만에 이겼다", center, y + 54, Palette.White, ResultOrder, TextAlign.Center);
                _p.Sprite(_art.coin, center - 22, y + 72, ResultOrder);
                _p.Text(G11, "+" + result.Reward, center - 13, y + 71, Palette.Gold, ResultOrder);
            }
            else
            {
                _p.Sprite(_art.defeatedPlayer, center - 8, y + 26, ResultOrder, false, _stone);
                var why = result.Reason == EndReason.RoundLimit ? $"{result.Round}라운드 안에 못 이겼다" : $"{result.Round}라운드에서 쓰러졌다";
                _p.Text(G9, why, center, y + 58, Palette.White, ResultOrder, TextAlign.Center);
                _p.Text(G9, $"남은 적 {result.EnemiesLeft}", center, y + 72, Palette.Stone3, ResultOrder, TextAlign.Center);
            }

            // 이긴 판과 다시 할 수 없는 진 판(런 도중)은 "계속" 하나다.
            if (win || !result.CanRetry)
            {
                ResultButton(x + 30, y + 100, 80, ButtonKind.Blue, "계속", Palette.Outline, null, HudButton.Continue, pressed);
            }
            else
            {
                ResultButton(x + 10, y + 100, 58, ButtonKind.Red, "다시", Palette.White, Palette.Outline, HudButton.Retry, pressed);
                ResultButton(x + 72, y + 100, 58, ButtonKind.Stone, "나가기", Palette.White, null, HudButton.Exit, pressed);
            }
        }

        private void ResultButton(int x, int y, int w, ButtonKind kind, string text, Color32 color, Color32? outline, HudButton button, HudButton pressed)
        {
            var face = PixelShapes.Button(_p, x, y, w, 24, kind, pressed == button, ResultOrder);
            _p.Text(G11, text, face.x + face.width / 2, face.y + 5, color, ResultOrder, TextAlign.Center, outline);
            _targets.Add(new HudTarget(new RectInt(x, y, w, 24), button, -1, null));
        }

        /// <summary>데모용 판 고르기. 판마다 돌 버튼 한 줄이다.</summary>
        private void DrawPicks(IReadOnlyList<PickView> picks, int pressed, RectInt visible)
        {
            _p.Rect(visible.x, visible.y, visible.width, visible.height, Palette.Dim, ResultOrder);
            // 판이 8 개를 넘으면 줄 사이를 1px 로 줄이고 윗줄 자리까지 쓴다. 고르기는 화면 전체를 덮는 창이라 윗줄을 가려도 된다.
            var rowHeight = 27;
            var gap = picks.Count > 8 ? 1 : 2;
            var height = 30 + picks.Count * (rowHeight + gap) + 6;
            var y = Mathf.Max(picks.Count > 8 ? 4 : 28, (ScreenLayout.Height - ScreenLayout.SafeBottom - height) / 2);
            PixelShapes.Panel(_p, 10, y, 160, height, ResultOrder);
            _p.Text(G11, "판 고르기", ScreenLayout.Width / 2, y + 8, Palette.Gold, ResultOrder, TextAlign.Center, Palette.Outline);
            for (var i = 0; i < picks.Count; i++)
            {
                var row = new RectInt(16, y + 28 + i * (rowHeight + gap), 148, rowHeight);
                var face = PixelShapes.Button(_p, row.x, row.y, row.width, row.height, ButtonKind.Stone, pressed == i, ResultOrder);
                var label = _p.Text(G9, picks[i].Label, face.x + 4, face.y + 2, Palette.White, ResultOrder);
                _p.Text(G7, picks[i].Detail, face.x + 4, face.y + 2 + label.y + 1, Palette.Stone4, ResultOrder);
                _targets.Add(new HudTarget(row, HudButton.Pick, i, null));
            }
        }

        private static PixelFont Load(BakedFont font) => font?.metrics != null && font.atlas != null ? new PixelFont(font.metrics, font.atlas) : null;
    }
}
