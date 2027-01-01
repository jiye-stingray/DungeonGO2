"""전투 화면이 쓰는 글자판(글리프 아틀라스), 어두운 아이콘, 그림 상자 표를 만든다.

저장소 루트에서:  python3 -I "Assets/Art/BattleScreen/Source~/make_battle_screen_art.py"

- 글꼴: Assets/Art/Fonts/Galmuri~/ 의 TTF(SIL OFL 1.1)를 설계 크기에서 안티앨리어싱 없이(fontmode '1') 찍는다.
  시안(mock.py 의 text_img)과 같은 방법이라 글자 한 픽셀이 그림 한 픽셀이다.
  결과: Assets/Art/Fonts/Galmuri/<키>.png (글자는 #fdf7ed, 나머지 투명) 와 <키>.json (글자마다 자리와 너비).
- 어두운 아이콘: 에너지가 모자란 스킬 칸의 아이콘. 팔레트 안에서 한 단계 어둡게 바꾼다(design_art.darker).
- 그림 상자: 팩 프레임과 새 그림의 불투명 픽셀 상자. HP 줄을 그림 상자 윗변에 맞출 때 쓴다.
"""
import glob
import json
import os
import sys

from PIL import Image, ImageDraw, ImageFont

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.abspath(os.path.join(HERE, '..', '..', '..', '..'))
sys.path.insert(0, HERE)
import design_art  # noqa: E402  시안의 그리기 도구(색, 어둡게)

FRAMES = os.path.join(ROOT, 'Assets/Art/External/0x72_DungeonTilesetII/frames')
SPRITES = os.path.join(ROOT, 'Assets/Art/BattleScreen/Sprites')
FONT_SRC = os.path.join(ROOT, 'Assets/Art/Fonts/Galmuri~')
FONT_OUT = os.path.join(ROOT, 'Assets/Art/Fonts/Galmuri')
BOXES = os.path.join(ROOT, 'Assets/Art/BattleScreen/sprite-boxes.json')
design_art.FRAMES = FRAMES

# 키, 파일, 설계 크기(px). 시안의 FONT_FILES 와 같다.
FONTS = [
    ('g7', 'Galmuri7.ttf', 8),
    ('g9', 'Galmuri9.ttf', 10),
    ('g11', 'Galmuri11.ttf', 12),
    ('g11b', 'Galmuri11-Bold.ttf', 12),
    ('g14', 'Galmuri14.ttf', 15),
]

# 에너지가 모자랄 때 어둡게 보일 아이콘. (원본 폴더, 이름)
DARK_ICONS = [
    (SPRITES, 'icon_skill_smash'),
    (SPRITES, 'icon_skill_fireball'),
    (SPRITES, 'icon_skill_cleave'),
    (FRAMES, 'flask_big_red'),
    (FRAMES, 'flask_big_yellow'),
    (FRAMES, 'flask_big_green'),
    (FRAMES, 'flask_big_blue'),
    (FRAMES, 'skull'),
    (FRAMES, 'bomb_f0'),
]

GLYPH_COLOR = (0xfd, 0xf7, 0xed, 255)
EXTRA = '·×→♥★!?%+-/:()[]'


def charset():
    """ASCII, 자주 쓰는 기호, KS X 1001 한글 2,350자."""
    chars = [chr(c) for c in range(0x20, 0x7f)] + list(EXTRA)
    for lead in range(0xB0, 0xC9):
        for trail in range(0xA1, 0xFF):
            try:
                chars.append(bytes([lead, trail]).decode('cp949'))
            except UnicodeDecodeError:
                pass
    seen = []
    for c in chars:
        if c not in seen:
            seen.append(c)
    return seen


def glyph_mask(font, c):
    """글자 하나를 원점 (0,0)에서 찍은 1비트 마스크와 그 잉크 상자."""
    l, t, r, b = font.getbbox(c)
    w, h = max(1, r), max(1, b)
    mask = Image.new('L', (w, h), 0)
    d = ImageDraw.Draw(mask)
    d.fontmode = '1'
    d.text((0, 0), c, font=font, fill=255)
    return mask, mask.getbbox()


