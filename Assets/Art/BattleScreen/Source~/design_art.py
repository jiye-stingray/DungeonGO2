"""새로 찍은 그림과 공용 그리기 도구. 모든 좌표는 확대 전 원본 픽셀이다."""
from PIL import Image, ImageDraw, ImageFont

REPO = '/Users/jiye/orca/workspaces/DungeonGO2/dungeon-battle-screen-design'
PACK = REPO + '/Assets/Art/External/0x72_DungeonTilesetII'
FRAMES = PACK + '/frames'
STATE = '/Users/jiye/.claude/feature-orchestration/dungeon-battle-screen-design'
FONTS = STATE + '/fonts'

PAL = {
    'K': '222222',
    '1': '483b3a', '2': '775c55', '3': 'aa8d7a', '4': 'd3bfa9', 'W': 'fdf7ed',
    'a': '62232f', 'b': '8f4029', 'c': 'c56025', 'o': 'ee8e2e', 'y': 'facb3e',
    'm': '5f2d56', 'r': '9f294e', 'R': 'da4e38',
    'g': '314152', 'G': '3d734f', 'e': '4ba747', 'l': '97da3f',
    'n': '243f4c', 'B': '417089', 'u': '5698cc', 't': '72d6ce', 'h': '55a894',
    'p': '5956bd', 'v': '1f1833', 'x': 'b6cbcf', 'z': '7b8994',
    's': 'c38d70', 'S': 'fccba3', 'P': 'dc4a7b', 'q': '2a2a3a',
}


def rgb(k):
    h = PAL[k] if k in PAL else k
    return (int(h[0:2], 16), int(h[2:4], 16), int(h[4:6], 16), 255)


# 팔레트 안에서 한 단계 어둡게. 못 누르는 버튼의 아이콘에 쓴다(알파로 흐리게 하지 않는다).
DARKER = {
    'fdf7ed': 'd3bfa9', 'd3bfa9': 'aa8d7a', 'aa8d7a': '775c55', '775c55': '483b3a', '483b3a': '222222',
    'facb3e': 'ee8e2e', 'ee8e2e': 'c56025', 'c56025': '8f4029', '8f4029': '62232f', '62232f': '222222',
    'da4e38': '9f294e', '9f294e': '5f2d56', '5f2d56': '222222',
    '97da3f': '4ba747', '4ba747': '3d734f', '3d734f': '314152', '314152': '222222',
    '72d6ce': '5698cc', '5698cc': '417089', '417089': '243f4c', '243f4c': '222222', '55a894': '417089',
    '5956bd': '1f1833', 'b6cbcf': '7b8994', '7b8994': '414859', 'dc4a7b': '9f294e',
    'fccba3': 'd8a57d', 'c38d70': 'b58057', 'b58057': '8a503e', 'ffad3b': 'ee8e2e',
    '222222': '222222', '2a2a3a': '222222',
}
# 돌 계열로 바꾸기(행동 불가로 회색 처리한 초상화). 밝기 순서를 지킨다.
STONE = ['222222', '483b3a', '775c55', 'aa8d7a', 'd3bfa9', 'fdf7ed']


def hexof(p):
    return '%02x%02x%02x' % p[:3]


def recolor(img, fn):
    out = img.copy()
    px = out.load()
    for y in range(out.height):
        for x in range(out.width):
            p = px[x, y]
            if p[3]:
                px[x, y] = rgb(fn(hexof(p)))
    return out


def darker(img):
    return recolor(img, lambda h: DARKER.get(h, '483b3a'))


def to_stone(img):
    def f(h):
        if h == '222222':
            return h
        r, g, b = int(h[0:2], 16), int(h[2:4], 16), int(h[4:6], 16)
        lum = 0.3 * r + 0.59 * g + 0.11 * b
        return STONE[1 + min(4, int(lum / 52))]
    return recolor(img, f)


def sprite(rows):
    h, w = len(rows), len(rows[0])
    im = Image.new('RGBA', (w, h), (0, 0, 0, 0))
    px = im.load()
    for y, row in enumerate(rows):
        assert len(row) == w, (row, w)
        for x, c in enumerate(row):
            if c != '.':
                px[x, y] = rgb(c)
    return im


