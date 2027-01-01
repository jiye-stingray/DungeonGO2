using System;
using System.Collections.Generic;
using System.Linq;
using DungeonGO2.Battle;
using DungeonGO2.Hero;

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
                    return RunSlots(_data).Select(RunChoice.Replace).Append(RunChoice.Cancel).ToList();
                default:
                    return Array.Empty<RunChoice>();
            }
        }

        /// <summary>
        /// 3택의 한 자리를 고르면 무엇이 되는지. 3택과 교체 차례에만 있다. 고르기(<see cref="Submit"/>)와 같은 규칙으로 정한다.
        /// </summary>
        public OfferCard Preview(int offerSlot)
        {
            if (Phase != RunPhase.Offer && Phase != RunPhase.Replace) throw new InvalidOperationException("no offer is open");
            if (offerSlot < 0 || offerSlot >= Offer.AugmentIds.Count) throw new ArgumentOutOfRangeException(nameof(offerSlot));
            return Outcome(_data, _state.Owned, Offer.AugmentIds[offerSlot]);
        }

        /// <summary>보유 카드가 owned 일 때 id 카드를 고르면 무엇이 되나. 미리보기와 고르기가 같이 쓴다.</summary>
        private static OfferCard Outcome(RunData data, IReadOnlyList<OwnedAugment> owned, string id)
        {
            var card = data.Catalog[id];
            var mine = owned.FirstOrDefault(entry => entry.AugmentId == id);
            var level = mine?.Level ?? 0;
            var isNewActive = card.Kind == AugmentKind.ActiveSkill && mine == null;
            var slot = card.Kind != AugmentKind.ActiveSkill ? null : mine != null ? mine.SlotIndex : FirstEmptySlot(data, owned);
            return new OfferCard(card, level, level + 1, EvolvedAt(data, id, level + 1), slot, isNewActive && slot == null);
        }

        /// <summary>
        /// 다음에 싸울 판을 지금 가진 카드와 런의 HP 로 만든 것. 화면이 스킬 칸과 패시브 줄을 그릴 때 본다. 난수를 쓰지 않으므로 시드는 0 이다.
        /// 끝난 런은 카드가 없으므로 마지막 판의 시작 플레이어다.
        /// </summary>
        public BattleSetup PreviewBattle()
        {
            var next = Phase == RunPhase.Offer || Phase == RunPhase.Replace ? _state.BattleIndex + 1 : _state.BattleIndex;
            // 진 런은 HP 가 0 이라 시작 플레이어의 HP 를 둔다.
            return AssembleParty(_state.Owned, _state.Hp > 0 ? _state.Hp : (int?)null).ApplyTo(_data.Enemies(next, 0));
        }

        /// <summary>
        /// 싸울 판을 그 판의 전투 시드로 만든다. 플레이어는 시작 플레이어에 런 카드의 스킬과 보정을 입힌 것이다(규칙 1-3).
        /// 능동 스킬은 칸 순서로, 패시브는 얻은 순서로 넣는다. 전투는 같은 출처 안에서 넣은 순서대로 칸을 주므로 런이 정한 칸과 같다.
        /// </summary>
        public BattleSetup PrepareBattle()
        {
            if (Phase != RunPhase.Battle) throw new InvalidOperationException("the run is not waiting for a battle");
            // 지난 판이 끝난 HP 로 시작한다(11 규칙 3). 최대 HP 는 런 카드까지 든 값이라 런이 센 HP 는 그 안에 있다.
            return AssembleParty(_state.Owned, _state.Hp).ApplyTo(_data.Enemies(_state.BattleIndex, RunSeeds.Battle(_state.RunSeed, _state.BattleIndex)));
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

        /// <summary>3택의 한 자리를 고른다. 가진 카드면 레벨업이나 진화, 새 능동 스킬은 빈칸에, 빈칸이 없으면 교체를 기다린다(규칙 6-2).</summary>
        private void Pick(int offerSlot)
        {
            var s = _state;
            var id = s.Offer.AugmentIds[offerSlot];
            if (Outcome(_data, s.Owned, id).NeedsReplace)
            {
                _state = With(RunPhase.Replace, offer: s.Offer, pendingPick: offerSlot);
                return;
            }

            Take(id, null);
        }

        /// <summary>칸의 스킬을 버리고 기다리던 카드를 레벨 1 로 그 칸에 넣는다. 버린 카드는 레벨까지 사라진다(규칙 6-3).</summary>
        private void Replace(int offerSlot, int skillSlot)
        {
            var s = _state;
            Take(s.Offer.AugmentIds[offerSlot], s.Owned.Single(owned => owned.SlotIndex == skillSlot).AugmentId);
        }

        private void Take(string id, string replaced)
        {
            var s = _state;
            var (owned, nextOrder) = Apply(_data, s.Owned, s.NextOrder, id, replaced);
            Advance(owned, nextOrder, new RunPick(s.Offer.OfferIndex, id, owned.Single(card => card.AugmentId == id).Level, replaced));
        }

        /// <summary>
        /// 3택에서 고른 것 하나를 보유 카드에 얹는다. 고르기와 저장한 상태의 확인이 같이 쓴다. 건너뛰기는 id 가 null 이다.
        /// 가진 카드는 레벨이 오르고 칸과 얻은 순서가 그대로다(규칙 5, 6-5, 스탯 카드는 보정이 한 벌 더 쌓인다).
        /// 새 능동 스킬은 번호가 가장 작은 빈 런 칸에 들고(규칙 6-1), 칸이 모두 찼을 때만 replaced 의 칸을 받는다(규칙 6-2, 6-3).
        /// </summary>
        private static (List<OwnedAugment> Owned, int NextOrder) Apply(RunData data, IReadOnlyList<OwnedAugment> owned, int nextOrder, string id, string replaced)
        {
            var mine = owned.FirstOrDefault(card => card.AugmentId == id);
            var isNewActive = id != null && mine == null && data.Catalog[id].Kind == AugmentKind.ActiveSkill;
            var empty = FirstEmptySlot(data, owned);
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

        /// <summary>번호가 가장 작은 빈 런 칸. 모두 찼으면 null 이다.</summary>
        private static int? FirstEmptySlot(RunData data, IReadOnlyList<OwnedAugment> owned) =>
            RunSlots(data).Where(slot => owned.All(card => card.SlotIndex != slot)).Select(slot => (int?)slot).FirstOrDefault();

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
            var evolved = new HashSet<string>(owned.Where(card => EvolvedAt(data, card.AugmentId, card.Level)).Select(card => card.AugmentId));
            return data.Catalog.Augments
                .Where(card => !evolved.Contains(card.Id))
                .Where(card => !card.IsSkill || (!data.OwnSkillIds.Contains(card.Skill.Id) && !data.OwnSkillIds.Contains(card.EvolvedSkill.Id)))
                .ToList();
        }

        /// <summary>런 칸이 비어 있어 첫 장을 능동 스킬에서 뽑는가(규칙 4-4).</summary>
        private static bool NeedsActive(RunData data, IReadOnlyList<OwnedAugment> owned) => owned.Count(card => card.SlotIndex.HasValue) < data.RunSlotCount;

        /// <summary>진화한 스킬 카드인가. 스탯 카드는 진화하지 않는다.</summary>
        public bool IsEvolved(OwnedAugment owned) => EvolvedAt(_data, owned.AugmentId, owned.Level);

        /// <summary>그 고르기로 카드가 진화했나. 건너뛰기는 아니다.</summary>
        public bool IsEvolved(RunPick pick) => pick.AugmentId != null && EvolvedAt(_data, pick.AugmentId, pick.Level);

        /// <summary>보유 카드가 판에서 쓰는 스킬. 진화했으면 진화 스킬, 아니면 카드 레벨의 스킬이다. 스탯 카드는 null 이다(규칙 5-2, 5-4).</summary>
        public SkillDef SkillOf(OwnedAugment owned)
        {
            var def = _data.Catalog[owned.AugmentId];
            if (!def.IsSkill) return null;
            return IsEvolved(owned) ? def.EvolvedSkill : def.Skill.AtLevel(owned.Level);
        }

        private static bool EvolvedAt(RunData data, string id, int level) => data.Catalog[id].IsSkill && level >= data.Catalog.Config.MaxLevel;

        /// <summary>런 칸의 번호. 잠긴 칸 뒤에 이어진다.</summary>
        private static IEnumerable<int> RunSlots(RunData data) => Enumerable.Range(SkillSlots.Count - data.RunSlotCount, data.RunSlotCount);

        /// <summary>시작 구성에 런 카드의 스킬·보정과 시작 HP 를 넣어 조립한 파티(08 조립).</summary>
        private Party AssembleParty(IReadOnlyList<OwnedAugment> owned, int? startHp)
        {
            var loadout = _data.StartLoadout();
            loadout.RunSkills = owned.Where(card => _data.Catalog[card.AugmentId].IsSkill)
                .OrderBy(card => card.SlotIndex.HasValue ? 0 : 1)
                .ThenBy(card => card.SlotIndex ?? 0)
                .ThenBy(card => card.Order)
                .Select(card => new SkillSetup(SkillOf(card), SkillSource.Run))
                .ToList();
            loadout.RunModifiers = RunModifiers(_data, owned).ToList();
            loadout.StartHp = startHp;
            return PartyAssembler.Assemble(loadout);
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
            if (state.Phase == RunPhase.Won && (state.BattleIndex != data.BattleCount - 1 || state.Hp < 1)) throw new ArgumentException("a won run ends alive after the last battle");
            var ended = state.Phase == RunPhase.Won || state.Phase == RunPhase.Lost;
            if (!ended && state.Hp < 1) throw new ArgumentException("a running run has at least 1 hp");
            CheckPicks(data, state, ended);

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

                // 희귀 보장은 엘리트·보스 판 뒤에 다시 뽑을 희귀 이상 후보가 있을 때 붙고, 붙었으면 희귀 이상이 있다(규칙 4-5).
                var guaranteed = data.GuaranteesRare(state.BattleIndex) && AugmentDraw.RarePool(data.Catalog.Config, candidates, NeedsActive(data, state.Owned)).Count > 0;
                if (state.Offer.GuaranteeRare != guaranteed) throw new ArgumentException("offer guaranteeRare must be " + guaranteed.ToString().ToLowerInvariant());
                if (guaranteed && cards.All(card => card.Grade == AugmentGrade.Common)) throw new ArgumentException("offer guarantees a rare augment but has none");
            }

            // 보유 카드는 기록과 맞춰 본 것이라, 거기서 최대 HP 를 다시 구한다.
            if (state.MaxHp != MaxHpOf(data, state.Owned)) throw new ArgumentException("maxHp does not match the owned augments");

            // 교체는 런 칸이 모두 찼을 때 가지지 않은 능동 스킬을 고른 경우에만 뜬다(규칙 6-2).
            if (state.Phase == RunPhase.Replace)
            {
                var pending = state.Offer.AugmentIds[state.PendingPick.Value];
                if (data.Catalog[pending].Kind != AugmentKind.ActiveSkill || state.Owned.Any(owned => owned.AugmentId == pending))
                {
                    throw new ArgumentException("pendingPick must be a new active skill");
                }

                if (FirstEmptySlot(data, state.Owned) != null) throw new ArgumentException("Replace needs every run slot to be full");
            }
        }

        /// <summary>
        /// 고른 기록(Picks)을 처음부터 다시 얹어, 보유 카드(레벨, 얻은 순서, 칸)와 다음 순서 번호가 그대로 나오는지 본다.
        /// 3택은 이긴 판마다 하나라 기록은 지금 판 번호만큼 있고, 기록마다 그때의 후보에서 고른 것이어야 한다(규칙 4-1). 끝난 런은 카드가 없다(규칙 9).
        /// </summary>
        private static void CheckPicks(RunData data, RunState state, bool ended)
        {
            if (state.Picks.Count != state.BattleIndex) throw new ArgumentException("picks must have one entry for each battle won before this one");
            var owned = new List<OwnedAugment>();
            var nextOrder = 0;
            for (var i = 0; i < state.Picks.Count; i++)
            {
                var pick = state.Picks[i];
                try
                {
                    if (pick.OfferIndex != i) throw new ArgumentException("offerIndex must be " + i);
                    if (pick.AugmentId != null && Candidates(data, owned).All(card => card.Id != pick.AugmentId)) throw new ArgumentException("the draw does not offer " + pick.AugmentId);
                    (owned, nextOrder) = Apply(data, owned, nextOrder, pick.AugmentId, pick.ReplacedAugmentId);
                    var level = pick.AugmentId == null ? 0 : owned.Single(card => card.AugmentId == pick.AugmentId).Level;
                    if (pick.Level != level) throw new ArgumentException("level must be " + level);
                }
                catch (ArgumentException e)
                {
                    throw new ArgumentException("picks[" + i + "]: " + e.Message);
                }
            }

            if (state.NextOrder != nextOrder) throw new ArgumentException("nextOrder must be " + nextOrder + " after the picks");
            var expected = ended ? new List<OwnedAugment>() : owned;
            if (!Same(expected, state.Owned)) throw new ArgumentException("owned does not match the picks");
        }

        private static bool Same(IEnumerable<OwnedAugment> a, IEnumerable<OwnedAugment> b)
        {
            string Key(OwnedAugment card) => card.AugmentId + ":" + card.Level + ":" + card.Order + ":" + card.SlotIndex;
            return a.Select(Key).OrderBy(key => key, StringComparer.Ordinal).SequenceEqual(b.Select(Key).OrderBy(key => key, StringComparer.Ordinal));
        }
    }
}
