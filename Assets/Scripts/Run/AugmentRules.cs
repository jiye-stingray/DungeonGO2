using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using DungeonGO2.Battle;
using DungeonGO2.Hero;

namespace DungeonGO2.Run
{
    /// <summary>
    /// 카드 규칙(기획서 10 규칙 4~6). 카드 묶음과, 캐릭터·무기가 이미 가진 스킬, 런에서 채우는 칸 수로 정해진다.
    /// 보유 카드를 받아 새 보유 카드를 돌려줄 뿐 아무것도 기억하지 않는다. 시험 런과 모험이 같이 쓴다.
    /// </summary>
    public sealed class AugmentRules
    {
        public AugmentRules(AugmentCatalog catalog, IEnumerable<string> ownSkillIds, int runSlotCount)
        {
            Catalog = catalog ?? throw new ArgumentException("catalog is null");
            OwnSkillIds = new ReadOnlyCollection<string>((ownSkillIds ?? throw new ArgumentException("ownSkillIds is null")).ToList());
            if (runSlotCount < 0 || runSlotCount > SkillSlots.Count) throw new ArgumentException("runSlotCount must be between 0 and " + SkillSlots.Count);
            RunSlotCount = runSlotCount;
        }

        /// <summary>캐릭터와 무기로 정한 카드 규칙. 둘이 가진 스킬을 주는 카드는 나오지 않고, 런 칸 수는 둘로 정해진다(08 규칙 2). weapon 은 없을 수 있다.</summary>
        public static AugmentRules For(AugmentCatalog catalog, CharacterDef character, SkillDef weapon) =>
            new AugmentRules(catalog, character.Skills.Select(skill => skill.Id).Concat(weapon == null ? new string[0] : new[] { weapon.Id }),
                PartyAssembler.RunSkillSlots(character, weapon != null));

        public AugmentCatalog Catalog { get; }
        /// <summary>캐릭터와 무기가 이미 가진 스킬. 이 스킬을 주는 카드는 나오지 않는다(규칙 4-1).</summary>
        public IReadOnlyCollection<string> OwnSkillIds { get; }
        /// <summary>런에서 채우는 능동 스킬 칸 수(08 규칙 2).</summary>
        public int RunSlotCount { get; }
        private AugmentConfig Config => Catalog.Config;

        /// <summary>런 칸의 번호. 잠긴 칸 뒤에 이어진다.</summary>
        public IEnumerable<int> RunSlots => Enumerable.Range(SkillSlots.Count - RunSlotCount, RunSlotCount);

        /// <summary>뽑기 후보. 진화한 카드와, 캐릭터·무기가 가진 스킬의 카드를 뺀다(규칙 4-1, 5-6). 카드 묶음의 순서다.</summary>
        public List<AugmentDef> Candidates(IReadOnlyList<OwnedAugment> owned)
        {
            var evolved = new HashSet<string>(owned.Where(IsEvolved).Select(card => card.AugmentId));
            return Catalog.Augments
                .Where(card => !evolved.Contains(card.Id))
                .Where(card => !card.IsSkill || (!OwnSkillIds.Contains(card.Skill.Id) && !OwnSkillIds.Contains(card.EvolvedSkill.Id)))
                .ToList();
        }

        /// <summary>런 칸이 비어 있어 첫 장을 능동 스킬에서 뽑는가(규칙 4-4).</summary>
        public bool NeedsActive(IReadOnlyList<OwnedAugment> owned) => owned.Count(card => card.SlotIndex.HasValue) < RunSlotCount;

        /// <summary>3택 하나를 뽑는다. 후보는 <see cref="Candidates"/> 이고 난수는 부르는 쪽이 3택 번호로 나눠 준다(규칙 4-8).</summary>
        public AugmentOffer Draw(int offerIndex, BattleRandom random, IReadOnlyList<OwnedAugment> owned, bool guaranteeRare) =>
            AugmentDraw.Draw(Config, Candidates(owned), offerIndex, random, NeedsActive(owned), guaranteeRare);

        /// <summary>보유 카드가 owned 일 때 id 카드를 고르면 무엇이 되나. 미리보기와 고르기가 같이 쓴다.</summary>
        public OfferCard Outcome(IReadOnlyList<OwnedAugment> owned, string id)
        {
            var card = Catalog[id];
            var mine = owned.FirstOrDefault(entry => entry.AugmentId == id);
            var level = mine?.Level ?? 0;
            var isNewActive = card.Kind == AugmentKind.ActiveSkill && mine == null;
            var slot = card.Kind != AugmentKind.ActiveSkill ? null : mine != null ? mine.SlotIndex : FirstEmptySlot(owned);
            return new OfferCard(card, level, level + 1, IsEvolved(id, level + 1), slot, isNewActive && slot == null);
        }

