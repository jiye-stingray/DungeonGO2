using System;
using System.Collections.Generic;
using System.Linq;
using DungeonGO2.Battle;
using DungeonGO2.Battle.View;
using DungeonGO2.Battle.View.Screen;
using DungeonGO2.Run;
using UnityEngine;

namespace DungeonGO2.CardScreen
{
    /// <summary>카드 화면에서 누를 수 있는 것. Card 의 Index 는 3택 자리, Slot 의 Index 는 스킬 칸이다. Restart 는 런 결과 창의 버튼이다.</summary>
    public enum CardButton { None, Card, Skip, Slot, Cancel, Replace, Restart }

    public readonly struct CardTarget
    {
        public CardTarget(RectInt rect, CardButton button, int index)
        {
            Rect = rect;
            Button = button;
            Index = index;
        }

        public RectInt Rect { get; }
        public CardButton Button { get; }
        public int Index { get; }
    }

    /// <summary>
    /// 카드 화면을 180×320 격자에 찍는다: 위 막대, 어두운 전장, 카드 셋(또는 교체 화면), 아래 판.
    /// 자리와 색은 시안의 명세(spec.md)와 그림을 만든 코드(mock_final.py)를 따른다. 전투 화면보다 위(정렬 순서 7000)에 그려 전투 화면을 모두 덮는다.
    /// </summary>
    public sealed class CardScreenPainter : IDisposable
    {
        public const int Order = 7000;
        private const int CardX = 10;
        private const int CardTop = 33;
        private const int CardStep = 62;
        private const int CardWidth = 160;
        private const int CardHeight = 50;
        private const int ReplaceCardY = 30;
        private const int RowY = 102;
        private const int RowStep = 29;
        private static readonly Color32 Window = Palette.Hex(0x2a2a3a);
        private static readonly Color32[] Face = { Palette.Mist, Palette.Blue, Palette.Gold };
        private static readonly Color32[] FaceTop = { Palette.White, Palette.Teal, Palette.White };
        private static readonly Color32[] Thickness = { Palette.Hex(0x7b8994), Palette.Steel, Palette.Rust };

        private readonly PixelPainter _p;
        private readonly CardScreenArt _art;
        private readonly BattleScreenArt _b;
        private readonly Material _dark;
        private readonly Material _stone;
        private readonly SpriteBoxes _boxes;
        private readonly List<CardTarget> _targets = new List<CardTarget>();
        private readonly List<DrawnBox> _targetBoxes = new List<DrawnBox>();

        public CardScreenPainter(Transform canvasRoot, CardScreenArt art, Material spriteMaterial)
        {
            _art = art ? art : throw new ArgumentNullException(nameof(art));
            _b = art.battle ? art.battle : throw new ArgumentException("card screen art needs the battle screen art");
            _p = new PixelPainter(canvasRoot, spriteMaterial);
            G7 = new PixelFont(_b.galmuri7.metrics, _b.galmuri7.atlas);
            G9 = new PixelFont(_b.galmuri9.metrics, _b.galmuri9.atlas);
            G11 = new PixelFont(_b.galmuri11.metrics, _b.galmuri11.atlas);
            G14 = new PixelFont(_b.galmuri14.metrics, _b.galmuri14.atlas);
            if (art.darkerShader != null) _dark = new Material(art.darkerShader) { name = "Sprite Darker", hideFlags = HideFlags.DontSave };
            _boxes = new SpriteBoxes(_b.spriteBoxes);
            if (_b.stoneShader != null) _stone = new Material(_b.stoneShader) { name = "Sprite Stone", hideFlags = HideFlags.DontSave };
        }

        /// <summary>전투 화면이 그 펫을 세우는 그림의 첫 대기 프레임. 유닛 그림이 없으면 null 이라 칸에는 패시브 아이콘을 그린다.</summary>
        private Sprite PetSprite(DungeonGO2.Hero.PetDef pet)
        {
            if (_art.units == null) return null;
            var idle = _art.units.For(pet.SpriteKey ?? pet.Id, Side.Ally).idle;
            return idle.Length > 0 ? idle[0] : null;
        }