def bake_font(key, filename, size):
    font = ImageFont.truetype(os.path.join(FONT_SRC, filename), size)
    notdef, notdef_box = glyph_mask(font, '\ue000')
    notdef_bytes = notdef.crop(notdef_box).tobytes() if notdef_box else b''

    glyphs = []
    for c in charset():
        mask, box = glyph_mask(font, c)
        if c != ' ' and box and mask.crop(box).tobytes() == notdef_bytes:
            continue  # 글꼴에 없는 글자
        adv = font.getlength(c)
        assert adv == int(adv), (key, c, adv)
        glyphs.append((c, mask, box, int(adv)))

    # 줄마다 채워 넣는다. 글자 사이는 1px 띄운다.
    width = 1024
    x, y, row_h = 0, 0, 0
    placed = []
    for c, mask, box, adv in glyphs:
        if box is None:
            placed.append((c, None, 0, 0, 0, 0, 0, 0, adv))
            continue
        w, h = box[2] - box[0], box[3] - box[1]
        if x + w > width:
            x, y, row_h = 0, y + row_h + 1, 0
        placed.append((c, mask.crop(box), x, y, w, h, box[0], box[1], adv))
        x += w + 1
        row_h = max(row_h, h)
    height = 1
    while height < y + row_h:
        height *= 2

    atlas = Image.new('RGBA', (width, height), (0, 0, 0, 0))
    color = Image.new('RGBA', (width, height), GLYPH_COLOR)
    data = []
    for c, img, gx, gy, w, h, ox, oy, adv in placed:
        if img is not None:
            atlas.paste(color.crop((0, 0, w, h)), (gx, gy), img)
        # 유니티 텍스처는 아래가 y 0 이라 y 는 위에서부터 잰 값 그대로 두고 읽을 때 뒤집는다.
        data += [ord(c), gx, gy, w, h, ox, oy, adv]
    atlas.save(os.path.join(FONT_OUT, key + '.png'))
    ascent, descent = font.getmetrics()
    with open(os.path.join(FONT_OUT, key + '.json'), 'w', encoding='utf-8') as f:
        json.dump({'name': key, 'size': size, 'ascent': ascent, 'descent': descent,
                   'atlasWidth': width, 'atlasHeight': height, 'glyphs': data}, f, separators=(',', ':'))
        f.write('\n')
    verify(font, key, {c: (img, ox, oy, adv) for c, img, gx, gy, w, h, ox, oy, adv in placed})
    print(f'{key}: {len(placed)} glyphs, atlas {width}x{height}')


def verify(font, key, table):
    """글자를 하나씩 이어 붙인 것이 글꼴이 한 번에 찍은 줄과 같은지 본다. 유니티는 이어 붙여 그린다."""
    samples = ['라운드', '내 턴 · 행동을 고르세요', '에너지가 모자라요', '화염구 · 에너지 2 필요', '830/1200',
               '7라운드 만에 이겼다', 'x1 x2 x3', '자동', '공격', 'MISS', '+120', '-40', '승리!', '패배', '나가기']
    for s in samples:
        if any(c not in table for c in s):
            continue
        l, t, r, b = font.getbbox(s)
        whole = Image.new('L', (r + 2, b + 2), 0)
        d = ImageDraw.Draw(whole)
        d.fontmode = '1'
        d.text((0, 0), s, font=font, fill=255)
        joined = Image.new('L', whole.size, 0)
        pen = 0
        for c in s:
            img, ox, oy, adv = table[c]
            if img is not None:
                joined.paste(255, (pen + ox, oy), img)
            pen += adv
        assert whole.tobytes() == joined.tobytes(), (key, s)


def bake_dark_icons():
    for folder, name in DARK_ICONS:
        img = Image.open(os.path.join(folder, name + '.png')).convert('RGBA')
        design_art.darker(img).save(os.path.join(SPRITES, name + '_dark.png'))


def bake_yellow_digits():
    """상태 칩의 스택 수(노랑). 시안의 digit(d, 'y') 와 같다."""
    for d in '0123456789':
        img = Image.open(os.path.join(SPRITES, f'digit3x5_{d}.png')).convert('RGBA')
        design_art.recolor(img, lambda h: design_art.PAL['y']).save(os.path.join(SPRITES, f'digit3x5_{d}_yellow.png'))


def bake_boxes():
    boxes = []
    for path in sorted(glob.glob(FRAMES + '/*.png') + glob.glob(SPRITES + '/*.png')):
        img = Image.open(path).convert('RGBA')
        box = img.getbbox() or (0, 0, 0, 0)
        boxes.append({'name': os.path.splitext(os.path.basename(path))[0], 'width': img.width, 'height': img.height,
                      'left': box[0], 'top': box[1], 'right': box[2], 'bottom': box[3]})
    with open(BOXES, 'w', encoding='utf-8') as f:
        json.dump({'boxes': boxes}, f, separators=(',', ':'))
        f.write('\n')
    print(f'boxes: {len(boxes)}')


if __name__ == '__main__':
    for key, filename, size in FONTS:
        bake_font(key, filename, size)
    bake_dark_icons()
    bake_yellow_digits()
    bake_boxes()
