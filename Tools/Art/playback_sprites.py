"""전투 재생의 숫자와 이펙트 그림을 격자에 찍어 만든다.

docs/art/style.md 의 색상표 안의 색만 쓰고, 알파는 0 과 255 뿐이다. 숫자는 #222222 1px 외곽선을
상하좌우로만 두른다(대각선 안쪽 귀퉁이를 채우지 않는다). 이펙트는 외곽선이 없다.
사용: python3 Tools/Art/playback_sprites.py  (저장소 루트에서)
"""
import math
import os
import sys

from PIL import Image

OUT = os.path.join("Assets", "Art", "BattlePlayback")
OUTLINE = (0x22, 0x22, 0x22)

COLORS = {
    "white": (0xfd, 0xf7, 0xed),
    "red": (0xda, 0x4e, 0x38),
    "teal": (0x72, 0xd6, 0xce),
    "green": (0x97, 0xda, 0x3f),
    "yellow": (0xfa, 0xcb, 0x3e),
    "stone": (0xd3, 0xbf, 0xa9),
}

SMALL = {
    "0": ["###", "#.#", "#.#", "#.#", "###"],
    "1": [".#.", "##.", ".#.", ".#.", "###"],
    "2": ["###", "..#", "###", "#..", "###"],
    "3": ["###", "..#", ".##", "..#", "###"],
    "4": ["#.#", "#.#", "###", "..#", "..#"],
    "5": ["###", "#..", "###", "..#", "###"],
    "6": ["###", "#..", "###", "#.#", "###"],
    "7": ["###", "..#", "..#", ".#.", ".#."],
    "8": ["###", "#.#", "###", "#.#", "###"],
    "9": ["###", "#.#", "###", "..#", "###"],
}

BIG = {
    "0": [".###.", "#...#", "#...#", "#...#", "#...#", "#...#", ".###."],
    "1": ["..#..", ".##..", "..#..", "..#..", "..#..", "..#..", ".###."],
    "2": [".###.", "#...#", "....#", "...#.", "..#..", ".#...", "#####"],
    "3": ["#####", "...#.", "..#..", "...#.", "....#", "#...#", ".###."],
    "4": ["...#.", "..##.", ".#.#.", "#..#.", "#####", "...#.", "...#."],
    "5": ["#####", "#....", "####.", "....#", "....#", "#...#", ".###."],
    "6": ["..##.", ".#...", "#....", "####.", "#...#", "#...#", ".###."],
    "7": ["#####", "....#", "...#.", "..#..", ".#...", ".#...", ".#..."],
    "8": [".###.", "#...#", "#...#", ".###.", "#...#", "#...#", ".###."],
    "9": [".###.", "#...#", "#...#", ".####", "....#", "...#.", ".##.."],
}

MISS = [
    "#...#.###..##..##.",
    "##.##..#..#...#...",
    "#.#.#..#...#...#..",
    "#...#..#....#...#.",
    "#...#.###.##..##..",
]


def outlined(rows, fill):
    """글자 칸 rows 를 1px 외곽선과 함께 그린다. 캔버스는 글자보다 상하좌우 1px 크다."""
    h, w = len(rows), len(rows[0])
    img = Image.new("RGBA", (w + 2, h + 2), (0, 0, 0, 0))
    on = {(x + 1, y + 1) for y, row in enumerate(rows) for x, c in enumerate(row) if c == "#"}
    for x, y in on:
        for dx, dy in ((1, 0), (-1, 0), (0, 1), (0, -1)):
            if (x + dx, y + dy) not in on:
                img.putpixel((x + dx, y + dy), OUTLINE + (255,))
    for x, y in on:
        img.putpixel((x, y), fill + (255,))
    return img


def hit_frames():
    white, yellow = COLORS["white"], COLORS["yellow"]
    frames = []
    for pattern in (
        [(0, 0, white), (1, 0, white), (-1, 0, white), (0, 1, white), (0, -1, white)],
        [(0, 0, yellow)] + [(d * s, 0, white) for d in (1, 2, 3) for s in (1, -1)]
        + [(0, d * s, white) for d in (1, 2, 3) for s in (1, -1)]
        + [(d * s, d * t, white) for d in (2,) for s in (1, -1) for t in (1, -1)],
        [(d * s, 0, white) for d in (4, 5) for s in (1, -1)] + [(0, d * s, white) for d in (4, 5) for s in (1, -1)]
        + [(3 * s, 3 * t, white) for s in (1, -1) for t in (1, -1)],
    ):
        img = Image.new("RGBA", (16, 16), (0, 0, 0, 0))
        for dx, dy, color in pattern:
            img.putpixel((8 + dx, 8 + dy), color + (255,))
        frames.append(img)
    return frames


def shield_frames():
    """쉴드가 둥글게 보였다가 금이 가고, 조각이 바깥으로 흩어진다."""
    dark, light, white = (0x56, 0x98, 0xcc), COLORS["teal"], COLORS["white"]
    ring = sorted({(round(6 * math.cos(a)), round(6 * math.sin(a))) for a in [i * math.pi / 24 for i in range(48)]})
    frames = []

    img = Image.new("RGBA", (16, 16), (0, 0, 0, 0))
    for x, y in ring:
        img.putpixel((8 + x, 8 + y), (light if y < 0 else dark) + (255,))
    frames.append(img)

    img = frames[0].copy()
    for x, y in [(0, -6), (1, -5), (0, -4), (1, -3), (-4, 4), (-3, 3), (5, 2), (4, 1)]:
        img.putpixel((8 + x, 8 + y), white + (255,))
    frames.append(img)

    for distance, keep in ((7, 3), (8, 6)):
        img = Image.new("RGBA", (16, 16), (0, 0, 0, 0))
        for i, (x, y) in enumerate(ring):
            if i % keep:
                continue
            length = math.hypot(x, y)
            px, py = round(x * distance / length), round(y * distance / length)
            if -8 <= px <= 7 and -8 <= py <= 7:
                img.putpixel((8 + px, 8 + py), (light if i % (2 * keep) else white) + (255,))
        frames.append(img)
    return frames


def main():
    if not os.path.isdir("Assets"):
        sys.exit("저장소 루트에서 실행한다")
    numbers = os.path.join(OUT, "Numbers")
    effects = os.path.join(OUT, "Effects")
    os.makedirs(numbers, exist_ok=True)
    os.makedirs(effects, exist_ok=True)

    for color in ("white", "red", "teal", "green"):
        for digit, rows in SMALL.items():
            outlined(rows, COLORS[color]).save(os.path.join(numbers, f"num_small_{color}_{digit}.png"))
    for digit, rows in BIG.items():
        outlined(rows, COLORS["yellow"]).save(os.path.join(numbers, f"num_big_yellow_{digit}.png"))
    outlined(MISS, COLORS["stone"]).save(os.path.join(numbers, "word_miss.png"))

    for i, img in enumerate(hit_frames()):
        img.save(os.path.join(effects, f"fx_hit_anim_f{i}.png"))
    for i, img in enumerate(shield_frames()):
        img.save(os.path.join(effects, f"fx_shield_break_anim_f{i}.png"))


if __name__ == "__main__":
    main()
