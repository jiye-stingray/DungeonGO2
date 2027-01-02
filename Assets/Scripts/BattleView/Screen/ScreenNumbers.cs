using System;
using System.Collections.Generic;
using DungeonGO2.Battle.Playback;
using UnityEngine;

namespace DungeonGO2.Battle.View.Screen
{
    /// <summary>
    /// 전투 화면의 데미지 숫자. 명세의 "데미지 숫자" 표대로 Galmuri 로 찍는다.
    /// 일반 흰색, 치명타 크게 노랑(1px 겹쳐 굵게)과 번쩍임, MISS 회색, 쉴드가 막은 양 파랑, 화상 틱 주황, 독 틱 보라(밝은 외곽선), 회복 초록.
    /// 숫자는 유닛 머리 위에 쌓은 줄 맨 위에서 14px(치명타 20px) 위에 뜬다.
    /// </summary>
    public sealed class ScreenNumbers : IPlaybackNumbers
    {
        private readonly BattleHudPainter _hud;
        private readonly BattleScreenArt _art;
        private readonly Func<int, Vector2Int> _headTop;
        private readonly Func<PlaybackCue, string> _tickStatus;

        /// <param name="headTop">unitId → 머리 위 줄의 맨 위 가운데(캔버스).</param>
        /// <param name="tickStatus">지속 피해의 피격이면 그 상태 정의 id, 아니면 null.</param>
        public ScreenNumbers(BattleHudPainter hud, BattleScreenArt art, Func<int, Vector2Int> headTop, Func<PlaybackCue, string> tickStatus)
        {
            _hud = hud ?? throw new ArgumentNullException(nameof(hud));
            _art = art;
            _headTop = headTop ?? throw new ArgumentNullException(nameof(headTop));
            _tickStatus = tickStatus ?? (_ => null);
        }

        public IEnumerable<FloatingSprites> Spawn(Transform stage, PlaybackCue cue, UnitView view, SpriteLayer layer)
        {
            var spawned = new List<FloatingSprites>();
            if (!cue.UnitId.HasValue) return spawned;
            var top = _headTop(cue.UnitId.Value);

            switch (cue.Kind)
            {
                case CueKind.Hit:
                    var tick = _tickStatus(cue);
                    if (cue.HpDamage > 0 || cue.ShieldAbsorbed == 0)
                    {
                        if (cue.IsCrit && tick == null)
                        {
                            var crit = _hud.Painter.TextSprite(_hud.G14, cue.HpDamage.ToString(), Palette.Gold, Palette.Outline, bold: true);
                            var at = new Vector2Int(top.x - PixelSnap.Width(crit) / 2, top.y - 20);
                            spawned.Add(Place(stage, "Crit", crit, at, layer));
                            if (_art.critFlash != null)
                            {
                                spawned.Add(Place(stage, "Crit Flash", _art.critFlash, new Vector2Int(at.x - PixelSnap.Width(_art.critFlash) + 2, at.y - 4), layer));
                            }

                            top.y = at.y;
                        }
                        else
                        {
                            var number = Number(cue.HpDamage.ToString(), tick);
                            var at = new Vector2Int(top.x - PixelSnap.Width(number) / 2, top.y - 14);
                            spawned.Add(Place(stage, "Damage", number, at, layer));
                            top.y = at.y;
                        }
                    }

                    if (cue.ShieldAbsorbed > 0)
                    {
                        var absorbed = _hud.Painter.TextSprite(_hud.G9, "-" + cue.ShieldAbsorbed, Palette.Blue, Palette.Outline);
                        var y = cue.HpDamage > 0 ? top.y - PixelSnap.Height(absorbed) : top.y - 14;
                        spawned.Add(Place(stage, "Absorbed", absorbed, new Vector2Int(top.x - PixelSnap.Width(absorbed) / 2, y), layer));
                    }

                    break;
                case CueKind.Miss:
                    var miss = _hud.Painter.TextSprite(_hud.G11B, "MISS", Palette.Mist, Palette.Outline);
                    spawned.Add(Place(stage, "Miss", miss, new Vector2Int(top.x - PixelSnap.Width(miss) / 2, top.y - 14), layer));
                    break;
                case CueKind.Heal:
                    if (cue.Applied <= 0) break;
                    var heal = _hud.Painter.TextSprite(_hud.G11B, "+" + cue.Applied, Palette.Lime, Palette.Outline);
                    spawned.Add(Place(stage, "Heal", heal, new Vector2Int(top.x - PixelSnap.Width(heal) / 2, top.y - 14), layer));
                    break;
                case CueKind.ShieldGain:
                    if (cue.Applied == 0) break;
                    var shield = _hud.Painter.TextSprite(_hud.G9, "+" + cue.Applied, Palette.Teal, Palette.Outline);
                    spawned.Add(Place(stage, "Shield", shield, new Vector2Int(top.x - PixelSnap.Width(shield) / 2, top.y - 14), layer));
                    break;
            }

            return spawned;
        }

        private Sprite Number(string text, string tickStatus)
        {
            switch (tickStatus)
            {
                case "status_burn": return _hud.Painter.TextSprite(_hud.G9, text, Palette.Orange, Palette.Outline);
                case "status_poison": return _hud.Painter.TextSprite(_hud.G9, text, Palette.Purple, Palette.White);
                case null: return _hud.Painter.TextSprite(_hud.G11B, text, Palette.White, Palette.Outline);
                default: return _hud.Painter.TextSprite(_hud.G9, text, Palette.White, Palette.Outline);
            }
        }

        /// <summary>그림의 왼쪽 위가 캔버스 at 에 오게 띄운다. 떠 있는 그림의 기준점은 아래 가운데다.</summary>
        private static FloatingSprites Place(Transform stage, string name, Sprite sprite, Vector2Int topLeft, SpriteLayer layer)
        {
            var w = PixelSnap.Width(sprite);
            var h = PixelSnap.Height(sprite);
            // Word 는 폭이 w 인 그림 하나를 기준점에서 −(w/2) 만큼 왼쪽에 놓는다.
            var anchor = ScreenLayout.ToWorldPx(new Vector2Int(topLeft.x + w / 2, topLeft.y + h));
            return FloatingSprites.Word(stage, name, new[] { sprite }, anchor, layer);
        }
    }
}