        public PixelFont G7 { get; }
        public PixelFont G9 { get; }
        public PixelFont G11 { get; }
        public PixelFont G14 { get; }
        public PixelPainter Painter => _p;
        public IReadOnlyList<CardTarget> Targets => _targets;

        /// <summary><see cref="Targets"/> 와 같은 차례의 누를 자리와 그 자리를 정한 때(그 뒤에 그린 것은 그 자리보다 위다).</summary>
        public IReadOnlyList<DrawnBox> TargetBoxes => _targetBoxes;

        private void AddTarget(CardTarget target)
        {
            _targets.Add(target);
            _targetBoxes.Add(new DrawnBox(target.Rect, Order + _p.OrderOffset, _p.Used, target.Button.ToString()));
        }

        /// <summary>3택의 index 번째 카드 자리(제자리).</summary>
        public static RectInt CardRect(int index) => new RectInt(CardX, CardTop + CardStep * index, CardWidth, CardHeight);

        /// <summary>교체 화면의 칸 줄.</summary>
        public static RectInt RowRect(int slot) => new RectInt(CardX, RowY + RowStep * slot, CardWidth, 26);

        public static readonly RectInt SkipButton = new RectInt(134, 3, 43, 18);
        public static readonly RectInt CancelButton = new RectInt(4, 258, 60, 40);
        public static readonly RectInt ReplaceButton = new RectInt(68, 258, 108, 40);

        public CardTarget? HitTest(Vector2Int canvas)
        {
            for (var i = _targets.Count - 1; i >= 0; i--)
            {
                if (_targets[i].Rect.Contains(canvas)) return _targets[i];
            }

            return null;
        }

        public void Draw(CardFlow flow, ScreenFit fit, CardButton pressed)
        {
            _p.Begin();
            _targets.Clear();
            _targetBoxes.Clear();
            DrawField(fit.VisibleCanvas);
            DrawTopBar(flow, pressed);
            var replacing = flow.Stage == CardStage.Replace || flow.ReplacedSlot.HasValue;
            if (replacing) DrawReplace(flow, pressed);
            else
            {
                DrawCards(flow);
                DrawBottom(flow);
            }

            _p.End();
        }

        /// <summary>끝난 런의 결과 창. 전투 결과 창과 같은 모양에 얻은 카드 목록을 더한다.</summary>
        public void DrawRunResult(RunResultView result, ScreenFit fit, bool pressed)
        {
            _p.Begin();
            _targets.Clear();
            _targetBoxes.Clear();
            var visible = fit.VisibleCanvas;
            DrawField(visible);
            _p.Rect(visible.x, visible.y, visible.width, visible.height, Palette.Dim, Order);
            var box = RunResultView.Window(result.Cards.Count);
            var center = ScreenLayout.Width / 2;
            PixelShapes.Panel(_p, box.x, box.y, box.width, box.height, Order);
            _p.Text(G14, result.Won ? "런 승리!" : "런 패배", center, box.y + 10, result.Won ? Palette.Gold : Palette.Red, Order, TextAlign.Center, Palette.Outline);
            _p.Text(G9, result.Summary, center, box.y + 32, Palette.White, Order, TextAlign.Center);
            _p.Text(G9, "얻은 카드", box.x + 8, box.y + 48, Palette.Stone3, Order);
            for (var i = 0; i < result.Cards.Count; i++)
            {
                var line = result.Cards[i];
                var y = box.y + RunResultView.ListTop + i * RunResultView.LineStep;
                _p.Rect(box.x + 8, y, 12, 12, Palette.Outline, Order);
                if (line.Icon != null) _p.Sprite(line.Icon, box.x + 8 + (12 - PixelSnap.Width(line.Icon)) / 2, y + (12 - PixelSnap.Height(line.Icon)) / 2, Order);
                _p.Text(G9, line.Text, box.x + 24, y + 1, line.Skipped ? Palette.Stone3 : Palette.White, Order);
            }

            if (result.Cards.Count == 0) _p.Text(G9, "없음", box.x + 24, box.y + RunResultView.ListTop + 1, Palette.Stone3, Order);
            var button = RunResultView.Button(result.Cards.Count);
            var face = PixelShapes.Button(_p, button.x, button.y, button.width, button.height, ButtonKind.Blue, pressed, Order);
            _p.Text(G11, "처음부터", face.x + face.width / 2, face.y + 5, Palette.Outline, Order, TextAlign.Center);
            AddTarget(new CardTarget(button, CardButton.Restart, -1));
            _p.End();
        }

