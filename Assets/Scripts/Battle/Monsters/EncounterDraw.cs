using System;
using System.Collections.Generic;
using System.Linq;

namespace DungeonGO2.Battle.Monsters
{
    /// <summary>
    /// 갈림길의 문을 만드는 쪽이 부르는 뽑기(기획서 12 규칙 2, 7). 받은 난수만 쓰고 아무것도 저장하지 않는다.
    /// 런 시드에서 난수를 나누는 일(11 규칙 7)은 부르는 쪽이 한다.
    /// </summary>
    public static class EncounterDraw
    {
        /// <summary>
        /// 구성표에서 노드와 진행도에 맞는 구성 하나를 가중치로 뽑는다(12 규칙 2-2).
        /// previousId(바로 앞 전투의 구성)는 다른 구성이 있으면 뽑지 않는다(2-3). taken(같은 갈림길의 다른 문에 이미 나온 구성)은
        /// previousId 를 뺀 뒤에도 다른 구성이 남을 때만 뺀다. 둘이 부딪히면 2-3 이 먼저다.
        /// </summary>
        public static EncounterDef Encounter(MonsterBook book, string tableId, EncounterNode node, int depth, string previousId, IReadOnlyCollection<string> taken,
            BattleRandom random)
        {
            if (book == null) throw new ArgumentException("book is null");
            if (random == null) throw new ArgumentException("random is null");
            var pool = book.Candidates(tableId, node, depth).ToArray();
            if (pool.Length == 0) throw new ArgumentException("encounter table " + tableId + " has no " + node + " encounter at depth " + depth);
            pool = Without(pool, encounter => encounter.Id == previousId);
            pool = Without(pool, encounter => taken != null && taken.Contains(encounter.Id));

            var roll = random.Range(1, pool.Sum(encounter => encounter.Weight));
            return pool.First(encounter => (roll -= encounter.Weight) <= 0);
        }

        /// <summary>빼고 나서 남는 것이 있을 때만 뺀다.</summary>
        private static EncounterDef[] Without(EncounterDef[] pool, Func<EncounterDef, bool> drop)
        {
            var left = pool.Where(encounter => !drop(encounter)).ToArray();
            return left.Length > 0 ? left : pool;
        }

        /// <summary>
        /// 엘리트 특성 하나를 같은 확률로 뽑는다. 바로 앞 엘리트의 특성은 나오지 않는다(12 규칙 7-4). 특성은 둘 이상이라 언제나 뽑을 것이 있다.
        /// 특성이 붙는지는 <see cref="EliteTraits.AppliesAt"/> 가 정하고, 붙지 않으면 부르지 않는다(7-2).
        /// </summary>
        public static EliteTraitDef Trait(EliteTraits traits, string previousTraitId, BattleRandom random)
        {
            if (traits == null) throw new ArgumentException("traits is null");
            if (random == null) throw new ArgumentException("random is null");
            var pool = traits.Traits.Where(trait => trait.Id != previousTraitId).ToArray();
            return pool[random.Range(0, pool.Length - 1)];
        }
    }
}
