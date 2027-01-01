using System;
using System.Collections.Generic;
using System.Linq;
using DungeonGO2.Battle;

namespace DungeonGO2.Run
{
    /// <summary>
    /// 런 하나의 창구. 지금 낼 수 있는 선택(<see cref="Choices"/>)을 보고, 하나를 넣으면(<see cref="Submit"/>) 다음 상태가 된다.
    /// 전투는 부르는 쪽이 <see cref="PrepareBattle"/> 로 받은 판을 돌리고 <see cref="FinishBattle"/> 로 결과를 넣는다.
    /// 입력은 런 시드와 선택뿐이고, 같은 입력이면 언제나 같은 결과다.
    /// </summary>
    public sealed class RunSession
    {
        private readonly RunData _data;
        private RunState _state;

        /// <summary>새 런. 런 카드 없이 시작 플레이어의 최대 HP 로 시작한다(규칙 9-1, 11 규칙 3-1).</summary>
        public RunSession(RunData data, int runSeed)
        {
            _data = data ?? throw new ArgumentException("data is null");
            var maxHp = MaxHpOf(Enumerable.Empty<OwnedAugment>());
            _state = new RunState(runSeed, RunPhase.Battle, 0, maxHp, maxHp, 0, Enumerable.Empty<OwnedAugment>(), null, null, Enumerable.Empty<RunPick>());
        }

        private RunSession(RunData data, RunState state)
        {
            _data = data;
            _state = state;
        }

        /// <summary>저장한 상태에서 잇는다. 떠 있던 3택은 다시 뽑지 않고 저장한 것을 쓴다(규칙 4-9).</summary>
        public static RunSession Restore(RunData data, RunState state)
        {
            if (data == null) throw new ArgumentException("data is null");
            if (state == null) throw new ArgumentException("state is null");
            Check(data, state);
            return new RunSession(data, state);
        }

        public RunData Data => _data;
        public RunState State => _state;
        public RunPhase Phase => _state.Phase;
        public bool IsOver => Phase == RunPhase.Won || Phase == RunPhase.Lost;
        public AugmentOffer Offer => _state.Offer;
        public IReadOnlyList<OwnedAugment> Owned => _state.Owned;
        /// <summary>3택에서 한 일. 런 결과 화면에 보여 줄 얻은 카드 목록이다(규칙 9-2).</summary>
        public IReadOnlyList<RunPick> Picks => _state.Picks;
        private AugmentConfig Config => _data.Catalog.Config;

        /// <summary>지금 낼 수 있는 선택. 판을 싸울 차례와 끝난 런에는 없다.</summary>
        public IReadOnlyList<RunChoice> Choices()
        {
            switch (Phase)
            {
                case RunPhase.Offer:
                    return Enumerable.Range(0, Offer.AugmentIds.Count).Select(RunChoice.Pick).Append(RunChoice.Skip).ToList();
                case RunPhase.Replace:
                    // 잠긴 칸은 고를 수 없다(규칙 6-2). 런 칸은 늘 차 있으므로 런 칸 모두다.
                    return RunSlots().Select(RunChoice.Replace).Append(RunChoice.Cancel).ToList();
                default:
                    return Array.Empty<RunChoice>();
            }
        }

        /// <summary>
        /// 싸울 판을 그 판의 전투 시드로 만든다. 플레이어는 시작 플레이어에 런 카드의 스킬과 보정을 입힌 것이다(규칙 1-3).
        /// 능동 스킬은 칸 순서로, 패시브는 얻은 순서로 넣는다. 전투는 같은 출처 안에서 넣은 순서대로 칸을 주므로 런이 정한 칸과 같다.
        /// </summary>
        public BattleSetup PrepareBattle()
        {
            if (Phase != RunPhase.Battle) throw new InvalidOperationException("the run is not waiting for a battle");
            var setup = _data.Battle(_state.BattleIndex, RunSeeds.Battle(_state.RunSeed, _state.BattleIndex));
            Equip(setup.Player, _state.Owned);
            return setup;
        }