        /// <summary>아무것도 그리지 않는다(전투 화면이 보일 때).</summary>
        public void Clear()
        {
            _p.Begin();
            _targets.Clear();
            _targetBoxes.Clear();
            _p.End();
        }

        public void Dispose()
        {
            _p.Dispose();
            Destroy(_dark);
            Destroy(_stone);
        }

        private static void Destroy(UnityEngine.Object o)
        {
            if (o == null) return;
            if (Application.isPlaying) UnityEngine.Object.Destroy(o);
            else UnityEngine.Object.DestroyImmediate(o);
        }

        // ---------------------------------------------------------------- 전장

        /// <summary>전투 화면과 같은 벽·바닥(<see cref="BattleField"/>)을 한 단계 어둡게.</summary>
        private void DrawField(RectInt visible)
        {
            foreach (var tile in BattleField.Tiles(_b, visible)) Tile(tile.Sprite, tile.X, tile.Y, tile.Width);
        }

        private void Tile(Sprite sprite, int x, int y, int width)
        {
            if (sprite == null) return;
            if (width >= 16) _p.Sprite(sprite, x, y, Order, false, _dark);
            else _p.SpritePart(sprite, new RectInt(0, 0, width, PixelSnap.Height(sprite)), x, y, Order, false, _dark);
        }

        // ---------------------------------------------------------------- 위 막대

        private void DrawTopBar(CardFlow flow, CardButton pressed)
        {
            PixelShapes.Panel(_p, 0, 0, ScreenLayout.Width, 24, Order);
            TopBarPlace(_p, G7, flow.PlaceLabel, flow.PlaceValue, Order);
            _p.Text(G9, flow.Title, TopBarTitleX, TopBarTitleY, Palette.Gold, Order);
            if (flow.Stage != CardStage.Offer) return;

            var armed = flow.SkipArmed;
            var at = SkipButton;
            var face = PixelShapes.Button(_p, at.x, at.y, at.width, at.height, armed ? ButtonKind.Red : ButtonKind.Stone, pressed == CardButton.Skip, Order);
            var label = _p.TextSprite(G7, armed ? "한 번 더" : "건너뛰기", Palette.White, armed ? Palette.Outline : (Color32?)null);
            _p.Sprite(label, face.x + (face.width - PixelSnap.Width(label)) / 2, face.y + 4 - (armed ? 1 : 0), Order);
            AddTarget(new CardTarget(at, CardButton.Skip, -1));
        }

        /// <summary>위 막대 아랫줄 제목의 왼쪽 위. 윗줄은 <see cref="TopBarPlace"/> 의 자리다.</summary>
        public const int TopBarTitleX = 4;
        public const int TopBarTitleY = 13;

        /// <summary>
        /// 위 막대 윗줄: 작은 글자(회색)와 그 옆의 값(흰색). 패널 윗변의 밝은 줄과 1px 떨어지고, 아랫줄의 제목, 오른쪽의 건너뛰기와도 떨어져 있다.
        /// </summary>
        public static void TopBarPlace(PixelPainter p, PixelFont g7, string label, string value, int order)
        {
            var w = p.Text(g7, label ?? "", TopBarTitleX, 3, Palette.Stone3, order).x;
            p.Text(g7, value ?? "", TopBarTitleX + w + 4, 3, Palette.White, order);
        }

