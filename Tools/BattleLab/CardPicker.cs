using System;
using System.Collections.Generic;
using System.Linq;
using DungeonGO2.Battle;
using DungeonGO2.Run;

namespace DungeonGO2.BattleLab
{
    /// <summary>
    /// 런에서 카드를 고르는 AI. 3택과 가진 카드의 공개 정보(등급, 종류, 태그, 레벨)만 보고, 난수는 런 시드에서 따로 만든 줄기만 쓴다.
    /// 건너뛰지 않는다. 칸이 차서 교체가 뜨면 방법과 무관하게 같은 규칙(<see cref="Replace"/>)으로 버린다.
    /// </summary>
    internal abstract class CardPicker
    {
        /// <summary>고를 3택의 자리.</summary>
        public abstract int Pick(RunSession run, BattleRandom random);

        /// <summary>레벨이 가장 낮은 런 칸, 같으면 등급이 낮은 것, 같으면 앞 칸을 버린다.</summary>
        public static int Replace(RunSession run)
        {
            var catalog = run.Data.Catalog;
            return run.Owned.Where(card => card.SlotIndex.HasValue)
                .OrderBy(card => card.Level)
                .ThenBy(card => catalog[card.AugmentId].Grade)
                .ThenBy(card => card.SlotIndex)
                .First().SlotIndex.Value;
        }

        /// <summary>자리들 중 점수가 가장 높은 것. 같은 점수가 여럿이면 난수로 고른다.</summary>
        protected static int Best(IReadOnlyList<string> ids, Func<string, int> score, BattleRandom random)
        {
            var scores = ids.Select(score).ToList();
            var top = scores.Max();
            var best = Enumerable.Range(0, ids.Count).Where(at => scores[at] == top).ToList();
            return best[random.Range(0, best.Count - 1)];
        }
    }

    /// <summary>세 장 중 하나를 같은 확률로.</summary>
    internal sealed class RandomPicker : CardPicker
    {
        public override int Pick(RunSession run, BattleRandom random) => random.Range(0, run.Offer.AugmentIds.Count - 1);
    }

    /// <summary>등급이 가장 높은 것.</summary>
    internal sealed class GradePicker : CardPicker
    {
        public override int Pick(RunSession run, BattleRandom random) => Best(run.Offer.AugmentIds, id => (int)run.Data.Catalog[id].Grade, random);
    }

    /// <summary>가진 카드의 태그와 겹치는 태그가 가장 많은 것. 같으면 등급이 높은 것이다. 같은 카드의 레벨업도 제 태그와 겹친다.</summary>
    internal sealed class TagPicker : CardPicker
    {
        public override int Pick(RunSession run, BattleRandom random)
        {
            var catalog = run.Data.Catalog;
            var mine = new HashSet<AugmentTag>(run.Owned.SelectMany(card => catalog[card.AugmentId].Tags));
            var grades = Enum.GetValues(typeof(AugmentGrade)).Length;
            return Best(run.Offer.AugmentIds, id => catalog[id].Tags.Count(mine.Contains) * grades + (int)catalog[id].Grade, random);
        }
    }

    /// <summary>터미널에서 부르는 이름과 방법. 방법은 상태가 없어 스레드끼리 함께 쓴다.</summary>
    internal static class CardPickers
    {
        private static readonly Dictionary<string, CardPicker> Registry = new Dictionary<string, CardPicker>
        {
            ["random"] = new RandomPicker(),
            ["grade"] = new GradePicker(),
            ["tag"] = new TagPicker()
        };

        public static IReadOnlyList<string> Names { get; } = Registry.Keys.ToList();

        public static bool TryGet(string name, out CardPicker picker) => Registry.TryGetValue(name, out picker);
    }
}