        /// <summary>
        /// 판의 결과를 넣는다. hpLeft 는 전투가 끝났을 때 플레이어의 HP 다. 이기면 최대 HP 의 일부를 회복하고(11 규칙 3-3),
        /// 마지막 판이 아니면 3택을 뽑는다(규칙 1-1). 지면 런이 끝난다.
        /// </summary>
        public void FinishBattle(Result result, int hpLeft)
        {
            if (Phase != RunPhase.Battle) throw new InvalidOperationException("the run is not waiting for a battle");
            if (result != Result.Win && result != Result.Lose) throw new ArgumentException("result must be Win or Lose");
            if (hpLeft < 0) throw new ArgumentException("hpLeft is negative");

            var s = _state;
            if (result == Result.Lose)
            {
                End(RunPhase.Lost, 0);
                return;
            }

            if (hpLeft == 0) throw new ArgumentException("a won battle leaves the player alive");
            var hp = (int)Math.Min(s.MaxHp, (long)Math.Min(hpLeft, s.MaxHp) + (long)s.MaxHp * _data.Plan.WinHealPercent / 100);
            if (s.BattleIndex == _data.BattleCount - 1)
            {
                End(RunPhase.Won, hp);
                return;
            }

            var offer = Draw(s.BattleIndex, s.Owned, _data.GuaranteesRare(s.BattleIndex));
            _state = With(RunPhase.Offer, hp: hp, offer: offer);
        }

        /// <summary>
        /// 런을 포기한다. 끝나지 않은 런이면 어느 차례에서든 진 런으로 끝나고, 떠 있던 3택과 교체는 버린다(규칙 9-1 의 "포기하든").
        /// 이미 끝난 런이면 아무것도 바꾸지 않고 false 다.
        /// </summary>
        public bool Abandon()
        {
            if (IsOver) return false;
            End(RunPhase.Lost, 0);
            return true;
        }

        /// <summary>런을 끝낸다. 런에서 얻은 카드와 그 보정은 모두 사라지고, 얻은 기록(Picks)만 남는다(규칙 9).</summary>
        private void End(RunPhase phase, int hp)
        {
            var s = _state;
            var maxHp = MaxHpOf(Enumerable.Empty<OwnedAugment>());
            _state = new RunState(s.RunSeed, phase, s.BattleIndex, Math.Min(hp, maxHp), maxHp, s.NextOrder, Enumerable.Empty<OwnedAugment>(), null, null, s.Picks);
        }

        /// <summary>선택을 넣는다. 지금 낼 수 없는 선택이면 아무것도 바꾸지 않고 false 다.</summary>
        public bool Submit(RunChoice choice)
        {
            if (!Choices().Contains(choice)) return false;

            var s = _state;
            switch (choice.Kind)
            {
                case RunChoiceKind.Skip:
                    // 보상 없이 다음 판으로 간다(규칙 7-1).
                    Advance(s.Owned, s.NextOrder, new RunPick(s.Offer.OfferIndex, null, 0, null));
                    return true;
                case RunChoiceKind.Cancel:
                    // 카드는 그대로 3택으로 돌아간다(규칙 6-4).
                    _state = With(RunPhase.Offer, offer: s.Offer);
                    return true;
                case RunChoiceKind.Replace:
                    Replace(s.PendingPick.Value, choice.Index);
                    return true;
                default:
                    Pick(choice.Index);
                    return true;
            }
        }

        /// <summary>3택의 한 자리를 고른다. 가진 카드면 레벨업이나 진화, 새 능동 스킬은 빈칸에, 빈칸이 없으면 교체를 기다린다.</summary>
        private void Pick(int offerSlot)
        {
            var s = _state;
            var id = s.Offer.AugmentIds[offerSlot];
            var card = _data.Catalog[id];
            var mine = s.Owned.FirstOrDefault(owned => owned.AugmentId == id);
            if (mine != null)
            {
                // 같은 카드를 다시 고르면 레벨이 오르고, 진화 레벨이면 진화한 스킬로 바뀐다. 칸과 얻은 순서는 그대로다(규칙 5, 6-5).
                // 스탯 카드는 같은 보정을 한 벌 더 쌓는다(규칙 2).
                var up = mine.LevelUp();
                Advance(s.Owned.Select(owned => owned == mine ? up : owned).ToList(), s.NextOrder, new RunPick(s.Offer.OfferIndex, id, up.Level, null));
                return;
            }

            int? slot = null;
            if (card.Kind == AugmentKind.ActiveSkill)
            {
                // 번호가 가장 작은 빈 런 칸에 넣는다(규칙 6-1). 없으면 버릴 칸을 고를 때까지 기다린다(규칙 6-2).
                var empty = RunSlots().Where(candidate => s.Owned.All(owned => owned.SlotIndex != candidate)).ToList();
                if (empty.Count == 0)
                {
                    _state = With(RunPhase.Replace, offer: s.Offer, pendingPick: offerSlot);
                    return;
                }

                slot = empty.Min();
            }

            var added = new OwnedAugment(id, 1, s.NextOrder, slot);
            Advance(s.Owned.Append(added).ToList(), s.NextOrder + 1, new RunPick(s.Offer.OfferIndex, id, 1, null));
        }