        // ---------------------------------------------------------------- 카드

        private void DrawCards(CardFlow flow)
        {
            var picked = flow.Stage == CardStage.Picked ? flow.Picked : null;
            for (var i = 0; i < flow.Cards.Count; i++)
            {
                var drop = flow.CardDrop(i);
                if (!drop.HasValue) continue;
                var rect = CardRect(i);
                var dim = picked.HasValue && picked.Value != i;
                DrawCard(flow.Cards[i], rect.x, rect.y + drop.Value, dim, picked == i, flow.SparkPhase);
                if (flow.Stage == CardStage.Offer) AddTarget(new CardTarget(rect, CardButton.Card, i));
            }
        }

        private void DrawCard(CardFace card, int x, int y, bool dim, bool selected, int sparkPhase)
        {
            var grade = (int)card.Card.Grade;
            var evolve = card.Evolves;
            var mat = dim ? _dark : null;
            Color32 C(Color32 color) => Darker.If(dim, color);

            if (evolve) Rounded(x - 1, y - 1, CardWidth + 2, CardHeight + 2, C(Palette.White));
            Rounded(x + 2, y + 2, CardWidth, CardHeight, C(Palette.Outline));
            if (evolve) Rounded(x - 1, y - 1, CardWidth + 2, CardHeight + 2, C(Palette.White));
            Rounded(x, y, CardWidth, CardHeight, C(Palette.Outline));
            Rounded(x + 1, y + 1, CardWidth - 2, CardHeight - 2, C(Thickness[grade]));
            Rounded(x + 1, y + 1, CardWidth - 2, CardHeight - 5, C(Face[grade]));
            _p.Rect(x + 3, y + 1, CardWidth - 6, 1, C(FaceTop[grade]), Order);

            var wx = x + 5;
            var wy = y + 5;
            Rounded(wx, wy, 26, 26, C(Palette.Outline));
            _p.Rect(wx + 1, wy + 1, 24, 24, C(evolve ? Palette.White : Palette.Stone3), Order);
            _p.Rect(wx + 2, wy + 2, 22, 22, C(Window), Order);
            var icon = _art.CardIcon(card.Card, evolve);
            if (icon != null) _p.Sprite(icon, wx + (26 - PixelSnap.Width(icon)) / 2, wy + (26 - PixelSnap.Height(icon)) / 2, Order, false, mat);
            if (card.IsActive) CostBadge(wx + 17, wy + 19, card.Card.Skill.Cost, dim);

            GradePips(wx + 13, y + 35, card.Card.Grade, dim);
            _p.Text(G11, card.Name, x + 37, y + 6, C(Palette.Outline), Order);
            _p.Text(G9, card.Line, x + 37, y + 21, C(Palette.Outline), Order);
            if (card.Chip.Count > 0) DarkChip(x + 36, y + 33, card.Chip, dim);

            if (evolve)
            {
                Ribbon(x + CardWidth - 44, y - 6, "진화!", C(Palette.Outline), C(Palette.Gold));
                Sparks(x - 1, y - 1, CardWidth + 2, CardHeight - 2, sparkPhase, mat);
            }

            if (selected) Ribbon(x + CardWidth - 44, y - 6, card.PickedRibbon, Palette.White, Palette.Outline);
        }

        /// <summary>귀퉁이를 2단 계단으로 깎은 네모(시안의 rounded).</summary>
        private void Rounded(int x, int y, int w, int h, Color32 color) => PixelShapes.Rounded(_p, x, y, w, h, color, Order);

