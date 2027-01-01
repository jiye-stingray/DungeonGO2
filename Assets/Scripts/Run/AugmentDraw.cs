using System;
using System.Collections.Generic;
using System.Linq;
using DungeonGO2.Battle;

namespace DungeonGO2.Run
{
    /// <summary>떠 있는 3택. 뽑은 뒤로 바뀌지 않으며 런 상태에 그대로 저장한다(규칙 4-9).</summary>
    public sealed class AugmentOffer
    {
        public AugmentOffer(int offerIndex, IEnumerable<string> augmentIds, bool guaranteeRare)
        {
            if (offerIndex < 0) throw new ArgumentException("offerIndex is negative");
            OfferIndex = offerIndex;
            AugmentIds = Array.AsReadOnly((augmentIds ?? throw new ArgumentException("augmentIds is null")).ToArray());
            if (AugmentIds.Count == 0 || AugmentIds.Contains(null)) throw new ArgumentException("augmentIds is empty or has a null value");
            if (AugmentIds.Distinct().Count() != AugmentIds.Count) throw new ArgumentException("augmentIds has a duplicate");
            GuaranteeRare = guaranteeRare;
        }

        /// <summary>이 런의 몇 번째 3택인지. 0 부터다.</summary>
        public int OfferIndex { get; }
        /// <summary>보여 주는 자리 순서.</summary>
        public IReadOnlyList<string> AugmentIds { get; }
        /// <summary>
        /// 엘리트·보스를 이긴 뒤의 3택이라 희귀 이상이 한 장 이상 들어 있는가(규칙 4-5). 후보에 희귀 이상이 하나도 없으면 보장할 수 없어 false 다.
        /// </summary>
        public bool GuaranteeRare { get; }
    }

    /// <summary>카드 뽑기(규칙 4). 후보는 부르는 쪽이 정하고, 여기는 난수 하나로 세 장을 뽑아 섞는다.</summary>
    internal static class AugmentDraw
    {
        /// <param name="candidates">뽑을 수 있는 카드. 카드 묶음의 순서다(규칙 4-1 을 거친 것).</param>
        /// <param name="needActive">런 칸이 비어 있어 첫 장을 능동 스킬에서 뽑는다(규칙 4-4).</param>
        /// <param name="guaranteeRare">모두 일반이면 마지막 장을 희귀 이상에서 다시 뽑는다(규칙 4-5). 다시 뽑을 후보가 없으면 보장하지 않는다.</param>
        public static AugmentOffer Draw(AugmentConfig config, IReadOnlyList<AugmentDef> candidates, int offerIndex, BattleRandom random, bool needActive, bool guaranteeRare)
        {
            if (candidates.Count < config.Choices) throw new InvalidOperationException("there are fewer candidates than choices");
            var rare = RarePool(config, candidates, needActive);
            guaranteeRare = guaranteeRare && rare.Count > 0;

            var picks = new List<AugmentDef>();
            for (var i = 0; i < config.Choices; i++)
            {
                var pool = candidates.Where(card => !picks.Contains(card)).ToList();
                if (i == 0 && needActive && pool.Any(card => card.Kind == AugmentKind.ActiveSkill))
                {
                    pool = pool.Where(card => card.Kind == AugmentKind.ActiveSkill).ToList();
                }

                picks.Add(One(config, pool, random));
            }

            if (guaranteeRare && picks.All(card => card.Grade == AugmentGrade.Common))
            {
                // 다른 장은 모두 일반이라 희귀 이상 후보와 겹치지 않는다.
                picks[picks.Count - 1] = One(config, rare, random);
            }

            // 자리를 섞는다(규칙 4-6). 능동 보장과 희귀 보장이 늘 같은 자리에 오지 않게 한다.
            for (var i = picks.Count - 1; i > 0; i--)
            {
                var j = random.Range(0, i);
                var swap = picks[i];
                picks[i] = picks[j];
                picks[j] = swap;
            }

            return new AugmentOffer(offerIndex, picks.Select(card => card.Id), guaranteeRare);
        }

        /// <summary>
        /// 희귀 보장으로 마지막 장을 다시 뽑을 후보. 한 장만 보여 주는데 그 장이 능동 보장으로 뽑힌 장이면 능동 보장을 지켜 희귀 이상 능동에서만 뽑는다.
        /// 비어 있으면 그 3택은 희귀를 보장하지 않는다. 뽑기와 저장한 3택의 확인이 같이 쓴다.
        /// </summary>
        public static List<AugmentDef> RarePool(AugmentConfig config, IReadOnlyList<AugmentDef> candidates, bool needActive)
        {
            var keepActive = config.Choices == 1 && needActive && candidates.Any(card => card.Kind == AugmentKind.ActiveSkill);
            return candidates.Where(card => card.Grade != AugmentGrade.Common && (!keepActive || card.Kind == AugmentKind.ActiveSkill)).ToList();
        }

        /// <summary>가중치로 등급을 고르고 그 등급 안에서 같은 확률로 고른다. 후보가 없는 등급은 뺀다(규칙 4-2).</summary>
        private static AugmentDef One(AugmentConfig config, IReadOnlyList<AugmentDef> pool, BattleRandom random)
        {
            var grades = config.GradeWeights.Keys.Where(grade => pool.Any(card => card.Grade == grade)).OrderBy(grade => grade).ToList();
            var roll = random.Range(1, grades.Sum(grade => config.GradeWeights[grade]));
            var chosen = grades.First(grade => (roll -= config.GradeWeights[grade]) <= 0);
            var inGrade = pool.Where(card => card.Grade == chosen).ToList();
            return inGrade[random.Range(0, inGrade.Count - 1)];
        }
    }
}
