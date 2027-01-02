using System;
using System.Collections.Generic;
using System.Linq;
using DungeonGO2.Battle;
using DungeonGO2.Battle.View;
using DungeonGO2.Battle.View.Screen;
using UnityEngine;

namespace DungeonGO2.AdventureScreen
{
    /// <summary>
    /// 모험 화면 여덟 가지(시작, 갈림길, 이벤트, 쉼터, 단련 목록, 보물, 유물 고르기, 결과)를 180×320 격자에 찍는다.
    /// 자리와 색은 시안 명세(dungeon-adventure-design/spec.md)와 그림을 만든 코드(mock_adv.py)를 따르고, 함수 이름도 그 코드의 것을 쓴다.
    /// 값은 <see cref="AdventureView"/> 에서만 읽는다. 숫자를 다시 계산하지 않는다.
    /// </summary>
    public sealed partial class AdventurePainter : IDisposable
    {
        public const int Order = 7000;
        private const int HudHeight = 48;
        private static readonly Color32 Window = Palette.Hex(0x2a2a3a);
        private static readonly Color32 CardThickness = Palette.Hex(0x7b8994);

        private enum Face { Card, Relic, Off }

        private readonly PixelPainter _p;
        private readonly AdventureScreenArt _art;
        private readonly BattleScreenArt _b;
        private readonly BattlePlaybackArt _units;
        private readonly Material _dark;
        private readonly Material _stone;
        private readonly List<AdventureTarget> _targets = new List<AdventureTarget>();

        /// <summary>이번 프레임에 누르고 있는 칸과 고른 칸. 그 테두리를 #fdf7ed 로 바꾼다.</summary>
        private AdventureTarget? _down;
        private AdventureTarget? _chosen;

        public AdventurePainter(Transform canvasRoot, AdventureScreenArt art, Material spriteMaterial)
        {
            _art = art ? art : throw new ArgumentNullException(nameof(art));
            if (art.card == null || art.card.battle == null) throw new ArgumentException("adventure screen art needs the card and battle screen art");
            _b = art.card.battle;
            _units = art.card.units;
            _p = new PixelPainter(canvasRoot, spriteMaterial);
            G7 = new PixelFont(_b.galmuri7.metrics, _b.galmuri7.atlas);
            G9 = new PixelFont(_b.galmuri9.metrics, _b.galmuri9.atlas);
            G11 = new PixelFont(_b.galmuri11.metrics, _b.galmuri11.atlas);
            G14 = new PixelFont(_b.galmuri14.metrics, _b.galmuri14.atlas);
            if (art.card.darkerShader != null) _dark = new Material(art.card.darkerShader) { name = "Sprite Darker", hideFlags = HideFlags.DontSave };
            if (_b.stoneShader != null) _stone = new Material(_b.stoneShader) { name = "Sprite Stone", hideFlags = HideFlags.DontSave };
        }

        public PixelFont G7 { get; }
        public PixelFont G9 { get; }
        public PixelFont G11 { get; }
        public PixelFont G14 { get; }
        public PixelPainter Painter => _p;
        /// <summary>마지막으로 그린 프레임에서 누를 수 있는 자리. 나중에 그린 것(위에 있는 것)이 뒤에 온다.</summary>
        public IReadOnlyList<AdventureTarget> Targets => _targets;

        /// <summary>
        /// 마지막으로 그린 프레임에서 벽 윗면 줄(밝은 띠가 있는 16px 줄). 글자가 이 줄에 걸치면 그 밑에 바탕을 깔아야 읽힌다.
        /// </summary>
        public IReadOnlyList<DrawnBox> WallCaps => _wallCaps;

        private readonly List<DrawnBox> _wallCaps = new List<DrawnBox>();
        private readonly List<DrawnBox> _targetBoxes = new List<DrawnBox>();

        /// <summary><see cref="Targets"/> 와 같은 차례의 누를 자리와 그 자리를 정한 때(그 뒤에 그린 것은 그 자리보다 위다). 누를 수 없는 자리(None)는 Text 가 null 이다.</summary>
        public IReadOnlyList<DrawnBox> TargetBoxes => _targetBoxes;

        public AdventureTarget? HitTest(Vector2Int canvas)
        {
            for (var i = _targets.Count - 1; i >= 0; i--)
            {
                if (_targets[i].Rect.Contains(canvas)) return _targets[i];
            }

            return null;
        }