        /// <summary>칸의 스킬을 버리고 기다리던 카드를 레벨 1 로 그 칸에 넣는다. 버린 카드는 레벨까지 사라진다(규칙 6-3).</summary>
        private void Replace(int offerSlot, int skillSlot)
        {
            var s = _state;
            var id = s.Offer.AugmentIds[offerSlot];
            var dropped = s.Owned.Single(owned => owned.SlotIndex == skillSlot);
            var added = new OwnedAugment(id, 1, s.NextOrder, skillSlot);
            var owned = s.Owned.Where(other => other != dropped).Append(added).ToList();
            Advance(owned, s.NextOrder + 1, new RunPick(s.Offer.OfferIndex, id, 1, dropped.AugmentId));
        }

        /// <summary>카드를 반영하고 다음 판으로 간다. 카드로 최대 HP 가 늘면 늘어난 만큼 지금 HP 도 오른다(11 규칙 3-5).</summary>
        private void Advance(IReadOnlyList<OwnedAugment> owned, int nextOrder, RunPick pick)
        {
            var s = _state;
            var maxHp = MaxHpOf(owned);
            var hp = Math.Max(1, Math.Min(maxHp, s.Hp + Math.Max(0, maxHp - s.MaxHp)));
            _state = new RunState(s.RunSeed, RunPhase.Battle, s.BattleIndex + 1, hp, maxHp, nextOrder, owned, null, null, s.Picks.Append(pick));
        }

        private RunState With(RunPhase phase, int? hp = null, AugmentOffer offer = null, int? pendingPick = null)
        {
            var s = _state;
            return new RunState(s.RunSeed, phase, s.BattleIndex, hp ?? s.Hp, s.MaxHp, s.NextOrder, s.Owned, offer, pendingPick, s.Picks);
        }

        /// <summary>
        /// 3택 하나를 뽑는다. 후보는 진화한 카드와 이미 가진 캐릭터·무기 스킬의 카드를 뺀 것이다(규칙 4-1).
        /// 난수는 (런 시드, 3택 번호)의 줄기라 전투의 난수 사용과 무관하다(규칙 4-8).
        /// </summary>
        private AugmentOffer Draw(int offerIndex, IReadOnlyList<OwnedAugment> owned, bool guaranteeRare) =>
            AugmentDraw.Draw(Config, Candidates(_data, owned), offerIndex, RunSeeds.Offer(_state.RunSeed, offerIndex), NeedsActive(_data, owned), guaranteeRare);

        /// <summary>뽑기 후보. 진화한 카드와, 캐릭터·무기가 가진 스킬의 카드를 뺀다(규칙 4-1, 5-6). 카드 묶음의 순서다.</summary>
        private static List<AugmentDef> Candidates(RunData data, IReadOnlyList<OwnedAugment> owned)
        {
            var maxLevel = data.Catalog.Config.MaxLevel;
            var evolved = new HashSet<string>(owned.Where(card => data.Catalog[card.AugmentId].IsSkill && card.Level >= maxLevel).Select(card => card.AugmentId));
            return data.Catalog.Augments
                .Where(card => !evolved.Contains(card.Id))
                .Where(card => !card.IsSkill || (!data.OwnSkillIds.Contains(card.Skill.Id) && !data.OwnSkillIds.Contains(card.EvolvedSkill.Id)))
                .ToList();
        }

        /// <summary>런 칸이 비어 있어 첫 장을 능동 스킬에서 뽑는가(규칙 4-4).</summary>
        private static bool NeedsActive(RunData data, IReadOnlyList<OwnedAugment> owned) => owned.Count(card => card.SlotIndex.HasValue) < data.RunSlotCount;

        /// <summary>진화한 스킬 카드인가. 스탯 카드는 진화하지 않는다.</summary>
        public bool IsEvolved(OwnedAugment owned) => _data.Catalog[owned.AugmentId].IsSkill && owned.Level >= Config.MaxLevel;

        /// <summary>런 칸의 번호. 잠긴 칸 뒤에 이어진다.</summary>
        private IEnumerable<int> RunSlots() => Enumerable.Range(SkillSlots.Count - _data.RunSlotCount, _data.RunSlotCount);

        private void Equip(UnitSetup player, IReadOnlyList<OwnedAugment> owned)
        {
            var skills = owned.Where(card => _data.Catalog[card.AugmentId].IsSkill)
                .OrderBy(card => card.SlotIndex.HasValue ? 0 : 1)
                .ThenBy(card => card.SlotIndex ?? 0)
                .ThenBy(card => card.Order);
            foreach (var card in skills)
            {
                var def = _data.Catalog[card.AugmentId];
                player.Skills.Add(new SkillSetup(IsEvolved(card) ? def.EvolvedSkill : def.Skill, SkillSource.Run));
            }

            player.Modifiers.AddRange(RunModifiers(_data, owned));
        }