        /// <summary>전투 화면의 코스트 배지: 11×9, #222222 테두리, #483b3a 면, 에너지 배지, 금색 숫자.</summary>
        private void CostBadge(int x, int y, int cost, bool dim)
        {
            _p.Rect(x, y, 11, 9, Darker.If(dim, Palette.Outline), Order);
            _p.Rect(x + 1, y + 1, 9, 7, Darker.If(dim, Palette.Stone1), Order);
            _p.Sprite(_b.badgeEnergy, x + 1, y + 1, Order, false, dim ? _dark : null);
            _p.Text(G7, cost.ToString(), x + 6, y + 1, Darker.If(dim, Palette.Gold), Order);
        }

        /// <summary>등급 점: 어두운 칩 위에 7×7 점을 7px 간격으로 1·2·3개. 면 색과 점 색이 같아도 보인다.</summary>
        private void GradePips(int centerX, int y, AugmentGrade grade, bool dim)
        {
            var count = (int)grade + 1;
            var x = centerX - (count * 7 - 1) / 2;
            Rounded(x - 2, y - 1, count * 7 + 3, 9, Darker.If(dim, Palette.Outline));
            for (var i = 0; i < count; i++) _p.Sprite(_art.GradeBadge(grade), x + i * 7, y, Order, false, dim ? _dark : null);
        }

        /// <summary>레벨 칩: #222222 칩 위에 조각 사이 4px 로 글자를 놓는다.</summary>
        private void DarkChip(int x, int y, IReadOnlyList<ChipPart> parts, bool dim)
        {
            var sprites = parts.Select(part => _p.TextSprite(G7, part.Text, Darker.If(dim, ToneColor(part.Tone)))).ToList();
            var w = sprites.Sum(PixelSnap.Width) + 4 * (sprites.Count - 1) + 6;
            Rounded(x, y, w, 11, Darker.If(dim, Palette.Outline));
            var at = x + 3;
            foreach (var sprite in sprites)
            {
                _p.Sprite(sprite, at, y + 2, Order);
                at += PixelSnap.Width(sprite) + 4;
            }
        }

        public static Color32 ToneColor(ChipTone tone) => tone == ChipTone.Number ? Palette.Gold : tone == ChipTone.Warning ? Palette.Orange : Palette.Stone4;

        /// <summary>카드 오른쪽 위의 띠("진화!", "획득!"): 높이 12, 폭 글자+6.</summary>
        private void Ribbon(int x, int y, string text, Color32 face, Color32 textColor)
        {
            var label = _p.TextSprite(G9, text, textColor);
            var w = PixelSnap.Width(label) + 6;
            Rounded(x, y, w, 12, Palette.Outline);
            _p.Rect(x + 1, y + 1, w - 2, 10, face, Order);
            _p.Sprite(label, x + 3, y + 2, Order);
        }

        /// <summary>진화 반짝임: 네 귀퉁이에서 왼쪽 위·오른쪽 아래와 나머지가 번갈아 f0·f1.</summary>
        private void Sparks(int x, int y, int w, int h, int phase, Material mat)
        {
            var f = _art.evolveSparks[phase];
            var g = _art.evolveSparks[1 - phase];
            _p.Sprite(f, x - 2, y - 2, Order, false, mat);
            _p.Sprite(g, x + w - 3, y - 2, Order, false, mat);
            _p.Sprite(g, x - 2, y + h - 3, Order, false, mat);
            _p.Sprite(f, x + w - 3, y + h - 3, Order, false, mat);
        }

        // ---------------------------------------------------------------- 아래 판

