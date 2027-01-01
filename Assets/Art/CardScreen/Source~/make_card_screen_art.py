"""카드 화면 그림에서 전투 화면 스킬 칸이 쓸 어두운 아이콘을 만든다.

저장소 루트에서:  python3 -I "Assets/Art/CardScreen/Source~/make_card_screen_art.py"

- 낱장 그림(Assets/Art/CardScreen/Sprites/*.png)은 카드 화면 시안 작업(scripts/card_art.py, mock_v2.py, mock_final.py)이 찍은 원본 크기 그림을 그대로 옮긴 것이다.
- 고른 번쩍임 fx_pick_flash_f0~f3: 시안의 7×7 십자 한 장(f0)에 픽셀이 줄어드는 프레임 셋을 더한다(style.md 이펙트 3~4프레임).
  f1 은 5×5 십자, f2 는 3×3 십자, f3 은 가운데 한 점이다. 색은 #fdf7ed 한 색이다.
- 어두운 아이콘: 에너지가 모자란 스킬 칸에 보이는 능동 스킬 아이콘. 전투 화면과 같이 팔레트 안에서 한 단계 어둡게 바꾼다(design_art.darker).
"""
import os
import sys

from PIL import Image

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.abspath(os.path.join(HERE, '..', '..', '..', '..'))
sys.path.insert(0, os.path.join(ROOT, 'Assets/Art/BattleScreen/Source~'))
import design_art  # noqa: E402  전투 화면 시안의 색 도구(한 단계 어둡게)

SPRITES = os.path.join(ROOT, 'Assets/Art/CardScreen/Sprites')

# 런 카드가 주는 능동 스킬과 그 진화의 아이콘.
ACTIVE_ICONS = [
    'icon_skill_venom', 'icon_skill_shield_bash', 'icon_skill_war_cry',
    'icon_evo_heal', 'icon_evo_venom', 'icon_evo_shield_bash', 'icon_evo_war_cry', 'icon_evo_cleave',
]


def pick_flash_frames():
    base = Image.open(os.path.join(SPRITES, 'fx_pick_flash_f0.png')).convert('RGBA')
    white = base.getpixel((3, 3))
    for frame, arm in ((1, 2), (2, 1), (3, 0)):
        img = Image.new('RGBA', base.size, (0, 0, 0, 0))
        for d in range(-arm, arm + 1):
            img.putpixel((3 + d, 3), white)
            img.putpixel((3, 3 + d), white)
        if arm == 2:
            for dx, dy in ((-1, -1), (1, -1), (-1, 1), (1, 1)):
                img.putpixel((3 + dx, 3 + dy), white)
        img.save(os.path.join(SPRITES, 'fx_pick_flash_f%d.png' % frame))


def main():
    pick_flash_frames()
    for name in ACTIVE_ICONS:
        img = Image.open(os.path.join(SPRITES, name + '.png')).convert('RGBA')
        design_art.darker(img).save(os.path.join(SPRITES, name + '_dark.png'))


if __name__ == '__main__':
    main()