        /// <param name="warning">저장 실패 띠의 글. 없으면 null.</param>
        public void Draw(AdventureUi ui, ScreenFit fit, AdventureTarget? down, float now, string warning = null)
        {
            _p.Begin();
            _targets.Clear();
            _targetBoxes.Clear();
            _wallCaps.Clear();
            _down = down;
            _chosen = ui.Chosen;
            var visible = fit.VisibleCanvas;
            switch (ui.View)
            {
                case StartView start: DrawStart(start, ui, visible); break;
                case CrossroadView cross: DrawCrossroad(cross, ui, visible); break;
                case EventView ev: DrawEvent(ev, ui, visible); break;
                case CampView camp: DrawCamp(camp, ui, visible); break;
                case RelicPickView relic: DrawRelicPick(relic, ui, visible, now); break;
                case AdventureResultView result: DrawResult(result, ui, visible); break;
            }

            _p.Tint = null;
            if (warning != null) WarningBand(warning, visible);
            _p.End();
        }

        /// <summary>저장 실패 띠만 그린다(전투나 카드 화면 위). 누를 자리는 없다.</summary>
        public void DrawWarning(string warning, ScreenFit fit)
        {
            _p.Begin();
            _targets.Clear();
            _targetBoxes.Clear();
            _wallCaps.Clear();
            _down = null;
            _chosen = null;
            if (warning != null) WarningBand(warning, fit.VisibleCanvas);
            _p.End();
        }