        private void DrawBottom(CardFlow flow)
        {
            var panel = ScreenLayout.BottomPanel;
            PixelShapes.Panel(_p, panel.x, panel.y, panel.width, panel.height, Order);
            var shown = flow.Shown;
            var pickedCard = flow.Picked.HasValue ? flow.Cards[flow.Picked.Value] : null;
            var lit = flow.SlotLit;

            for (var i = 0; i < shown.Passives.Count && i < ScreenLayout.MaxPassives; i++)
            {
                var cell = shown.Passives[i];
                var at = ScreenLayout.Passive(i);
                var light = lit && pickedCard != null && cell.Card?.AugmentId == pickedCard.Card.Id;
                _p.Rect(at.x, at.y, 18, 18, Palette.Outline, Order);
                _p.Rect(at.x + 1, at.y + 1, 16, 16, light ? Palette.White : Palette.Stone2, Order);
                _p.Rect(at.x + 2, at.y + 2, 14, 14, Palette.Stone1, Order);
                var pet = cell.Pet == null ? null : PetSprite(cell.Pet);
                if (pet != null)
                {
                    PixelShapes.PetIcon(_p, _boxes, pet, at, Order);
                    continue;
                }

                var icon = _b.PassiveIcon(cell.Skill.Id);
                _p.Sprite(icon, at.x + 1 + (16 - PixelSnap.Width(icon)) / 2, at.y + 1 + (16 - PixelSnap.Height(icon)) / 2, Order);
            }

            if (flow.SkipArmed) _p.Text(G9, "한 번 더 누르면 카드 없이 넘어간다", ScreenLayout.Width / 2, ScreenLayout.HintY, Palette.Orange, Order, TextAlign.Center);

            var attack = ScreenLayout.AttackButton;
            var face = PixelShapes.Button(_p, attack.x, attack.y, attack.width, attack.height, ButtonKind.Stone, false, Order);
            _p.Sprite(_b.attackIcon, face.x + (face.width - 16) / 2, face.y + 3, Order, false, _dark);
            var label = _p.TextSprite(G9, "공격", Palette.Stone4, Palette.Outline);
            _p.Sprite(label, face.x + (face.width - PixelSnap.Width(label)) / 2, face.yMax - PixelSnap.Height(label) - 2, Order);

            var litSlot = lit && pickedCard != null && pickedCard.IsActive ? flow.After.Slots.Select((slot, i) => (slot, i)).FirstOrDefault(entry => entry.slot.Card?.AugmentId == pickedCard.Card.Id).i : -1;
            for (var i = 0; i < shown.Slots.Count; i++) SkillSlot(i, shown.Slots[i], i == litSlot);

            var flash = flow.FlashProgress;
            if (flash.HasValue && pickedCard != null)
            {
                var slot = flow.After.Slots.Select((entry, i) => (entry, i)).First(entry => entry.entry.Card?.AugmentId == pickedCard.Card.Id).i;
                var from = new Vector2Int(CardX + 5 + 13, CardRect(flow.Picked.Value).y + 5 + 13);
                var to = new Vector2Int(ScreenLayout.SkillSlot(slot).x + ScreenLayout.SkillSize.x / 2, ScreenLayout.SkillY - 1);
                if (flash.Value < 1f)
                {
                    var at = Vector2Int.RoundToInt(Vector2.Lerp(from, to, flash.Value));
                    var frame = _art.pickFlash[(int)(flash.Value * 4) % 2];
                    _p.Sprite(frame, at.x - 3, at.y - 3, Order);
                }
                else if (lit)
                {
                    // 칸에 닿은 뒤 흰 테두리가 켜진 동안 픽셀이 줄어드는 두 프레임.
                    _p.Sprite(_art.pickFlash[flow.SlotLitFraction < 0.5f ? 2 : 3], to.x - 3, to.y - 3, Order);
                }
            }
        }