_frame_cache = {}


def frame(name):
    if name not in _frame_cache:
        _frame_cache[name] = Image.open(f'{FRAMES}/{name}.png').convert('RGBA')
    return _frame_cache[name]


def flip(img):
    return img.transpose(Image.FLIP_LEFT_RIGHT)


# ---------------------------------------------------------------- 새로 찍은 그림 (16x16 아이콘)
NEW = {}

NEW['icon_attack'] = sprite([
    "................",
    "............KKK.",
    "...........KWtK.",
    "..........KWthK.",
    ".........KWthK..",
    "........KWthK...",
    ".......KWthK....",
    "..KK..KWthK.....",
    "..KyKKWthK......",
    "...KyKthK.......",
    "....KyKK........",
    "...KbKyK........",
    "..KbcKKyK.......",
    ".KbcK..KK.......",
    ".KyK............",
    "..K.............",
])

NEW['icon_skill_smash'] = sprite([
    "................",
    "..KKKKKKKKKKKK..",
    ".KWWWWWWWWWWttK.",
    ".KtttttttttthhK.",
    ".KhhhhhhhhhhhhK.",
    "..KKKKKccKKKKK..",
    "......KcbK......",
    "......KcbK......",
    "......KcbK......",
    "......KcbK......",
    "......KcbK......",
    "......KcbK......",
    "......KcbK......",
    "......KbaK......",
    "......KKKK......",
    "................",
])

NEW['icon_skill_fireball'] = sprite([
    "................",
    ".............KK.",
    "...........KKoK.",
    ".........KKooyK.",
    ".......KKooyyK..",
    ".....KKooyyyK...",
    "....KooyyyWK....",
    "...KoyyWWWWK....",
    "..KoyWWWWWyK....",
    "..KoyWWWWWyK....",
    "..KcoyWWWyoK....",
    "..KccoyyyocK....",
    "...KccooocK.....",
    "....KKccccK.....",
    "......KKKK......",
    "................",
])

NEW['icon_skill_cleave'] = sprite([
    "................",
    ".........KKKK...",
    "......KKKWWWWK..",
    "....KKWWtttKK...",
    "...KWWttKKK.....",
    "..KWtKKK........",
    "..KWK...KKKK....",
    ".KWK..KKWWWWK...",
    ".KWK.KWWtttKK...",
    ".KK.KWttKKK.....",
    "...KWtKK........",
    "...KWK...KKKK...",
    "..KWK..KKWWWWK..",
    "..KWK.KWWtttKK..",
    "..KK.KWttKKK....",
    "......KKK.......",
])

NEW['icon_passive_counter'] = sprite([
    "................",
    "..KKKKKKKKKKKK..",
    "..KWWWWWWWWWoK..",
    "..KWccccccccoK..",
    "..KWcccKKcccoK..",
    "..KWccKWWKccoK..",
    "..KWcKWWWWKcoK..",
    "..KWcKKWWKKcoK..",
    "..KoccKWWKccbK..",
    "...KocKWWKcbK...",
    "...KoccKKccbK...",
    "....KoccccbK....",
    ".....KoccbK.....",
    "......KbbK......",
    ".......KK.......",
    "................",
])

NEW['icon_passive_kill_energy'] = sprite([
    "................",
    "...KKKKK........",
    "..K44444KK......",
    ".K4WWWW443K.....",
    ".K4KK4KK43K.....",
    ".K4KK4KK43K.....",
    ".K444K4443K.KKK.",
    "..K44444KK.KyyK.",
    "..K4K4K4K.KyyK..",
    "...KKKKK.KyyKKK.",
    ".........KyyyyyK",
    "........KKKKyyK.",
    "..........KyyK..",
    ".........KyyK...",
    ".........KyK....",
    ".........KK.....",
])

