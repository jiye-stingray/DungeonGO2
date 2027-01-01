using System;
using System.Numerics;

namespace DungeonGO2.Battle.Monsters
{
    /// <summary>
    /// 진행도와 챕터에 따라 강해지는 공식(기획서 12 규칙 3). Hp 와 Atk 에만 쓴다.
    /// Hp = 기본 × (1 + depthHpPercent% × depth) × (chapterPercent%)^(chapter - 1). Atk 도 같고 depthAtkPercent 를 쓴다.
    /// 곱은 정수로 끝까지 한 뒤 소수 1자리 아래를 버린다.
    /// </summary>
    public sealed class MonsterScaling
    {
        public MonsterScaling(int depthHpPercent, int depthAtkPercent, int chapterPercent)
        {
            if (depthHpPercent < 0 || depthAtkPercent < 0) throw new ArgumentException("depthHpPercent and depthAtkPercent must be 0 or more");
            if (chapterPercent < 1) throw new ArgumentException("chapterPercent must be 1 or more");
            DepthHpPercent = depthHpPercent;
            DepthAtkPercent = depthAtkPercent;
            ChapterPercent = chapterPercent;
        }

        /// <summary>진행도 1 마다 Hp 에 더하는 비율. 6 이면 진행도 14 에서 1.84 배다.</summary>
        public int DepthHpPercent { get; }
        public int DepthAtkPercent { get; }
        /// <summary>챕터 하나마다 곱하는 비율. 160 이면 1.6 배다.</summary>
        public int ChapterPercent { get; }

        /// <summary>기본 스탯에 배율을 곱한 04 의 기본값. Hp 와 Atk 말고는 그대로다.</summary>
        public StatBlock Apply(StatBlock baseStats, int depth, int chapter)
        {
            if (baseStats == null) throw new ArgumentException("baseStats is null");
            if (depth < 0) throw new ArgumentException("depth is negative");
            if (chapter < 1) throw new ArgumentException("chapter must be 1 or more");
            return new StatBlock(stat =>
            {
                if (stat == StatType.Hp) return Scale(baseStats[stat], DepthHpPercent, depth, chapter);
                if (stat == StatType.Atk) return Scale(baseStats[stat], DepthAtkPercent, depth, chapter);
                return baseStats[stat];
            });
        }

        private StatNumber Scale(StatNumber value, int depthPercent, int depth, int chapter)
        {
            var top = new BigInteger(value.Tenths) * (100 + (BigInteger)depthPercent * depth) * BigInteger.Pow(ChapterPercent, chapter - 1);
            var bottom = 100 * BigInteger.Pow(100, chapter - 1);
            var tenths = BigInteger.Divide(top, bottom);
            if (tenths > long.MaxValue) throw new ArgumentException("the scaled stat is too large");
            return StatNumber.FromTenths((long)tenths);
        }
    }
}
