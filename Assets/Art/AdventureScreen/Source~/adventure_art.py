"""모험 화면에 새로 찍은 그림. 모든 좌표는 확대 전 원본 픽셀이다.

저장소 루트에서:  python3 -I "Assets/Art/AdventureScreen/Source~/adventure_art.py"  → Assets/Art/AdventureScreen/Sprites/

공용 도구(색표, 외곽선)는 전투 화면 그림 스크립트(design_art.py)를 읽기만 해서 쓴다.
그림마다 어느 팩 조각에서 모양과 색을 가져왔는지 SOURCE 에 적는다.
"""
import os
import sys

from PIL import Image

HERE = os.path.dirname(os.path.abspath(__file__))
REPO = os.path.abspath(os.path.join(HERE, '..', '..', '..', '..'))
sys.path.insert(0, REPO + '/Assets/Art/BattleScreen/Source~')
import design_art as A  # noqa: E402

BATTLE_SPRITES = REPO + '/Assets/Art/BattleScreen/Sprites'
CARD_SPRITES = REPO + '/Assets/Art/CardScreen/Sprites'
sprite, frame, PAL = A.sprite, A.frame, A.PAL


def repo_sprite(name):
    for d in (BATTLE_SPRITES, CARD_SPRITES):
        p = f'{d}/{name}.png'
        if os.path.exists(p):
            return Image.open(p).convert('RGBA')
    raise FileNotFoundError(name)


def outlined(rows):
    """속 색만 적은 격자에 #222222 1px 외곽선을 4방향으로 두른다(대각선 귀퉁이는 채우지 않는다)."""
    h, w = len(rows), len(rows[0])
    for r in rows:
        assert len(r) == w, (r, len(r), w)
    out = [list(r) for r in rows]
    for y in range(h):
        for x in range(w):
            if rows[y][x] != '.':
                if x in (0, w - 1) or y in (0, h - 1):
                    raise ValueError('가장자리 1px 은 비워 둔다')
                continue
            for dx, dy in ((1, 0), (-1, 0), (0, 1), (0, -1)):
                nx, ny = x + dx, y + dy
                if 0 <= nx < w and 0 <= ny < h and rows[ny][nx] not in '.K':
                    out[y][x] = 'K'
                    break
    return sprite([''.join(r) for r in out])


NEW = {}
SOURCE = {}

# ---------------------------------------------------------------- 유물 6개 (16x16)
NEW['icon_relic_ember_jar'] = outlined([
    "................",
    "........o.......",
    ".......oyo......",
    "......oyWyo.....",
    ".....3RoyoR3....",
    ".....2222221....",
    "......22211.....",
    "....3222221111..",
    "...32222221111..",
    "...2o22222o11...",
    "...222o222o111..",
    "....222221111...",
    ".....1111111....",
    "................",
    "................",
    "................",
])
SOURCE['icon_relic_ember_jar'] = '몸통 모양은 flask_big_red 의 둥근 병, 색은 벽·바닥의 돌(#aa8d7a #775c55 #483b3a), 불씨는 icon_skill_fireball 의 불꽃 색(#da4e38 #ee8e2e #facb3e #fdf7ed)'

NEW['icon_relic_warm_heart'] = outlined([
    "................",
    "................",
    "...RRR...RRR....",
    "..RoRRR.RRRRR...",
    "..RoRRRRRRRyRR..",
    "..RRRRRRRRyyRr..",
    "..RRRRRRRyyRRr..",
    "...RRRRRyyyyr...",
    "....RRRRRyyr....",
    ".....RRRRyr.....",
    "......RRyr......",
    ".......Rr.......",
    "................",
    "................",
    "................",
    "................",
])
SOURCE['icon_relic_warm_heart'] = '모양과 색은 ui_heart_full(#da4e38), 그늘 #9f294e, 번개는 badge_energy 의 금색. 하트 원본의 흰 테두리 대신 아이콘 규칙의 #222222 외곽선'

NEW['icon_relic_hourglass'] = outlined([
    "................",
    "................",
    "...bbbbbbbbbb...",
    "....cWWWWWWc....",
    "....cWyyyyWc....",
    ".....cWyyWc.....",
    "......cWyc......",
    ".......yc.......",
    "......cWyc......",
    ".....cWWyWc.....",
    "....cWWyyyWc....",
    "....cWyyyyyc....",
    "...bbbbbbbbbb...",
    "................",
    "................",
    "................",
])
SOURCE['icon_relic_hourglass'] = '틀은 crate 의 나무(#8f4029 #c56025), 유리는 #fdf7ed, 모래는 coin_anim 의 금색 #facb3e'

NEW['icon_relic_thorn_armor'] = outlined([
    "................",
    "................",
    "...W........W...",
    "...uuu....uuu...",
    "..uxxuuuuuuxxu..",
    ".WuuuuuxxuuuuuW.",
    "..uuuuuxxuuuuB..",
    "...BuuuxxuuuB...",
    "..WBuuuxxuuuBW..",
    "...BuuuuuuuuB...",
    "....BuuuuuuB....",
    "...WBBuuuuBBW...",
    ".....BBBBBB.....",
    "................",
    "................",
    "................",
])
SOURCE['icon_relic_thorn_armor'] = '가슴판 색은 knight_m 의 갑옷(#5698cc #417089 #b6cbcf), 가시는 floor_spikes_anim 의 #fdf7ed 끝'