NEW['icon_passive_low_shield'] = sprite([
    "................",
    "..KKKKKKKKKKKK..",
    "..KWWWWWWWWWtK..",
    "..KWttttttttuK..",
    "..KWttttttttuK..",
    "..KWtttKKtttuK..",
    "..KWttKRRKttuK..",
    "..KWttKRRKttuK..",
    "..KtttKRRKttBK..",
    "...KttKRRKtBK...",
    "...KttuKKtuBK...",
    "....KttttuBK....",
    ".....KttuBK.....",
    "......KBBK......",
    ".......KK.......",
    "................",
])

# 펫. 팩에 펫이 없어 새로 찍었다. 캔버스는 작은 몬스터와 같은 16x16, 발이 바닥에 닿는다.
NEW['pet_owl_idle_f0'] = sprite([
    "................",
    "................",
    "................",
    "...K........K...",
    "...KK......KK...",
    "...KoKKKKKKoK...",
    "...KoooooooocK..",
    "..KoWWoooWWocK..",
    "..KWKWyyyWKWcK..",
    "..KWWWyKyWWWcK..",
    "..KooooyooooocK.",
    "..KcoooooooccK..",
    "..KcoW4W4WocK...",
    "...KcooooocK....",
    "....KKKKKKKK....",
    "................",
])

# 상태이상 아이콘. 8x8. 유닛 머리 위 줄에 쓴다(아래 "기준 문서와 다른 점" 참고).
NEW['status_burn'] = sprite([
    "...K....",
    "..KoK.K.",
    ".KoyoKoK",
    ".KoyyooK",
    "KoyWyyoK",
    "KoyWWyoK",
    "KcoyyocK",
    ".KKKKKK.",
])
NEW['status_poison'] = sprite([
    "...KK...",
    "...KpK..",
    "..KppK..",
    ".KpWppK.",
    ".KWpppK.",
    "KppppvpK",
    ".KppvvK.",
    "..KKKK..",
])
NEW['status_stun'] = sprite([
    "..K.....",
    ".KyK.K..",
    "KyWyKyK.",
    ".KyK.K..",
    "..K..K..",
    "....KyK.",
    "...KyWyK",
    "....KKK.",
])
NEW['status_atk_up'] = sprite([
    "...KK...",
    "..KRRK..",
    ".KRWRRK.",
    "KRRRRRRK",
    "KKKRRKKK",
    "..KRRK..",
    "..KrrK..",
    "..KKKK..",
])
NEW['status_atk_down'] = sprite([
    "..KKKK..",
    "..KuuK..",
    "..KuuK..",
    "KKKuuKKK",
    "KuuuuuuK",
    ".KuWuuK.",
    "..KuBK..",
    "...KK...",
])

# 자물쇠. 스킬 슬롯 왼쪽 위에 겹친다.
NEW['badge_lock'] = sprite([
    "..KKK..",
    ".KK.KK.",
    ".K...K.",
    "KKKKKKK",
    "KyyKyoK",
    "KyyKyoK",
    "KoooocK",
    "KKKKKKK",
])

# 에너지 한 칸 표시(코스트 배지 안). 번개 모양 5x7.
NEW['badge_energy'] = sprite([
    "..KK.",
    ".KyK.",
    "KyyKK",
    "KyyyK",
    "KKyyK",
    ".KyK.",
    ".KK..",
])

# 타겟 마커(발밑 링). 이펙트라 외곽선이 없다.
NEW['fx_target_ring'] = sprite([
    ".....yyyyyyyy.....",
    "...yyoooooooooyy..",
    ".yyo..........oyy.",
    "yyo............oyy",
    ".yyo..........oyy.",
    "...yyoooooooooyy..",
    ".....yyyyyyyy.....",
])

# 쉴드가 깨지는 조각(이펙트 한 프레임).
NEW['fx_shield_break_f1'] = sprite([
    "..t.......t.....",
    "...tt...tt...t..",
    "t...u...u...tt..",
    ".tt.........u...",
    "....u.....u.....",
    "..u..........tt.",
    "tt.....u.....u..",
    "...t.......t....",
])

# 치명타 번쩍임(이펙트 한 프레임). #fdf7ed 한 색.
NEW['fx_crit_flash'] = sprite([
    ".......W.......",
    ".......W.......",
    "..W....W....W..",
    "...W...W...W...",
    "....W.....W....",
    "...............",
    "WWWW.......WWWW",
    "...............",
    "....W.....W....",
    "...W...W...W...",
    "..W....W....W..",
    ".......W.......",
    ".......W.......",
])