        /// <summary>스탯 카드의 보정. 쌓인 수만큼 한 벌씩, 번호는 그 카드의 얻은 순서다.</summary>
        private static IEnumerable<StatModifier> RunModifiers(RunData data, IEnumerable<OwnedAugment> owned)
        {
            return owned.Where(card => data.Catalog[card.AugmentId].Kind == AugmentKind.Stat)
                .OrderBy(card => card.Order)
                .SelectMany(card => Enumerable.Repeat(data.Catalog[card.AugmentId].Modifiers, card.Level).SelectMany(changes => changes)
                    .Select(change => new StatModifier(change.Stat, change.Kind, change.Value, new StatSource(StatSourceKind.Run, card.Order))));
        }

        /// <summary>전투 밖의 최대 HP. 시작 플레이어의 기본값과 보정에 런 카드의 보정을 더한다.</summary>
        private int MaxHpOf(IEnumerable<OwnedAugment> owned) => MaxHpOf(_data, owned);

        private static int MaxHpOf(RunData data, IEnumerable<OwnedAugment> owned)
        {
            var player = data.StartPlayer;
            var sheet = new StatSheet(player.BaseStats, player.Modifiers.Concat(RunModifiers(data, owned)), data.StatLimits);
            return sheet.Final[StatType.Hp].Whole;
        }

