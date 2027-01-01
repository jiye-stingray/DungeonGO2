using System;
using System.Collections.Generic;
using System.Linq;
using DungeonGO2.Battle;
using DungeonGO2.Battle.Relics;
using DungeonGO2.Run;

namespace DungeonGO2.Adventure
{
    /// <summary>가진 유물 하나와 그것을 얻은 순서(카드와 함께 센다)·방.</summary>
    public sealed class AdventureRelic
    {
        internal AdventureRelic(RelicDef relic, int order, int depth)
        {
            Relic = relic;
            Order = order;
            Depth = depth;
        }

        public RelicDef Relic { get; }
        public int Order { get; }
        public int Depth { get; }
    }

    /// <summary>이벤트가 준 런 보정 하나와 얻은 순서·방.</summary>
    public sealed class AdventureModifier
    {
        internal AdventureModifier(StatChange change, int order, int depth)
        {
            Change = change;
            Order = order;
            Depth = depth;
        }

        public StatChange Change { get; }
        public int Order { get; }
        public int Depth { get; }
    }

    /// <summary>
    /// 얻은 것 기록을 처음부터 차례로 얹은 결과: 가진 카드, 유물, 이벤트 보정과 다음 얻은 순서. 기록이 유일한 출처다.
    /// 카드·유물·보정은 한 줄로 얻은 순서를 센다. 그 순서가 같은 출처(Run) 안의 패시브 발동 순서와 보정 번호다(12-1 규칙 2-2).
    /// </summary>
    public sealed class AdventureHand
    {
        private AdventureHand(IReadOnlyList<OwnedAugment> owned, IReadOnlyList<AdventureRelic> relics, IReadOnlyList<AdventureModifier> modifiers, int nextOrder, int offerCount)
        {
            Owned = owned;
            Relics = relics;
            Modifiers = modifiers;
            NextOrder = nextOrder;
            OfferCount = offerCount;
        }

        public static AdventureHand Empty { get; } = new AdventureHand(Array.Empty<OwnedAugment>(), Array.Empty<AdventureRelic>(), Array.Empty<AdventureModifier>(), 0, 0);

        public IReadOnlyList<OwnedAugment> Owned { get; }
        public IReadOnlyList<AdventureRelic> Relics { get; }
        public IReadOnlyList<AdventureModifier> Modifiers { get; }
        public int NextOrder { get; }
        /// <summary>지금까지 뜬 3택의 수(건너뛰기 포함). 다음 3택의 번호다.</summary>
        public int OfferCount { get; }

        /// <summary>
        /// 기록을 처음부터 얹는다. strict 면 카드가 그때의 후보에서 왔는지, 유물이 겹치지 않는지 본다(저장한 상태를 이을 때).
        /// 맞지 않으면 ArgumentException 이다.
        /// </summary>
        public static AdventureHand Build(AdventureData data, AugmentRules rules, IEnumerable<AdventureGain> gains, bool strict)
        {
            var hand = Empty;
            foreach (var gain in gains) hand = hand.Add(data, rules, gain, strict);
            return hand;
        }

        /// <summary>기록 하나를 얹은 새 결과.</summary>
        public AdventureHand Add(AdventureData data, AugmentRules rules, AdventureGain gain, bool strict)
        {
            switch (gain.Kind)
            {
                case AdventureGainKind.Card:
                {
                    var (owned, nextOrder) = strict ? rules.Replay(Owned, NextOrder, gain.AugmentId, gain.ReplacedId) : rules.Apply(Owned, NextOrder, gain.AugmentId, gain.ReplacedId);
                    return new AdventureHand(owned.AsReadOnly(), Relics, Modifiers, nextOrder, OfferCount + 1);
                }
                case AdventureGainKind.Train:
                    return new AdventureHand(rules.Train(Owned, gain.Order).AsReadOnly(), Relics, Modifiers, NextOrder, OfferCount);
                case AdventureGainKind.Relic:
                {
                    var relic = data.Relics[gain.RelicId];
                    if (Relics.Any(own => own.Relic.Id == relic.Id)) throw new ArgumentException("relic " + relic.Id + " is already owned");
                    return new AdventureHand(Owned, Relics.Append(new AdventureRelic(relic, NextOrder, gain.Depth)).ToList().AsReadOnly(), Modifiers, NextOrder + 1, OfferCount);
                }
                default:
                    return new AdventureHand(Owned, Relics, Modifiers.Append(new AdventureModifier(gain.Change, NextOrder, gain.Depth)).ToList().AsReadOnly(), NextOrder + 1, OfferCount);
            }
        }

        /// <summary>
        /// 판에 넣을 런 스킬. 능동 스킬은 칸 순서로 먼저, 그다음 카드와 유물의 패시브를 얻은 순서로 둔다.
        /// 전투는 같은 출처 안에서 넣은 순서대로 칸을 주고 패시브를 발동한다.
        /// </summary>
        public List<SkillSetup> Skills(AugmentRules rules)
        {
            var actives = rules.Skills(Owned.Where(card => card.SlotIndex.HasValue));
            var passives = Owned.Where(card => !card.SlotIndex.HasValue && rules.Catalog[card.AugmentId].IsSkill)
                .Select(card => new RunGain(card.Order, new[] { new SkillSetup(rules.SkillOf(card), SkillSource.Run) }))
                .Concat(Relics.Select(own => new RunGain(own.Order, own.Relic.RunSkills())));
            return actives.Concat(RelicEffects.RunSkillsInOrder(passives)).ToList();
        }

        /// <summary>판에 넣을 런 보정: 스탯 카드, 유물, 이벤트. 번호는 얻은 순서다.</summary>
        public List<StatModifier> RunModifiers(AugmentRules rules) =>
            rules.Modifiers(Owned)
                .Concat(Relics.SelectMany(own => own.Relic.RunModifiers(own.Order)))
                .Concat(Modifiers.Select(own => new StatModifier(own.Change.Stat, own.Change.Kind, own.Change.Value, new StatSource(StatSourceKind.Run, own.Order))))
                .OrderBy(modifier => modifier.Source.Id)
                .ToList();
    }
}