NEW['icon_relic_red_fang'] = outlined([
    "................",
    "................",
    "......4WWW......",
    ".....4WWWWW.....",
    ".....4WWWWW.....",
    ".....34WWWW.....",
    "......34WWW.....",
    "......34WW......",
    "......34WW......",
    ".......3RR......",
    ".......rRR......",
    ".......rR.......",
    "........R.......",
    "................",
    "................",
    "................",
])
SOURCE['icon_relic_red_fang'] = '뼈 색은 skull 소품(#fdf7ed #d3bfa9 #aa8d7a), 피는 ui_heart_full 의 #da4e38 과 #9f294e'

NEW['icon_relic_glass_sword'] = outlined([
    "................",
    "............Wt..",
    "...........Wtx..",
    "..........Wtx...",
    ".........Wtx....",
    "........Wtx.....",
    ".......Wtx......",
    "......Wtx.......",
    "...3.Wtx........",
    "....3tx.........",
    ".....b3.........",
    "....b..3........",
    "...b............",
    "..yy............",
    "..yy............",
    "................",
])
SOURCE['icon_relic_glass_sword'] = '칼 모양은 weapon_knight_sword 를 45도로 다시 찍음, 날은 #72d6ce #b6cbcf #fdf7ed 유리색, 손잡이는 weapon_golden_sword 의 금·나무'

# ---------------------------------------------------------------- 문 안 그림 (16x16)
NEW['icon_node_event'] = outlined([
    "................",
    "................",
    ".....yyyyy......",
    "....yyooyyy.....",
    "....yo...yyo....",
    ".........yyo....",
    "........yyo.....",
    ".......yyo......",
    ".......yyo......",
    "........o.......",
    "................",
    ".......yy.......",
    ".......yyo......",
    "........o.......",
    "................",
    "................",
])
SOURCE['icon_node_event'] = '새로 찍은 물음표. 색은 coin_anim 의 금(#facb3e)과 그늘 #ee8e2e'

NEW['icon_node_rest'] = outlined([
    "................",
    "........y.......",
    ".......yo.......",
    "......yoR.y.....",
    "......oRRoy.....",
    ".....yoRRRo.....",
    ".....oRyyRo.....",
    ".....RyWWyR.....",
    "......yWWy......",
    "..bb..yyyy..bb..",
    "...cbb....bbc...",
    ".....ccbbcc.....",
    "...bbc....cbb...",
    "..bc........cb..",
    "................",
    "................",
])
SOURCE['icon_node_rest'] = '새로 찍은 모닥불. 장작은 crate 의 나무(#8f4029 #c56025), 불은 icon_skill_fireball 과 wall_fountain 용암 색(#da4e38 #ee8e2e #facb3e #fdf7ed)'

# ---------------------------------------------------------------- 진행 점 (7x7). 지난 방, 지금 방, 남은 방, 엘리트, 보스
_PIP = {
    'done':    [".KKKKK.", "KyyyyyK", "KyyyyyK", "KyyyyoK", "KyyyooK", "KoooooK", ".KKKKK."],
    'now':     [".KKKKK.", "KWWWWWK", "KW...WK".replace('.', 'K'), "KWKKKWK", "KWKKKWK", "KWWWWWK", ".KKKKK."],
    'todo':    [".KKKKK.", "K11111K", "K11111K", "K11111K", "K11111K", "K11111K", ".KKKKK."],
    'elite':   [".KKKKK.", "KRRRRRK", "KRWRWRK", "KRRRRRK", "KRWWWRK", "KrrrrrK", ".KKKKK."],
    'boss':    [".KKKKK.", "KmmmmmK", "KmWmWmK", "KmmmmmK", "KmWWWmK", "KmmmmmK", ".KKKKK."],
}
for _k, _rows in _PIP.items():
    NEW['pip_' + _k] = sprite(_rows)
    SOURCE['pip_' + _k] = '새로 찍은 진행 점. 칩 짜임은 카드 화면 badge_grade_* 와 같다(외곽선 귀퉁이를 비움)'

# ---------------------------------------------------------------- 코인 숫자 옆 작은 코인은 팩 coin_anim_f0 그대로
PACK_USED = {
    'doors_leaf_closed': '갈림길 문짝 (1안)',
    'doors_frame_top': '문틀 윗변 (1안)',
    'wall_mid': '벽', 'wall_top_mid': '벽 윗면', 'wall_banner_red': '벽 깃발',
    'floor_1': '바닥',
    'chest_full_open_anim_f0': '보물 닫힘', 'chest_full_open_anim_f2': '보물 열림',
    'chest_mimic_open_anim_f0': '수상한 상자 이벤트',
    'coin_anim_f0': '코인', 'ui_heart_full': 'HP',
    'swampy_anim_f0': '슬라임 (전투 화면과 같은 그림)', 'goblin_idle_anim_f0': '고블린',
    'skelet_idle_anim_f0': '해골', 'masked_orc_idle_anim_f0': '가면 오크',
    'orc_warrior_idle_anim_f0': '오크 전사(엘리트)', 'big_zombie_idle_anim_f0': '슬라임 킹(보스, 전투 화면과 같은 그림)',
    'wall_fountain_top_1': '샘·제단 윗부분', 'wall_fountain_mid_red_anim_f0': '피의 제단',
    'wall_fountain_basin_red_anim_f0': '피의 제단 받침',
    'knight_m_idle_anim_f0': '플레이어',
}


def export(out_dir):
    os.makedirs(out_dir, exist_ok=True)
    for k, im in NEW.items():
        im.save(f'{out_dir}/{k}.png')


if __name__ == '__main__':
    export(os.path.join(REPO, 'Assets/Art/AdventureScreen/Sprites'))
