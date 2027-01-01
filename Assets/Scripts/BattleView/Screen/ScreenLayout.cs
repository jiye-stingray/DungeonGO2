using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace DungeonGO2.Battle.View.Screen
{
    /// <summary>그림의 불투명 상자(원본 px). sprite-boxes.json 에서 읽는다.</summary>
    public readonly struct SpriteBox
    {
        public SpriteBox(int width, int height, int left, int top, int right, int bottom)
        {
            Width = width;
            Height = height;
            Left = left;
            Top = top;
            Right = right;
            Bottom = bottom;
        }

        public int Width { get; }
        public int Height { get; }
        public int Left { get; }
        public int Top { get; }
        public int Right { get; }
        public int Bottom { get; }

        /// <summary>좌우로 뒤집은 그림의 상자.</summary>
        public SpriteBox Flipped => new SpriteBox(Width, Height, Width - Right, Top, Width - Left, Bottom);

        /// <summary>상자를 모르는 그림은 캔버스 전체를 상자로 본다.</summary>
        public static SpriteBox Whole(int width, int height) => new SpriteBox(width, height, 0, 0, width, height);
    }

    /// <summary>sprite-boxes.json 의 표.</summary>
    public sealed class SpriteBoxes
    {
        private readonly Dictionary<string, SpriteBox> _boxes;

        public SpriteBoxes(TextAsset json)
        {
            var file = JsonUtility.FromJson<BoxFile>(json != null ? json.text : "{\"boxes\":[]}");
            _boxes = (file.boxes ?? new BoxEntry[0]).ToDictionary(box => box.name,
                box => new SpriteBox(box.width, box.height, box.left, box.top, box.right, box.bottom));
        }

        public SpriteBox Of(Sprite sprite)
        {
            if (sprite == null) return SpriteBox.Whole(16, 16);
            return _boxes.TryGetValue(sprite.name, out var box) ? box : SpriteBox.Whole(PixelSnap.Width(sprite), PixelSnap.Height(sprite));
        }

        /// <summary>
        /// 여러 프레임(대기, 달리기, 맞음)의 불투명 상자를 발 가운데에 맞춰 합친다. HUD 를 이 상자 위에 두면 어느 프레임에서도 그림과 겹치지 않는다.
        /// </summary>
        public SpriteBox Union(IEnumerable<Sprite> sprites)
        {
            var boxes = sprites.Where(sprite => sprite != null).Select(Of).ToList();
            if (boxes.Count == 0) return SpriteBox.Whole(16, 16);
            var width = boxes.Max(box => box.Width);
            var height = boxes.Max(box => box.Height);
            int Dx(SpriteBox box) => width / 2 - box.Width / 2;
            int Dy(SpriteBox box) => height - box.Height;
            return new SpriteBox(width, height,
                boxes.Min(box => box.Left + Dx(box)), boxes.Min(box => box.Top + Dy(box)),
                boxes.Max(box => box.Right + Dx(box)), boxes.Max(box => box.Bottom + Dy(box)));
        }

        [Serializable]
        private sealed class BoxFile
        {
            public BoxEntry[] boxes;
        }

        [Serializable]
        private sealed class BoxEntry
        {
            public string name;
            public int width;
            public int height;
            public int left;
            public int top;
            public int right;
            public int bottom;
        }
    }

    /// <summary>
    /// 시안 A(좌우 대치)의 자리. 좌표는 180×320 원본 픽셀 캔버스이고 왼쪽 위가 0 이다.
    /// 값의 출처는 시안 폴더의 spec.md 와 scripts/mock.py 의 layout_A 다. 적 자리 가운데 보스와 일반 적 3~4마리의 자리는 시안에 없어 새로 정했다.
    /// </summary>
    public static class ScreenLayout
    {
        public const int Width = 180;
        public const int Height = 320;
        /// <summary>맨 아래는 홈 표시줄 자리라 비워 둔다.</summary>
        public const int SafeBottom = 20;

        public static readonly RectInt TopBar = new RectInt(0, 0, Width, 24);
        public static readonly RectInt Field = new RectInt(0, 24, Width, 192);
        public static readonly RectInt BottomPanel = new RectInt(0, 216, Width, 104);
        /// <summary>벽 두 줄 아래의 바닥.</summary>
        public const int FloorTop = 56;

        public static readonly Vector2Int PlayerFeet = new Vector2Int(46, 176);
        /// <summary>펫 발 가운데의 x. 플레이어 왼쪽에 세로로 선다(09 규칙 5-1).</summary>
        public const int PetFeetX = 10;
        /// <summary>펫 줄 사이. 작은 몬스터(16px)와 발밑 표시가 겹치지 않는 거리다.</summary>
        public const int PetStep = 20;

        /// <summary>장착 칸의 펫이 서는 발 가운데. 칸 0 이 가운데(플레이어와 같은 높이), 칸 1 이 위, 칸 2 가 아래다.</summary>
        public static Vector2Int PetFeet(int slot)
        {
            switch (slot)
            {
                case 0: return new Vector2Int(PetFeetX, PlayerFeet.y);
                case 1: return new Vector2Int(PetFeetX, PlayerFeet.y - PetStep);
                case 2: return new Vector2Int(PetFeetX, PlayerFeet.y + PetStep);
                default: throw new ArgumentOutOfRangeException(nameof(slot), "companion slot is 0 to 2");
            }
        }

        /// <summary>펫의 누를 자리. 16×18 그림 칸에 오른쪽으로 돌진하는 거리(reach)를 더한다.</summary>
        public static RectInt PetTapOf(Vector2Int feet, int reach) => new RectInt(feet.x - 8, feet.y - 16, 16 + Math.Max(0, reach), 18);

        /// <summary>펫 발밑의 아군 표시(가로 12, 세로 3). 발 가운데 바로 아래다.</summary>
        public static RectInt AllyMarkOf(Vector2Int feet) => new RectInt(feet.x - 6, feet.y - 1, 12, 3);

        public const int PortraitX = 30;
        public const int PortraitY = 4;
        public const int PortraitStep = 17;
        public const int MaxPortraits = 6;
        public static readonly RectInt SpeedButton = new RectInt(136, 3, 20, 18);
        public static readonly RectInt AutoButton = new RectInt(158, 3, 20, 18);

        public const int PassiveX = 4;
        public const int PassiveY = 222;
        public const int PassiveStep = 20;
        public const int MaxPassives = 8;
        public const int HintY = 244;
        public static readonly RectInt AttackButton = new RectInt(4, 258, 36, 40);
        public const int SkillX = 44;
        public const int SkillY = 262;
        public const int SkillStep = 33;
        public static readonly Vector2Int SkillSize = new Vector2Int(31, 36);

        public const int ToastY = 104;
        public const int ToastHeight = 30;
        public static readonly RectInt ResultWindow = new RectInt(20, 84, 140, 132);

        /// <summary>적의 발 가운데. 슬롯 번호가 작은 적부터 차례로 선다(03 "맨 앞 적"은 플레이어 쪽).</summary>
        private static readonly Vector2Int[][] Enemies =
        {
            new Vector2Int[0],
            new[] { new Vector2Int(132, 176) },
            new[] { new Vector2Int(116, 150), new Vector2Int(150, 190) },
            new[] { new Vector2Int(112, 150), new Vector2Int(148, 118), new Vector2Int(148, 192) },
            new[] { new Vector2Int(110, 130), new Vector2Int(110, 184), new Vector2Int(146, 106), new Vector2Int(146, 160) },
            new[] { new Vector2Int(106, 126), new Vector2Int(106, 180), new Vector2Int(142, 100), new Vector2Int(142, 152), new Vector2Int(142, 204) }
        };

        /// <summary>보스가 있는 판. 보스는 오른쪽 아래, 나머지는 왼쪽 줄부터 선다. 인덱스는 보스를 뺀 적 수다.</summary>
        private static readonly Vector2Int BossFeet = new Vector2Int(140, 190);
        private static readonly Vector2Int BossFeetCrowded = new Vector2Int(144, 200);
        private static readonly Vector2Int[][] BossCompanions =
        {
            new Vector2Int[0],
            new[] { new Vector2Int(104, 130) },
            new[] { new Vector2Int(104, 130), new Vector2Int(104, 170) },
            new[] { new Vector2Int(104, 112), new Vector2Int(104, 158), new Vector2Int(104, 204) },
            new[] { new Vector2Int(104, 112), new Vector2Int(104, 158), new Vector2Int(104, 204), new Vector2Int(148, 104) }
        };

        public static int MaxEnemies => Enemies.Length - 1;

        public static RectInt SkillSlot(int index) => new RectInt(SkillX + SkillStep * index, SkillY, SkillSize.x, SkillSize.y);
        public static RectInt Passive(int index) => new RectInt(PassiveX + PassiveStep * index, PassiveY, 18, 18);
        public static RectInt Portrait(int index) => new RectInt(PortraitX + PortraitStep * index, PortraitY, 16, 16);

        /// <summary>
        /// 적의 발 가운데. order 는 슬롯 번호 순서(0 이 맨 앞)이고 count 는 처음 적 수, bossOrder 는 보스의 순서(없으면 -1)다.
        /// 죽은 적도 처음 자리를 지킨다. 보스 자리는 하나다(보스가 둘인 판은 자리가 없다).
        /// </summary>
        public static Vector2Int EnemyFeet(int order, int count, int bossOrder)
        {
            if (count < 1 || count > MaxEnemies) throw new ArgumentOutOfRangeException(nameof(count), count, "적은 1~" + MaxEnemies + "마리다");
            if (order < 0 || order >= count) throw new ArgumentOutOfRangeException(nameof(order));
            if (bossOrder < 0) return Enemies[count][order];

            if (order == bossOrder) return count >= 4 ? BossFeetCrowded : BossFeet;
            return BossCompanions[count - 1][order < bossOrder ? order : order - 1];
        }

        /// <summary>캔버스의 점을 세계의 원본 px 로. 세계의 0 은 캔버스 가운데이고 위가 +y 다.</summary>
        public static Vector2Int ToWorldPx(Vector2Int canvas) => new Vector2Int(canvas.x - Width / 2, Height / 2 - canvas.y);

        /// <summary>세계의 원본 px 를 캔버스의 점으로.</summary>
        public static Vector2Int ToCanvas(Vector2Int worldPx) => new Vector2Int(worldPx.x + Width / 2, Height / 2 - worldPx.y);

        /// <summary>발 가운데에 선 그림의 캔버스 자리(그림 캔버스 전체).</summary>
        public static RectInt SpriteRect(Vector2Int feet, SpriteBox box) => new RectInt(feet.x - box.Width / 2, feet.y - box.Height, box.Width, box.Height);

        /// <summary>발 가운데에 선 그림의 불투명 상자.</summary>
        public static RectInt InkRect(Vector2Int feet, SpriteBox box)
        {
            var sprite = SpriteRect(feet, box);
            return new RectInt(sprite.x + box.Left, sprite.y + box.Top, box.Right - box.Left, box.Bottom - box.Top);
        }

        /// <summary>적 머리 위에 쌓는 것의 자리. 아래에서 위로 HP 줄, 쉴드 줄, 보스 에너지, 보스 HP 숫자, 상태 칩 줄이다. Hp 는 쉴드 줄을 뺀 HP 줄이다.</summary>
        public static EnemyHead EnemyHeadOf(Vector2Int feet, SpriteBox box, bool boss, bool shield, int maxEnergy, int hpTextHeight, int statusCount)
        {
            var ink = InkRect(feet, box);
            var cx = feet.x;
            var barWidth = boss ? 28 : 20;
            var top = ink.y - 6;
            var hp = new RectInt(cx - barWidth / 2, top, barWidth, 4);
            // 쉴드 줄은 HP 줄 윗변을 같이 쓰며 2px 위로 올라온다(PixelShapes.HpBar).
            if (shield) top -= 2;
            RectInt? energy = null;
            RectInt? number = null;
            RectInt? statuses = null;
            if (boss && maxEnergy > 0)
            {
                top -= 6;
                energy = new RectInt(cx - 10, top, maxEnergy * 7 + 1, 5);
            }

            if (boss)
            {
                top -= hpTextHeight + 1;
                number = new RectInt(cx, top, 0, hpTextHeight);
            }

            if (statusCount > 0)
            {
                top -= 10;
                var width = statusCount * StatusChipWidth;
                statuses = new RectInt(cx - width / 2, top, width, 8);
            }

            return new EnemyHead(hp, energy, number, statuses, new Vector2Int(cx, top));
        }

        /// <summary>플레이어 둘레: 머리 위 상태 칩 줄, 발밑 HP 줄·숫자·에너지 칸.</summary>
        public static PlayerBlock PlayerBlockOf(SpriteBox box, int maxEnergy, int statusCount)
        {
            var feet = PlayerFeet;
            var ink = InkRect(feet, box);
            var top = ink.y - 2;
            RectInt? statuses = null;
            if (statusCount > 0)
            {
                top -= 9;
                statuses = new RectInt(feet.x - statusCount * StatusChipWidth / 2, top, statusCount * StatusChipWidth, 8);
            }

            var y = feet.y + 3;
            return new PlayerBlock(new RectInt(feet.x - 20, y + 2, 40, 5), new Vector2Int(feet.x, y + 8),
                new RectInt(feet.x - 13, y + 18, maxEnergy * 8 + 1, 6), statuses, new Vector2Int(feet.x, top));
        }

        public const int StatusChipWidth = 12;

        /// <summary>
        /// 플레이어 HP 숫자(size 는 테두리까지 잰 글자 크기)의 자리. HP 줄 가운데에 두되, 왼쪽 끝이 HP 줄 왼쪽보다 나가지 않는다.
        /// 긴 숫자는 오른쪽(적 쪽)으로 늘어나 왼쪽의 펫 자리를 침범하지 않는다.
        /// </summary>
        public static RectInt PlayerNumberOf(PlayerBlock block, Vector2Int size) =>
            new RectInt(Math.Max(block.Number.x - size.x / 2, block.Hp.x), block.Number.y, size.x, size.y);
    }

    public readonly struct EnemyHead
    {
        public EnemyHead(RectInt hp, RectInt? energy, RectInt? number, RectInt? statuses, Vector2Int top)
        {
            Hp = hp;
            Energy = energy;
            Number = number;
            Statuses = statuses;
            Top = top;
        }

        public RectInt Hp { get; }
        /// <summary>보스 에너지 칸. 에너지가 없거나 보스가 아니면 없다.</summary>
        public RectInt? Energy { get; }
        /// <summary>보스 HP 숫자의 가운데 x 와 윗선. 폭은 0 이다.</summary>
        public RectInt? Number { get; }
        public RectInt? Statuses { get; }
        /// <summary>쌓은 것의 맨 위 가운데. 데미지 숫자가 여기서 뜬다.</summary>
        public Vector2Int Top { get; }
    }

    public readonly struct PlayerBlock
    {
        public PlayerBlock(RectInt hp, Vector2Int number, RectInt energy, RectInt? statuses, Vector2Int top)
        {
            Hp = hp;
            Number = number;
            Energy = energy;
            Statuses = statuses;
            Top = top;
        }

        public RectInt Hp { get; }
        /// <summary>HP 숫자의 가운데 x 와 윗선.</summary>
        public Vector2Int Number { get; }
        public RectInt Energy { get; }
        public RectInt? Statuses { get; }
        public Vector2Int Top { get; }
    }
}