        /// <summary>
        /// 3택에서 고른 것 하나를 보유 카드에 얹는다. 고르기와 저장한 상태의 확인이 같이 쓴다. 건너뛰기는 id 가 null 이다.
        /// 가진 카드는 레벨이 오르고 칸과 얻은 순서가 그대로다(규칙 5, 6-5, 스탯 카드는 보정이 한 벌 더 쌓인다).
        /// 새 능동 스킬은 번호가 가장 작은 빈 런 칸에 들고(규칙 6-1), 칸이 모두 찼을 때만 replaced 의 칸을 받는다(규칙 6-2, 6-3).
        /// </summary>
        public (List<OwnedAugment> Owned, int NextOrder) Apply(IReadOnlyList<OwnedAugment> owned, int nextOrder, string id, string replaced)
        {
            var mine = owned.FirstOrDefault(card => card.AugmentId == id);
            var isNewActive = id != null && mine == null && Catalog[id].Kind == AugmentKind.ActiveSkill;
            var empty = FirstEmptySlot(owned);
            if (replaced != null && (!isNewActive || empty != null)) throw new ArgumentException("only a new active skill replaces, and only when every run slot is full");
            if (id == null) return (owned.ToList(), nextOrder);
            if (mine != null) return (owned.Select(card => card == mine ? card.LevelUp() : card).ToList(), nextOrder);
            if (!isNewActive) return (owned.Append(new OwnedAugment(id, 1, nextOrder, null)).ToList(), nextOrder + 1);
            if (replaced == null)
            {
                if (empty == null) throw new ArgumentException("every run slot is full, a new active skill replaces one");
                return (owned.Append(new OwnedAugment(id, 1, nextOrder, empty)).ToList(), nextOrder + 1);
            }

            var dropped = owned.FirstOrDefault(card => card.AugmentId == replaced && card.SlotIndex.HasValue) ?? throw new ArgumentException("replaced " + replaced + " is not an owned active skill");
            return (owned.Where(card => card != dropped).Append(new OwnedAugment(id, 1, nextOrder, dropped.SlotIndex)).ToList(), nextOrder + 1);
        }

        /// <summary>
        /// 고른 기록 하나가 그때의 후보에서 온 것인지 보고 얹는다. 건너뛰기(id null)도 된다. 맞지 않으면 ArgumentException 이다.
        /// 저장한 상태를 이을 때 기록을 처음부터 다시 얹는 데 쓴다.
        /// </summary>
        public (List<OwnedAugment> Owned, int NextOrder) Replay(IReadOnlyList<OwnedAugment> owned, int nextOrder, string id, string replaced)
        {
            if (id != null && Candidates(owned).All(card => card.Id != id)) throw new ArgumentException("the draw does not offer " + id);
            return Apply(owned, nextOrder, id, replaced);
        }

        /// <summary>번호가 가장 작은 빈 런 칸. 모두 찼으면 null 이다.</summary>
        public int? FirstEmptySlot(IReadOnlyList<OwnedAugment> owned) =>
            RunSlots.Where(slot => owned.All(card => card.SlotIndex != slot)).Select(slot => (int?)slot).FirstOrDefault();

        /// <summary>그 레벨의 카드가 진화한 스킬 카드인가. 스탯 카드는 진화하지 않는다.</summary>
        public bool IsEvolved(string id, int level) => Catalog[id].IsSkill && level >= Config.MaxLevel;

        public bool IsEvolved(OwnedAugment owned) => IsEvolved(owned.AugmentId, owned.Level);

        /// <summary>보유 카드가 판에서 쓰는 스킬. 진화했으면 진화 스킬, 아니면 카드 레벨의 스킬이다. 스탯 카드는 null 이다(규칙 5-2, 5-4).</summary>
        public SkillDef SkillOf(OwnedAugment owned)
        {
            var def = Catalog[owned.AugmentId];
            if (!def.IsSkill) return null;
            return IsEvolved(owned) ? def.EvolvedSkill : def.Skill.AtLevel(owned.Level);
        }

        /// <summary>
        /// 보유 카드의 런 스킬. 능동 스킬은 칸 순서로, 패시브는 얻은 순서로다. 전투는 같은 출처 안에서 넣은 순서대로 칸을 주므로 런이 정한 칸과 같다.
        /// </summary>
        public IEnumerable<SkillSetup> Skills(IEnumerable<OwnedAugment> owned) =>
            owned.Where(card => Catalog[card.AugmentId].IsSkill)
                .OrderBy(card => card.SlotIndex.HasValue ? 0 : 1)
                .ThenBy(card => card.SlotIndex ?? 0)
                .ThenBy(card => card.Order)
                .Select(card => new SkillSetup(SkillOf(card), SkillSource.Run));

