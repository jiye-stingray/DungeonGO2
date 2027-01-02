using System;
using System.Collections.Generic;
using System.Linq;

namespace DungeonGO2.Battle.Relics
{
    /// <summary>유물 목록과 한 번에 보여 주는 수(기획서 12-1 규칙 1-1).</summary>
    public sealed class RelicBook
    {
        public RelicBook(IEnumerable<RelicDef> relics, int offerCount)
        {
            var all = relics?.ToArray() ?? throw new ArgumentException("relics is null");
            if (all.Length == 0 || all.Contains(null)) throw new ArgumentException("relics is empty or has a null value");
            var twice = all.GroupBy(relic => relic.Id).FirstOrDefault(group => group.Count() > 1);
            if (twice != null) throw new ArgumentException("relic " + twice.Key + " is defined twice");
            if (offerCount < 1) throw new ArgumentException("offerCount must be 1 or more");
            Relics = Array.AsReadOnly(all);
            OfferCount = offerCount;
        }

        /// <summary>파일 순서다. 뽑기가 이 순서를 쓴다.</summary>
        public IReadOnlyList<RelicDef> Relics { get; }
        public int OfferCount { get; }

        public RelicDef this[string id] => Relics.FirstOrDefault(relic => relic.Id == id) ?? throw new ArgumentException("unknown relic: " + id);
    }

    /// <summary>
    /// 엘리트를 이긴 뒤의 유물 고르기(기획서 12-1 규칙 1). 받은 난수만 쓰고 아무것도 저장하지 않는다.
    /// 런 시드에서 난수를 나누는 일(1-4)과 고를 것이 없을 때 코인을 주는 일은 부르는 쪽이 한다.
    /// </summary>
    public static class RelicDraw
    {
        /// <summary>이긴 전투가 유물을 주는가. 엘리트 노드만 준다. 보스는 이기면 런이 끝나 주지 않는다(12-1 규칙 1-1, 1-5).</summary>
        public static bool IsRewardedBy(Monsters.EncounterNode node) => node == Monsters.EncounterNode.Elite;

        /// <summary>
        /// 가진 유물과 닫힌 유물을 빼고 <see cref="RelicBook.OfferCount"/> 개를 뽑는다. 남은 것이 적으면 남은 만큼이고, 없으면 비어 있다(1-2).
        /// 닫힌 유물은 unlocked 에 있을 때만 나온다(1-5).
        /// </summary>
        public static IReadOnlyList<string> Offer(RelicBook book, IReadOnlyCollection<string> owned, IReadOnlyCollection<string> unlocked, BattleRandom random)
        {
            if (book == null) throw new ArgumentException("book is null");
            if (random == null) throw new ArgumentException("random is null");
            CheckKnown(book, owned, "owned");
            CheckKnown(book, unlocked, "unlocked");
            var pool = book.Relics.Where(relic => (relic.UnlockedByDefault || unlocked.Contains(relic.Id)) && !owned.Contains(relic.Id)).Select(relic => relic.Id).ToList();

            var offer = new List<string>();
            while (offer.Count < book.OfferCount && pool.Count > 0)
            {
                var at = random.Range(0, pool.Count - 1);
                offer.Add(pool[at]);
                pool.RemoveAt(at);
            }

            return offer.AsReadOnly();
        }

        /// <summary>
        /// 보인 유물 중 하나를 얻는다. chosen 이 null 이면 지나간다(1-3). 가진 목록은 얻은 순서이고 같은 유물은 하나만 가진다(2-3).
        /// </summary>
        public static IReadOnlyList<string> Take(RelicBook book, IReadOnlyList<string> owned, IReadOnlyList<string> offer, string chosen)
        {
            if (book == null) throw new ArgumentException("book is null");
            CheckKnown(book, owned, "owned");
            CheckKnown(book, offer, "offer");
            if (owned.Distinct().Count() != owned.Count) throw new ArgumentException("owned has a duplicate");
            if (chosen == null) return owned.ToList().AsReadOnly();
            if (!offer.Contains(chosen)) throw new ArgumentException("relic " + chosen + " is not in the offer");
            if (owned.Contains(chosen)) throw new ArgumentException("relic " + chosen + " is already owned");
            return owned.Append(chosen).ToList().AsReadOnly();
        }

        private static void CheckKnown(RelicBook book, IEnumerable<string> ids, string name)
        {
            if (ids == null) throw new ArgumentException(name + " is null");
            foreach (var id in ids) _ = book[id];
        }
    }

    /// <summary>카드나 유물 하나가 준 런 스킬과 그것을 얻은 순서. 카드와 유물이 한 줄로 센다.</summary>
    public readonly struct RunGain
    {
        public RunGain(int order, IEnumerable<SkillSetup> skills)
        {
            if (order < 0) throw new ArgumentException("order is negative");
            Order = order;
            Skills = skills?.ToArray() ?? throw new ArgumentException("skills is null");
        }

        public int Order { get; }
        public IReadOnlyList<SkillSetup> Skills { get; }
    }

    /// <summary>유물이 플레이어에게 주는 것(기획서 12-1 규칙 2).</summary>
    public static class RelicEffects
    {
        /// <summary>
        /// 카드와 유물의 런 스킬을 얻은 순서로 한 줄에 놓는다. 같은 출처(Run)의 패시브는 이 순서로 발동한다(12-1 규칙 2-2).
        /// 결과를 <c>PlayerLoadout.RunSkills</c> 에 넣는다. 얻은 순서가 겹치면 거절한다.
        /// </summary>
        public static List<SkillSetup> RunSkillsInOrder(IEnumerable<RunGain> gains)
        {
            var all = gains?.ToArray() ?? throw new ArgumentException("gains is null");
            if (all.Select(gain => gain.Order).Distinct().Count() != all.Length) throw new ArgumentException("two gains have the same order");
            var skills = all.OrderBy(gain => gain.Order).SelectMany(gain => gain.Skills).ToList();
            if (skills.Any(skill => skill == null || skill.Source != SkillSource.Run)) throw new ArgumentException("run skills must come from Run");
            return skills;
        }

        /// <summary>
        /// 보정을 얹은 최대 HP 로 지금 HP 를 자른다(12-1 규칙 2-4). 보정은 전투를 만들 때 정해지므로 다음 전투부터 든다.
        /// player 는 유물 보정까지 얹은 플레이어다.
        /// </summary>
        public static int ClampHp(int hp, UnitSetup player, StatLimits limits)
        {
            if (player == null) throw new ArgumentException("player is null");
            if (hp < 1) throw new ArgumentException("hp must be 1 or more");
            var maxHp = new StatSheet(player.BaseStats, player.Modifiers, limits).Final[StatType.Hp].Whole;
            return Math.Min(hp, maxHp);
        }
    }
}