# ---------------------------------------------------------------- 글꼴
FONT_FILES = {
    'g14': (FONTS + '/galmuri/extracted/Galmuri14.ttf', 15),
    'g11': (FONTS + '/galmuri/extracted/Galmuri11.ttf', 12),
    'g11b': (FONTS + '/galmuri/extracted/Galmuri11-Bold.ttf', 12),
    'g9': (FONTS + '/galmuri/extracted/Galmuri9.ttf', 10),
    'g7': (FONTS + '/galmuri/extracted/Galmuri7.ttf', 8),
    'neo': (FONTS + '/neodgm/neodgm.ttf', 16),
}
_fonts = {}


def font(key):
    if key not in _fonts:
        p, s = FONT_FILES[key]
        _fonts[key] = ImageFont.truetype(p, s)
    return _fonts[key]


def text_img(s, fkey, color='W', outline=None):
    f = font(fkey)
    l, t, r, b = f.getbbox(s)
    pad = 1 if outline else 0
    w, h = r + 2 * pad, b + 2 * pad
    mask = Image.new('L', (w, h), 0)
    d = ImageDraw.Draw(mask)
    d.fontmode = '1'
    d.text((pad, pad), s, font=f, fill=255)
    im = Image.new('RGBA', (w, h), (0, 0, 0, 0))
    if outline:
        ol = Image.new('RGBA', (w, h), rgb(outline))
        mpx = mask.load()
        om = Image.new('L', (w, h), 0)
        opx = om.load()
        for y in range(h):
            for x in range(w):
                if mpx[x, y]:
                    for dx in (-1, 0, 1):
                        for dy in (-1, 0, 1):
                            if 0 <= x + dx < w and 0 <= y + dy < h:
                                opx[x + dx, y + dy] = 255
        im.paste(ol, (0, 0), om)
    im.paste(Image.new('RGBA', (w, h), rgb(color)), (0, 0), mask)
    # 위쪽 빈 줄을 잘라 글자 윗선을 y 로 맞춘다
    bb = im.getbbox()
    if bb:
        im = im.crop((0, bb[1], w, h))
    return im


def text_w(s, fkey, outline=None):
    return text_img(s, fkey, 'W', outline).width