        /// <summary>스탯 카드의 보정. 쌓인 수만큼 한 벌씩, 번호는 그 카드의 얻은 순서다.</summary>
        public IEnumerable<StatModifier> Modifiers(IEnumerable<OwnedAugment> owned)
        {
            return owned.Where(card => Catalog[card.AugmentId].Kind == AugmentKind.Stat)
                .OrderBy(card => card.Order)
                .SelectMany(card => Enumerable.Repeat(Catalog[card.AugmentId].Modifiers, card.Level).SelectMany(changes => changes)
                    .Select(change => new StatModifier(change.Stat, change.Kind, change.Value, new StatSource(StatSourceKind.Run, card.Order))));
        }

        /// <summary>쉼터에서 단련할 수 있는가(11 규칙 8-2). 런에서 얻은 능동 스킬과 패시브 중 진화하지 않은 것이다.</summary>
        public bool CanTrain(OwnedAugment owned) => owned != null && Catalog[owned.AugmentId].IsSkill && !IsEvolved(owned);

        /// <summary>얻은 순서 order 인 카드의 레벨을 하나 올린다. 진화 전 레벨에서 올리면 진화한다. 단련할 수 없는 카드면 ArgumentException 이다.</summary>
        public List<OwnedAugment> Train(IReadOnlyList<OwnedAugment> owned, int order)
        {
            var card = owned.FirstOrDefault(entry => entry.Order == order) ?? throw new ArgumentException("no owned augment has order " + order);
            if (!CanTrain(card)) throw new ArgumentException(card.AugmentId + " cannot be trained (a stat card or already evolved)");
            return owned.Select(entry => entry == card ? entry.LevelUp() : entry).ToList();
        }

        /// <summary>
        /// 떠 있는 3택이 지금 보유로 뽑을 수 있는 모양인지 본다. 보유 카드는 3택이 뜬 뒤로 바뀌지 않으므로 지금 보유로 후보를 다시 구한다.
        /// rareBattle 은 엘리트·보스를 이긴 뒤의 3택인지다. 맞지 않으면 ArgumentException 이다.
        /// </summary>
        public void CheckOffer(AugmentOffer offer, IReadOnlyList<OwnedAugment> owned, bool rareBattle)
        {
            if (offer.AugmentIds.Any(id => !Catalog.Contains(id))) throw new ArgumentException("offer has an unknown augment");
            if (offer.AugmentIds.Count != Config.Choices) throw new ArgumentException("offer must have " + Config.Choices + " augments");

            var candidates = Candidates(owned);
            var outside = offer.AugmentIds.FirstOrDefault(id => candidates.All(card => card.Id != id));
            if (outside != null) throw new ArgumentException("offer has " + outside + ", which the draw does not offer (evolved, or a skill the player already has)");
            var cards = offer.AugmentIds.Select(id => Catalog[id]).ToList();

            // 런 칸이 비었고 능동 후보가 있으면 능동 스킬이 한 장 있다(규칙 4-4).
            if (NeedsActive(owned) && candidates.Any(card => card.Kind == AugmentKind.ActiveSkill) && cards.All(card => card.Kind != AugmentKind.ActiveSkill))
            {
                throw new ArgumentException("offer needs an active skill while a run slot is empty");
            }

            // 희귀 보장은 엘리트·보스 판 뒤에 다시 뽑을 희귀 이상 후보가 있을 때 붙고, 붙었으면 희귀 이상이 있다(규칙 4-5).
            var guaranteed = rareBattle && AugmentDraw.RarePool(Config, candidates, NeedsActive(owned)).Count > 0;
            if (offer.GuaranteeRare != guaranteed) throw new ArgumentException("offer guaranteeRare must be " + guaranteed.ToString().ToLowerInvariant());
            if (guaranteed && cards.All(card => card.Grade == AugmentGrade.Common)) throw new ArgumentException("offer guarantees a rare augment but has none");
        }

        /// <summary>교체 차례의 기다리는 카드가 맞는지 본다. 교체는 런 칸이 모두 찼을 때 가지지 않은 능동 스킬을 고른 경우에만 뜬다(규칙 6-2).</summary>
        public void CheckReplace(AugmentOffer offer, int pendingPick, IReadOnlyList<OwnedAugment> owned)
        {
            if (pendingPick < 0 || pendingPick >= offer.AugmentIds.Count) throw new ArgumentException("pendingPick is out of range");
            var pending = offer.AugmentIds[pendingPick];
            if (Catalog[pending].Kind != AugmentKind.ActiveSkill || owned.Any(card => card.AugmentId == pending))
            {
                throw new ArgumentException("pendingPick must be a new active skill");
            }

            if (FirstEmptySlot(owned) != null) throw new ArgumentException("Replace needs every run slot to be full");
        }
    }
}