        private void SkillSlot(int index, SlotView slot, bool lit, Material iconMaterial = null)
        {
            var at = ScreenLayout.SkillSlot(index);
            if (slot.IsEmpty)
            {
                _p.Rect(at.x, at.y, at.width, at.height, Palette.Outline, Order);
                _p.Rect(at.x + 1, at.y + 1, at.width - 2, at.height - 2, Palette.Stone1, Order);
                _p.Text(G7, "빈칸", at.x + at.width / 2, at.y + 14, Palette.Stone3, Order, TextAlign.Center);
                return;
            }

            var face = PixelShapes.Button(_p, at.x, at.y, at.width, at.height, ButtonKind.Blue, false, Order);
            if (lit)
            {
                _p.Rect(at.x, at.y, at.width, 1, Palette.White, Order);
                _p.Rect(at.x, at.yMax - 1, at.width, 1, Palette.White, Order);
                _p.Rect(at.x, at.y, 1, at.height, Palette.White, Order);
                _p.Rect(at.xMax - 1, at.y, 1, at.height, Palette.White, Order);
            }

            _p.Sprite(_b.SkillIcon(slot.Skill.Id, false), face.x + (face.width - 16) / 2, face.y + 3, Order, false, iconMaterial);
            if (slot.Locked)
            {
                _p.Sprite(_b.badgeLock, at.x, at.y - 2, Order);
                CostBadge(at.xMax - 11, at.yMax - 9, slot.Skill.Cost, false);
                return;
            }

            var label = _p.TextSprite(G7, LevelLabel(slot), slot.Evolved ? Palette.Gold : Palette.White);
            var w = PixelSnap.Width(label);
            _p.Rect(at.xMax - w - 3, at.yMax - 10, w + 3, 10, Palette.Outline, Order);
            _p.Sprite(label, at.xMax - w - 1, at.yMax - 9, Order);
        }

        private static string LevelLabel(SlotView slot) => slot.Evolved ? "진화" : "Lv" + slot.Card.Level;

        // ---------------------------------------------------------------- 교체 화면

        private void DrawReplace(CardFlow flow, CardButton pressed)
        {
            var card = flow.Cards[flow.Picked.Value];
            DrawCard(card, CardX, ReplaceCardY, false, false, flow.SparkPhase);
            var hint = _p.TextSprite(G9, "이 스킬과 바꾼다", Palette.Gold);
            var hintX = (ScreenLayout.Width - (DownArrowWidth + 5 + PixelSnap.Width(hint))) / 2;
            DownArrow(hintX, 88 + 1, Palette.Gold);
            _p.Sprite(hint, hintX + DownArrowWidth + 5, 88, Order);

            var done = flow.ReplacedSlot.HasValue;
            var slots = done && !flow.StoneFrame ? flow.After.Slots : flow.Before.Slots;
            for (var i = 0; i < slots.Count; i++)
            {
                var stone = done && flow.StoneFrame && i == flow.ReplacedSlot;
                DrawRow(i, slots[i], !done && flow.ChosenSlot == i, stone);
                if (!done) AddTarget(new CardTarget(RowRect(i), CardButton.Slot, i));
            }

            var panel = ScreenLayout.BottomPanel;
            PixelShapes.Panel(_p, panel.x, panel.y, panel.width, panel.height, Order);
            _p.Text(G7, "잠긴 칸은 캐릭터·무기 스킬이라 못 바꾼다", ScreenLayout.Width / 2, 226, Palette.Stone3, Order, TextAlign.Center);
            _p.Text(G7, "버린 스킬은 레벨까지 사라진다", ScreenLayout.Width / 2, 240, Palette.Orange, Order, TextAlign.Center);

            var cancel = CancelButton;
            var face = PixelShapes.Button(_p, cancel.x, cancel.y, cancel.width, cancel.height, ButtonKind.Stone, pressed == CardButton.Cancel, Order);
            _p.Text(G11, "취소", face.x + face.width / 2, face.y + 12, Palette.White, Order, TextAlign.Center);

            var chosen = done ? flow.ReplacedSlot : flow.ChosenSlot;
            var replace = ReplaceButton;
            face = PixelShapes.Button(_p, replace.x, replace.y, replace.width, replace.height, chosen.HasValue ? ButtonKind.Red : ButtonKind.Stone,
                pressed == CardButton.Replace && chosen.HasValue, Order);
            if (chosen.HasValue) _p.Text(G9, ReplaceLabel(G9, flow.Before.Slots[chosen.Value].Skill.Name), face.x + face.width / 2, face.y + 13, Palette.White, Order, TextAlign.Center, Palette.Outline);
            else _p.Text(G9, "버릴 칸을 고르세요", face.x + face.width / 2, face.y + 13, Palette.Stone4, Order, TextAlign.Center);
            if (done) return;
            AddTarget(new CardTarget(cancel, CardButton.Cancel, -1));
            AddTarget(new CardTarget(replace, CardButton.Replace, -1));
        }