# ---------------------------------------------------------------- 그리기 도구
class Canvas:
    def __init__(self, w, h, bg='K'):
        self.im = Image.new('RGBA', (w, h), rgb(bg))
        self.d = ImageDraw.Draw(self.im)

    def rect(self, x, y, w, h, c):
        if w > 0 and h > 0:
            self.d.rectangle([x, y, x + w - 1, y + h - 1], fill=rgb(c))

    def px(self, x, y, c):
        self.im.putpixel((x, y), rgb(c))

    def blit(self, img, x, y):
        self.im.alpha_composite(img, (int(x), int(y)))

    def text(self, s, x, y, fkey='g11', color='W', outline=None, align='left'):
        t = text_img(s, fkey, color, outline)
        if align == 'center':
            x -= t.width // 2
        elif align == 'right':
            x -= t.width
        self.blit(t, x, y)
        return t.width

    def panel(self, x, y, w, h, face='1', top='3'):
        """9분할 패널: 바깥 1px #222222, 안쪽 윗변 1px 밝은 돌, 면은 #483b3a, 귀퉁이 1px 깎음."""
        self.rect(x + 1, y, w - 2, h, 'K')
        self.rect(x, y + 1, w, h - 2, 'K')
        self.rect(x + 1, y + 1, w - 2, h - 2, face)
        self.rect(x + 2, y + 1, w - 4, 1, top)

    def button(self, x, y, w, h, kind='red', pressed=False):
        """팩의 바닥 스위치 짜임: 윗면, 아래 2px 옆면, 옆과 아래 1px 외곽선, 윗면 귀퉁이 1px 한 단계 어둡게.
        돌려주는 값은 윗면의 (x, y, w, h)."""
        face, side, corner = {
            'red': ('R', 'm', 'r'),
            'blue': ('u', 'n', 'B'),
            'stone': ('2', '1', '1'),
            'gold': ('y', 'c', 'o'),
        }[kind]
        if pressed:
            y += 2
            h -= 2
            self.rect(x, y, w, h, 'K')
            self.rect(x + 1, y, w - 2, h - 1, face)
            fx, fy, fw, fh = x + 1, y, w - 2, h - 1
        else:
            self.rect(x, y, w, h, 'K')
            self.rect(x + 1, y, w - 2, h - 3, face)
            self.rect(x + 1, y + h - 3, w - 2, 2, side)
            fx, fy, fw, fh = x + 1, y, w - 2, h - 3
        for cx, cy in ((fx, fy), (fx + fw - 1, fy), (fx, fy + fh - 1), (fx + fw - 1, fy + fh - 1)):
            self.px(cx, cy, corner)
        # 윗변에는 외곽선이 없다
        self.rect(x, y, 1, 1, 'K')
        return fx, fy, fw, fh

    def gauge(self, x, y, w, h, frac, fill='R', shade='r', empty='1'):
        """테두리 1px, 빈 칸, 채움은 본색 + 아래 1px 그늘. 채움 길이는 1px 단위로 반올림."""
        self.rect(x, y, w, h, 'K')
        iw, ih = w - 2, h - 2
        self.rect(x + 1, y + 1, iw, ih, empty)
        n = int(round(max(0.0, min(1.0, frac)) * iw))
        if n:
            self.rect(x + 1, y + 1, n, ih, fill)
            if ih >= 2:
                self.rect(x + 1, y + ih, n, 1, shade)
        return n

    def cells(self, x, y, n, filled, cw=7, ch=5, fill='y', shade='o'):
        """에너지 칸 게이지. 칸마다 테두리를 공유한다."""
        w = n * (cw - 1) + 1
        self.rect(x, y, w, ch, 'K')
        for i in range(n):
            cx = x + 1 + i * (cw - 1)
            self.rect(cx, y + 1, cw - 2, ch - 2, fill if i < filled else '1')
            if i < filled and ch - 2 >= 2:
                self.rect(cx, y + ch - 2, cw - 2, 1, shade)
        return w

    def dim(self, alpha=160):
        ov = Image.new('RGBA', self.im.size, (0x22, 0x22, 0x22, alpha))
        self.im.alpha_composite(ov)

    def save(self, path, scale):
        self.im.resize((self.im.width * scale, self.im.height * scale), Image.NEAREST).save(path)


def all_pack_colors():
    cols = set()
    im = Image.open(PACK + '/0x72_DungeonTilesetII_v1.7.png').convert('RGBA')
    for p in im.getdata():
        if p[3]:
            cols.add(hexof(p))
    import glob
    for f in glob.glob(PACK + '/atlas_*.png'):
        for p in Image.open(f).convert('RGBA').getdata():
            if p[3]:
                cols.add(hexof(p))
    return cols

# 3x5 숫자. 상태 아이콘 옆의 남은 턴·스택 수에 쓴다. 글꼴이 아니라 새로 찍은 그림이다.
_DIG = {
    '0': ["###", "#.#", "#.#", "#.#", "###"],
    '1': [".#.", "##.", ".#.", ".#.", "###"],
    '2': ["###", "..#", "###", "#..", "###"],
    '3': ["###", "..#", ".##", "..#", "###"],
    '4': ["#.#", "#.#", "###", "..#", "..#"],
    '5': ["###", "#..", "###", "..#", "###"],
    '6': ["###", "#..", "###", "#.#", "###"],
    '7': ["###", "..#", ".#.", ".#.", ".#."],
    '8': ["###", "#.#", "###", "#.#", "###"],
    '9': ["###", "#.#", "###", "..#", "###"],
}
for _d, _rows in _DIG.items():
    NEW['digit3x5_' + _d] = sprite([r.replace('#', 'W') for r in _rows])


def digit(d, color='W'):
    im = NEW['digit3x5_' + d]
    return recolor(im, lambda h: PAL[color]) if color != 'W' else im