        /// <summary>아무것도 그리지 않는다(전투 화면이 보일 때).</summary>
        public void Clear()
        {
            _p.Begin();
            _targets.Clear();
            _targetBoxes.Clear();
            _wallCaps.Clear();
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

        // ---------------------------------------------------------------- 공용 조각

        private Sprite Art(string key) => _art.Get(key);

        /// <summary>누르고 있거나 막 고른 칸인가.</summary>
        private bool Lit(AdventureButton button, int index = -1) =>
            _down.HasValue && _down.Value.Button == button && _down.Value.Index == index
            || _chosen.HasValue && _chosen.Value.Button == button && _chosen.Value.Index == index;

        private void Target(RectInt rect, AdventureButton button, int index = -1)
        {
            _targets.Add(new AdventureTarget(rect, button, index));
            _targetBoxes.Add(new DrawnBox(rect, Order + _p.OrderOffset, _p.Used, button == AdventureButton.None ? null : button.ToString()));
        }

        private void Rounded(int x, int y, int w, int h, Color32 color) => PixelShapes.Rounded(_p, x, y, w, h, color, Order);

        /// <summary>카드 틀: 그림자(+2, +2), 외곽선 1px(눌리면 #fdf7ed), 귀퉁이 2단, 두께 3px, 면, 면 윗변 1px. 엘리트는 안쪽 2px 빨강 테두리.</summary>
        private void CardFace(int x, int y, int w, int h, Face face, bool lit = false, bool elite = false)
        {
            Color32 fill, top, thick;
            switch (face)
            {
                case Face.Relic: fill = Palette.Stone4; top = Palette.White; thick = Palette.Stone2; break;
                case Face.Off: fill = Palette.Stone2; top = Palette.Stone3; thick = Palette.Stone1; break;
                default: fill = Palette.Mist; top = Palette.White; thick = CardThickness; break;
            }

            Rounded(x + 2, y + 2, w, h, Palette.Outline);
            Rounded(x, y, w, h, lit ? Palette.White : Palette.Outline);
            Rounded(x + 1, y + 1, w - 2, h - 2, thick);
            Rounded(x + 1, y + 1, w - 2, h - 5, fill);
            _p.Rect(x + 3, y + 1, w - 6, 1, top, Order);
            if (!elite) return;
            for (var i = 0; i < 2; i++)
            {
                _p.Rect(x + 1 + i, y + 2, 1, h - 7, Palette.Red, Order);
                _p.Rect(x + w - 2 - i, y + 2, 1, h - 7, Palette.Red, Order);
                _p.Rect(x + 2, y + 1 + i, w - 4, 1, Palette.Red, Order);
            }
        }

        /// <summary>그림 칸: K 귀퉁이 2단, 테두리 1px, 안 #2a2a3a, 그림은 가운데.</summary>
        private void WindowBox(int x, int y, Sprite icon, int size, Color32 frame, Material material = null)
        {
            Rounded(x, y, size, size, Palette.Outline);
            _p.Rect(x + 1, y + 1, size - 2, size - 2, frame, Order);
            _p.Rect(x + 2, y + 2, size - 4, size - 4, Window, Order);
            if (icon != null) _p.Sprite(icon, x + (size - PixelSnap.Width(icon)) / 2, y + (size - PixelSnap.Height(icon)) / 2, Order, false, material);
        }

        private static Color32 ToneColor(PieceTone tone) =>
            tone == PieceTone.Gold ? Palette.Gold : tone == PieceTone.Warning ? Palette.Orange : tone == PieceTone.Dim ? Palette.Stone2 : Palette.Stone4;

        /// <summary>칩의 폭: 조각 글자 폭 + 사이 4px + 양옆 3px.</summary>
        public int ChipWidth(IReadOnlyList<ChipPiece> pieces) => pieces.Sum(piece => G7.Measure(piece.Text).x) + 4 * (pieces.Count - 1) + 6;

        /// <summary>어두운 칩: 높이 11, 조각 사이 4px. 칩 폭을 돌려준다.</summary>
        private int Chip(int x, int y, IReadOnlyList<ChipPiece> pieces)
        {
            if (pieces == null || pieces.Count == 0) return 0;
            var w = ChipWidth(pieces);
            Rounded(x, y, w, 11, Palette.Outline);
            var at = x + 3;
            foreach (var piece in pieces)
            {
                _p.Text(G7, piece.Text, at, y + 2, ToneColor(piece.Tone), Order);
                at += G7.Measure(piece.Text).x + 4;
            }

            return w;
        }

        /// <summary>여러 줄 글. 줄 수를 돌려준다.</summary>
        private int Para(PixelFont font, string text, int x, int y, Color32 color, int maxWidth, int lineStep, int maxLines, TextAlign align = TextAlign.Left)
        {
            var lines = TextWrap.Lines(font, text, maxWidth);
            for (var i = 0; i < lines.Count && i < maxLines; i++) _p.Text(font, lines[i], x, y + i * lineStep, color, Order, align);
            return lines.Count;
        }

        // ---------------------------------------------------------------- 바닥

        /// <summary>
        /// 전장 바닥(시안의 field). wallTop 줄에 벽 윗면 한 줄, 그 아래 wallRows 줄은 벽, 나머지는 바닥이다. 보이는 캔버스 전체에 깐다(패널이 덮는 곳 포함).
        /// banners 는 첫 벽 줄에서 깃발을 거는 칸이다. dark 면 팩 색표 안에서 한 단계 어둡게 그린다.
        /// </summary>
        private void Field(RectInt visible, int wallTop, int wallRows, bool dark, params int[] banners)
        {
            var top = wallTop + (int)Math.Floor((visible.yMin - wallTop) / 16.0) * 16;
            var bottom = Math.Max(ScreenLayout.Height, visible.yMax);
            var material = dark ? _dark : null;
            for (var y = top; y < bottom; y += 16)
            {
                var row = (y - wallTop) / 16;
                if (row == 0) _wallCaps.Add(new DrawnBox(new RectInt(0, y, ScreenLayout.Width, 16), Order + _p.OrderOffset, _p.Used, null));
                for (var x = 0; x < ScreenLayout.Width; x += 16)
                {
                    var width = Math.Min(16, ScreenLayout.Width - x);
                    if (row == 0)
                    {
                        Tile(_b.wallMid, x, y, width, material);
                        Tile(_b.wallTopMid, x, y, width, material);
                    }
                    else if (row >= 1 && row <= wallRows)
                    {
                        Tile(row == 1 && banners.Contains(x / 16) ? _b.wallBanner : _b.wallMid, x, y, width, material);
                    }
                    else
                    {
                        Tile(BattleField.FloorAt(_b, x / 16, row), x, y, width, material);
                    }
                }
            }
        }

        private void Tile(Sprite sprite, int x, int y, int width, Material material)
        {
            if (sprite == null) return;
            if (width >= 16) _p.Sprite(sprite, x, y, Order, false, material);
            else _p.SpritePart(sprite, new RectInt(0, 0, width, PixelSnap.Height(sprite)), x, y, Order, false, material);
        }

        // ---------------------------------------------------------------- 런 막대 (0, 0, 180, 48)

        /// <summary>런 막대의 유물 한 칸(16×16)의 자리.</summary>
        public static RectInt BarRelicCell(int index) => new RectInt(3 + 18 * index, 30, 16, 16);

        /// <summary>런 막대 유물의 누르는 자리: 칸 둘레 1px 까지 18×18.</summary>
        public static RectInt BarRelicTap(int index) => new RectInt(2 + 18 * index, 29, 18, 18);

        public const int BarTooltipY = 50;

        private void RunHud(RunBarView run, AdventureUi ui)
        {
            PixelShapes.Panel(_p, 0, 0, ScreenLayout.Width, HudHeight, Order);
            _p.Text(G9, $"스테이지 {run.Stage}", 4, 4, Palette.White, Order);
            for (var i = 0; i < run.RoomCount; i++)
            {
                string kind;
                if (i < run.Room - 1) kind = "done";
                else if (i == run.Room - 1) kind = "now";
                else if (i == run.RoomCount - 1) kind = run.BossStage ? "boss" : "elite";
                else kind = "todo";
                _p.Sprite(Art("pip_" + kind), 58 + 9 * i, 5, Order);
            }

            _p.Text(G9, $"방 {run.Room}/{run.RoomCount}", 106, 4, Palette.Stone4, Order);
            var coins = run.Coins.ToString();
            _p.Sprite(Art("coin_anim_f0"), 176 - G9.Measure(coins).x - 9, 5, Order);
            _p.Text(G9, coins, 176, 4, Palette.Gold, Order, TextAlign.Right);
            _p.Sprite(Art("ui_heart_full"), 4, 17, Order);
            var challenge = run.Challenge > 0;
            PixelShapes.Gauge(_p, 20, 19, challenge ? 76 : 104, 8, run.MaxHp > 0 ? (double)run.Hp / run.MaxHp : 0, Palette.Red, Palette.DarkRed, Order);
            _p.Text(G7, $"{run.Hp}/{run.MaxHp}", challenge ? 100 : 128, 19, Palette.White, Order);
            if (challenge) _p.Text(G7, $"도전 {run.Challenge}", 176, 19, Palette.Gold, Order, TextAlign.Right);

            var relics = run.Relics;
            if (relics.Count == 0) _p.Text(G7, "유물 없음", 4, 33, Palette.Stone3, Order);
            var open = ui.Tooltip == TooltipSource.BarRelic ? ui.TooltipIndex : -1;
            for (var i = 0; i < relics.Count; i++)
            {
                var cell = BarRelicCell(i);
                if (i == open)
                {
                    _p.Rect(cell.x - 1, cell.y - 1, 18, 18, Palette.White, Order);
                    _p.Rect(cell.x, cell.y, 16, 16, Palette.Stone1, Order);
                }

                if (relics[i].Icon != null) _p.Sprite(relics[i].Icon, cell.x, cell.y, Order);
                Target(BarRelicTap(i), AdventureButton.BarRelic, i);
            }
        }

        /// <summary>런 막대에서 연 유물의 설명 창. 다른 것보다 위에 그린다.</summary>
        private void BarTooltip(RunBarView run, AdventureUi ui)
        {
            if (ui.Tooltip != TooltipSource.BarRelic || ui.TooltipIndex < 0 || ui.TooltipIndex >= run.Relics.Count) return;
            var relic = run.Relics[ui.TooltipIndex];
            var cell = BarRelicCell(ui.TooltipIndex);
            RelicTooltip.Draw(_p, G9, G7, cell.x + 8, BarTooltipY, relic.Name, relic.Description, relic.Origin, Order);
        }

        // ---------------------------------------------------------------- 그림

        /// <summary>몬스터의 대기 첫 프레임. 전투 화면과 같은 그림(몬스터 id 로 찾는다).</summary>
        private Sprite Monster(string monsterId)
        {
            if (_units == null) return null;
            var idle = _units.For(monsterId, Side.Enemy).idle;
            return idle.Length > 0 ? idle[0] : null;
        }

        /// <summary>코인 셋을 16×16 칸 안 (1, 8), (9, 8), (5, 3) 에 쌓는다. 시안의 coin_pile.</summary>
        private void CoinPile(int x, int y, Material material)
        {
            var coin = Art("coin_anim_f0");
            foreach (var (ox, oy) in new[] { (1, 8), (9, 8), (5, 3) }) _p.Sprite(coin, x + ox, y + oy, Order, false, material);
        }
    }
}