        /// <summary>교체 버튼 안에 글자가 들어가는 폭(버튼 108 에서 양옆 4px).</summary>
        public const int ReplaceLabelWidth = 100;

        /// <summary>교체 버튼의 글자. "이름 버리고 교체" 가 버튼에 안 들어가면 이름을 빼고 "버리고 교체" 만 쓴다(버릴 칸은 빨강과 "버림" 으로 보인다).</summary>
        public static string ReplaceLabel(PixelFont g9, string skillName)
        {
            var full = skillName + " 버리고 교체";
            return g9.Measure(full, outline: true).x <= ReplaceLabelWidth ? full : "버리고 교체";
        }

        private const int DownArrowWidth = 5;

        /// <summary>아래 화살표(5×7): 1px 줄기 4칸 아래 5·3·1px 머리. 글꼴에 '↓' 가 없어 픽셀로 그린다.</summary>
        private void DownArrow(int x, int y, Color32 color)
        {
            _p.Rect(x + 2, y, 1, 4, color, Order);
            _p.Rect(x, y + 4, 5, 1, color, Order);
            _p.Rect(x + 1, y + 5, 3, 1, color, Order);
            _p.Rect(x + 2, y + 6, 1, 1, color, Order);
        }

        private void DrawRow(int index, SlotView slot, bool chosen, bool stone)
        {
            var r = RowRect(index);
            var locked = slot.Locked;
            Rounded(r.x, r.y, r.width, r.height, Palette.Outline);
            Rounded(r.x + 1, r.y + 1, r.width - 2, r.height - 2, chosen ? Palette.Red : locked ? Palette.Stone1 : Palette.Stone3);
            var inner = chosen ? 2 : 1;
            _p.Rect(r.x + 1 + inner, r.y + 1 + inner, r.width - 2 - 2 * inner, r.height - 2 - 2 * inner, locked ? Palette.Stone1 : Palette.Stone2, Order);

            Rounded(r.x + 3, r.y + 2, 22, 22, Palette.Outline);
            _p.Rect(r.x + 4, r.y + 3, 20, 20, Window, Order);
            if (slot.IsEmpty) return;
            var icon = _b.SkillIcon(slot.Skill.Id, false);
            _p.Sprite(icon, r.x + 3 + (22 - PixelSnap.Width(icon)) / 2, r.y + 2 + (22 - PixelSnap.Height(icon)) / 2, Order, false, locked || stone ? _stone : null);
            _p.Text(G9, slot.Skill.Name, r.x + 30, r.y + 4, locked ? Palette.Stone3 : Palette.White, Order);
            var sub = locked ? (slot.Source == SkillSource.Weapon ? "무기" : "캐릭터") + " 스킬 · 바꿀 수 없음" : LevelLabel(slot) + " · 능동";
            _p.Text(G7, sub, r.x + 30, r.y + 15, locked ? Palette.Stone3 : Palette.Stone4, Order);
            if (locked)
            {
                Rounded(r.xMax - 18, r.y + 6, 13, 14, Palette.Outline);
                _p.Rect(r.xMax - 17, r.y + 7, 11, 12, Palette.Stone2, Order);
                _p.Sprite(_b.badgeLock, r.xMax - 15, r.y + 9, Order);
            }
            else
            {
                CostBadge(r.xMax - 16, r.y + 8, slot.Skill.Cost, false);
            }

            if (chosen)
            {
                var label = _p.TextSprite(G9, "버림", Palette.White, Palette.Outline);
                _p.Rect(r.xMax - 50, r.y + 6, PixelSnap.Width(label) + 6, 14, Palette.Red, Order);
                _p.Sprite(label, r.xMax - 47, r.y + 8, Order);
            }
        }
    }
}