        /// <summary>저장한 상태가 데이터와 맞는지 본다. 맞지 않는 상태로 이으면 다음 판이나 3택이 어긋난다.</summary>
        private static void Check(RunData data, RunState state)
        {
            if (!Enum.IsDefined(typeof(RunPhase), state.Phase)) throw new ArgumentException("phase is unknown");
            if (state.BattleIndex < 0 || state.BattleIndex >= data.BattleCount) throw new ArgumentException("battleIndex is out of range");
            if (state.Hp < 0 || state.Hp > state.MaxHp) throw new ArgumentException("hp is out of range");

            var waiting = state.Phase == RunPhase.Offer || state.Phase == RunPhase.Replace;
            if (waiting != (state.Offer != null)) throw new ArgumentException("offer is only for Offer and Replace");
            if ((state.Phase == RunPhase.Replace) != state.PendingPick.HasValue) throw new ArgumentException("pendingPick is only for Replace");
            if (state.Offer != null && state.Offer.AugmentIds.Any(id => !data.Catalog.Contains(id))) throw new ArgumentException("offer has an unknown augment");
            if (state.PendingPick < 0 || state.PendingPick >= state.Offer?.AugmentIds.Count) throw new ArgumentException("pendingPick is out of range");
            if (state.Phase == RunPhase.Won || state.Phase == RunPhase.Lost)
            {
                if (state.Owned.Count > 0) throw new ArgumentException("an ended run has no owned augment");
            }

            if (state.Phase == RunPhase.Won && (state.BattleIndex != data.BattleCount - 1 || state.Hp < 1)) throw new ArgumentException("a won run ends alive after the last battle");
            if (state.Picks.Count > state.BattleIndex + 1) throw new ArgumentException("picks has more offers than the battles won");
            foreach (var pick in state.Picks)
            {
                if (pick.AugmentId != null && !data.Catalog.Contains(pick.AugmentId)) throw new ArgumentException("picks has an unknown augment: " + pick.AugmentId);
                if (pick.ReplacedAugmentId != null && !data.Catalog.Contains(pick.ReplacedAugmentId)) throw new ArgumentException("picks has an unknown augment: " + pick.ReplacedAugmentId);
            }

            var ended = state.Phase == RunPhase.Won || state.Phase == RunPhase.Lost;
            if (!ended && state.Hp < 1) throw new ArgumentException("a running run has at least 1 hp");

            if (state.Offer != null)
            {
                // 마지막 판 뒤에는 3택이 뜨지 않는다(규칙 1-1). 3택 번호는 이긴 판의 번호이고, 장 수는 설정대로다.
                if (state.BattleIndex == data.BattleCount - 1) throw new ArgumentException("the last battle has no offer");
                if (state.Offer.OfferIndex != state.BattleIndex) throw new ArgumentException("offerIndex must be the battle index");
                if (state.Offer.AugmentIds.Count != data.Catalog.Config.Choices) throw new ArgumentException("offer must have " + data.Catalog.Config.Choices + " augments");

                // 3택은 뽑을 때와 같은 후보에서 왔어야 한다. 보유 카드는 3택이 뜬 뒤로 바뀌지 않으므로 지금 보유로 후보를 다시 구한다.
                var candidates = Candidates(data, state.Owned);
                var outside = state.Offer.AugmentIds.FirstOrDefault(id => candidates.All(card => card.Id != id));
                if (outside != null) throw new ArgumentException("offer has " + outside + ", which the draw does not offer (evolved, or a skill the player already has)");
                var cards = state.Offer.AugmentIds.Select(id => data.Catalog[id]).ToList();

                // 런 칸이 비었고 능동 후보가 있으면 능동 스킬이 한 장 있다(규칙 4-4).
                if (NeedsActive(data, state.Owned) && candidates.Any(card => card.Kind == AugmentKind.ActiveSkill) && cards.All(card => card.Kind != AugmentKind.ActiveSkill))
                {
                    throw new ArgumentException("offer needs an active skill while a run slot is empty");
                }

                // 희귀 보장은 엘리트·보스 판 뒤에 희귀 이상 후보가 있을 때 붙고, 붙었으면 희귀 이상이 있다(규칙 4-5).
                var guaranteed = data.GuaranteesRare(state.BattleIndex) && candidates.Any(card => card.Grade != AugmentGrade.Common);
                if (state.Offer.GuaranteeRare != guaranteed) throw new ArgumentException("offer guaranteeRare must be " + guaranteed.ToString().ToLowerInvariant());
                if (guaranteed && cards.All(card => card.Grade == AugmentGrade.Common)) throw new ArgumentException("offer guarantees a rare augment but has none");
            }

            var firstRunSlot = SkillSlots.Count - data.RunSlotCount;
            foreach (var owned in state.Owned)
            {
                if (!data.Catalog.Contains(owned.AugmentId)) throw new ArgumentException("owned has an unknown augment: " + owned.AugmentId);
                var card = data.Catalog[owned.AugmentId];
                if (card.IsSkill && owned.Level > data.Catalog.Config.MaxLevel) throw new ArgumentException("owned " + owned.AugmentId + " is past the evolving level");
                // 레벨은 3택마다 하나씩 오르므로 판 수를 넘지 못한다.
                if (owned.Level > data.BattleCount) throw new ArgumentException("owned " + owned.AugmentId + " has more levels than the run has offers");
                if (owned.SlotIndex.HasValue != (card.Kind == AugmentKind.ActiveSkill)) throw new ArgumentException("owned " + owned.AugmentId + " has a wrong slotIndex");
                if (owned.SlotIndex < firstRunSlot || owned.SlotIndex >= SkillSlots.Count) throw new ArgumentException("owned " + owned.AugmentId + " is not in a run slot");
                if (owned.Order >= state.NextOrder) throw new ArgumentException("owned " + owned.AugmentId + " has an order past nextOrder");
            }

            if (state.Owned.Select(owned => owned.AugmentId).Distinct().Count() != state.Owned.Count) throw new ArgumentException("owned has a duplicate augment");
            if (state.Owned.Select(owned => owned.Order).Distinct().Count() != state.Owned.Count) throw new ArgumentException("owned has a duplicate order");
            var slots = state.Owned.Where(owned => owned.SlotIndex.HasValue).Select(owned => owned.SlotIndex.Value).OrderBy(slot => slot).ToList();
            // 런 칸은 앞에서부터 빈틈 없이 찬다. 전투가 같은 칸을 주려면 그래야 한다.
            if (!slots.SequenceEqual(Enumerable.Range(firstRunSlot, slots.Count))) throw new ArgumentException("owned active skills must fill the run slots from the front");

            // 보유 카드를 모두 확인한 뒤에 최대 HP 를 다시 구한다.
            if (state.MaxHp != MaxHpOf(data, state.Owned)) throw new ArgumentException("maxHp does not match the owned augments");

            // 교체는 런 칸이 모두 찼을 때 가지지 않은 능동 스킬을 고른 경우에만 뜬다(규칙 6-2).
            if (state.Phase == RunPhase.Replace)
            {
                var pending = state.Offer.AugmentIds[state.PendingPick.Value];
                if (data.Catalog[pending].Kind != AugmentKind.ActiveSkill || state.Owned.Any(owned => owned.AugmentId == pending))
                {
                    throw new ArgumentException("pendingPick must be a new active skill");
                }

                if (slots.Count != data.RunSlotCount) throw new ArgumentException("Replace needs every run slot to be full");
            }
        }
    }
}
