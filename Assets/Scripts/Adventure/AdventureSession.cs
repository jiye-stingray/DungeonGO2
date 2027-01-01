using System;
using System.Collections.Generic;
using System.Linq;
using DungeonGO2.Battle;
using DungeonGO2.Battle.Monsters;
using DungeonGO2.Battle.Relics;
using DungeonGO2.Hero;
using DungeonGO2.Run;

namespace DungeonGO2.Adventure
{
    /// <summary>
    /// 모험 하나의 창구(기획서 11). 지금 낼 수 있는 선택(<see cref="Choices"/>)을 보고, 하나를 넣으면(<see cref="Submit"/>) 다음 차례가 된다.
    /// 전투는 부르는 쪽이 <see cref="PrepareBattle"/> 로 받은 판을 돌리고 <see cref="FinishBattle"/> 로 결과를 넣는다. 화면과 AI 가 같은 창구를 쓴다.
    /// 입력은 런 시드와 선택·전투 결과뿐이고, 같은 입력이면 언제나 같은 결과다.
    /// </summary>
    public sealed class AdventureSession
    {
        private readonly AdventureData _data;
        private readonly AugmentRules _rules;
        private AdventureState _state;
        private AdventureHand _hand;
        private int _maxHp;

        /// <summary>새 모험. 시작 구성을 복사해 고정하고(규칙 6-1) 가득 찬 HP 로 첫 방(전투)에 들어간다(규칙 3-1).</summary>
        public AdventureSession(AdventureData data, AdventureStart start, int runSeed)
        {
            _data = data ?? throw new ArgumentException("data is null");
            data.CheckStart(start);
            _rules = data.Rules(start);
            _hand = AdventureHand.Empty;
            _state = new AdventureState(runSeed, data.Chapter.Id, 0, start, AdventurePhase.Battle, 1, 0, null, null, null, null, null, null);
            _maxHp = MaxHpOf(_hand);
            _state = Enter(_state.With(hp: _maxHp), 0);
        }

        private AdventureSession(AdventureData data, AugmentRules rules, AdventureState state, AdventureHand hand, int maxHp)
        {
            _data = data;
            _rules = rules;
            _state = state;
            _hand = hand;
            _maxHp = maxHp;
        }

        /// <summary>저장한 상태에서 잇는다. 떠 있던 문·유물·3택은 다시 뽑지 않고 저장한 것을 쓴다. 데이터와 맞지 않으면 ArgumentException 이다.</summary>
        public static AdventureSession Restore(AdventureData data, AdventureState state)
        {
            if (data == null) throw new ArgumentException("data is null");
            if (state == null) throw new ArgumentException("state is null");
            var (rules, hand, maxHp) = AdventureCheck.Check(data, state);
            return new AdventureSession(data, rules, state, hand, maxHp);
        }

        public AdventureData Data => _data;
        public AdventureState State => _state;
        public AugmentRules Rules => _rules;
        public AdventurePhase Phase => _state.Phase;
        public bool IsOver => Phase == AdventurePhase.Won || Phase == AdventurePhase.Lost;
        public int RunSeed => _state.RunSeed;
        public ChapterDef Chapter => _data.Chapter;

        /// <summary>지금 방의 depth. 갈림길에서는 고를 방의 depth 다.</summary>
        public int Depth => Phase == AdventurePhase.Crossroad ? _state.Rooms.Count : _state.Rooms.Count - 1;
        /// <summary>지금 스테이지(0 부터).</summary>
        public int Stage => Chapter.StageOf(Depth);
        /// <summary>스테이지 안의 방 번호(0 부터).</summary>
        public int RoomInStage => Chapter.RoomInStage(Depth);

        public int Hp => _state.Hp;
        /// <summary>전투 밖의 최대 HP. 시작 구성에 카드·유물·이벤트 보정을 얹은 값이다.</summary>
        public int MaxHp => _maxHp;
        public int Coins => _state.Coins;

        /// <summary>들어간 방. depth 순서다.</summary>
        public IReadOnlyList<Room> Rooms => _state.Rooms;
        /// <summary>지금 방. 갈림길에서는 null 이다.</summary>
        public Room Room => Phase == AdventurePhase.Crossroad || _state.Rooms.Count == 0 ? null : _state.Rooms[_state.Rooms.Count - 1];
        /// <summary>갈림길의 문. 그 밖의 차례에는 비어 있다.</summary>
        public IReadOnlyList<Door> Doors => _state.Doors;
        /// <summary>가진 카드. 얻은 순서이고 레벨은 지금 레벨이다.</summary>
        public IReadOnlyList<OwnedAugment> Hand => _hand.Owned;
        public IReadOnlyList<AdventureRelic> Relics => _hand.Relics;
        public IReadOnlyList<AdventureModifier> EventModifiers => _hand.Modifiers;
        /// <summary>얻은 것 기록. 카드·유물·보정·최대 HP 는 이것에서 구한다.</summary>
        public IReadOnlyList<AdventureGain> Gains => _state.Gains;
        public AugmentOffer Offer => _state.Offer;
        /// <summary>유물 차례의 유물.</summary>
        public IReadOnlyList<RelicDef> RelicOffer => _state.RelicOffer.Select(id => _data.Relics[id]).ToList();

        /// <summary>지금 방의 이벤트. 이벤트 방이 아니면 null 이다.</summary>
        public EventDef CurrentEvent => Room?.EventId == null ? null : _data.Event(Room.EventId);

        /// <summary>진화한 스킬 카드인가.</summary>
        public bool IsEvolved(OwnedAugment owned) => _rules.IsEvolved(owned);

        /// <summary>보유 카드가 판에서 쓰는 스킬. 스탯 카드는 null 이다.</summary>
        public SkillDef SkillOf(OwnedAugment owned) => _rules.SkillOf(owned);

        /// <summary>가진 스탯 카드의 장 수(쌓인 레벨의 합).</summary>
        public int StatCardCount => _hand.Owned.Where(card => !_rules.Catalog[card.AugmentId].IsSkill).Sum(card => card.Level);

        /// <summary>지금 낼 수 있는 선택. 전투 차례와 끝난 모험에는 없다.</summary>
        public IReadOnlyList<AdventureChoice> Choices()
        {
            var s = _state;
            switch (Phase)
            {
                case AdventurePhase.Crossroad:
                    return Enumerable.Range(0, s.Doors.Count).Select(AdventureChoice.Door).ToList();
                case AdventurePhase.Relic:
                    return Enumerable.Range(0, s.RelicOffer.Count).Select(AdventureChoice.Relic).Append(AdventureChoice.SkipRelic).ToList();
                case AdventurePhase.Offer:
                    return Enumerable.Range(0, s.Offer.AugmentIds.Count).Select(AdventureChoice.Pick).Append(AdventureChoice.Skip).ToList();
                case AdventurePhase.Replace:
                    return _rules.RunSlots.Select(AdventureChoice.Replace).Append(AdventureChoice.Cancel).ToList();
                case AdventurePhase.Event:
                    return EventOptions().Where(option => option.Available).Select(option => AdventureChoice.EventOption(option.Index)).ToList();
                case AdventurePhase.EventResult:
                    return new[] { AdventureChoice.Continue };
                case AdventurePhase.Treasure:
                    return new[] { AdventureChoice.TakeCoins, AdventureChoice.TakeHeal };
                case AdventurePhase.Rest:
                    return new[] { AdventureChoice.RestHeal }.Concat(TrainOptions().Where(option => option.Available).Select(option => AdventureChoice.Train(option.Order))).ToList();
                default:
                    return Array.Empty<AdventureChoice>();
            }
        }

        /// <summary>선택을 넣는다. 지금 낼 수 없는 선택이면 아무것도 바꾸지 않고 false 다.</summary>
        public bool Submit(AdventureChoice choice)
        {
            if (!Choices().Contains(choice)) return false;
            var s = _state;
            var depth = Depth;
            switch (choice.Kind)
            {
                case AdventureChoiceKind.Door:
                    _state = EnterDoor(s, s.Doors[choice.Index]);
                    return true;
                case AdventureChoiceKind.Relic:
                {
                    var gain = AdventureGain.Relic(depth, s.RelicOffer[choice.Index]);
                    var (hand, hp) = Gain(gain);
                    Commit(hand, OpenOffer(s.With(hp: hp, gains: s.Gains.Append(gain)), hand, true));
                    return true;
                }
                case AdventureChoiceKind.SkipRelic:
                    _state = OpenOffer(s, _hand, true);
                    return true;
                case AdventureChoiceKind.Pick:
                {
                    var id = s.Offer.AugmentIds[choice.Index];
                    if (_rules.Outcome(_hand.Owned, id).NeedsReplace)
                    {
                        _state = s.With(AdventurePhase.Replace, offer: s.Offer, pendingPick: choice.Index);
                        return true;
                    }

                    TakeCard(AdventureGain.Card(depth, id, null));
                    return true;
                }
                case AdventureChoiceKind.Replace:
                    TakeCard(AdventureGain.Card(depth, s.Offer.AugmentIds[s.PendingPick.Value], _hand.Owned.Single(card => card.SlotIndex == choice.Index).AugmentId));
                    return true;
                case AdventureChoiceKind.Cancel:
                    _state = s.With(AdventurePhase.Offer, offer: s.Offer);
                    return true;
                case AdventureChoiceKind.Skip:
                    TakeCard(AdventureGain.Card(depth, null, null));
                    return true;
                case AdventureChoiceKind.EventOption:
                    _state = RollEvent(s, choice.Index);
                    return true;
                case AdventureChoiceKind.Continue:
                    ApplyEvent();
                    return true;
                case AdventureChoiceKind.TakeCoins:
                    _state = Enter(s.With(coins: s.Coins + Chapter.Coins.Treasure), depth + 1);
                    return true;
                case AdventureChoiceKind.TakeHeal:
                    _state = Enter(s.With(hp: Heal(s.Hp, Chapter.Heal.TreasurePercent)), depth + 1);
                    return true;
                case AdventureChoiceKind.RestHeal:
                    _state = Enter(s.With(hp: Heal(s.Hp, Chapter.Heal.RestPercent)), depth + 1);
                    return true;
                default:
                {
                    var gain = AdventureGain.Train(depth, choice.Index);
                    var (hand, hp) = Gain(gain);
                    Commit(hand, Enter(s.With(hp: hp, gains: s.Gains.Append(gain)), depth + 1));
                    return true;
                }
            }
        }

        /// <summary>
        /// 선택 하나를 내면 HP·최대 HP·코인이 어떻게 되는지. 같은 상태의 사본에 같은 선택을 넣어 구하므로 고르기와 같은 규칙이다(규칙 8-4).
        /// 쉬기, 보물의 코인·회복, 유물, 카드 고르기에 쓴다. 지금 낼 수 없는 선택이면 ArgumentException 이다.
        /// </summary>
        public AdventurePreview Preview(AdventureChoice choice)
        {
            if (!Choices().Contains(choice)) throw new ArgumentException(choice + " is not a choice now");
            var copy = new AdventureSession(_data, _rules, _state, _hand, _maxHp);
            copy.Submit(choice);
            return new AdventurePreview(Hp, copy.Hp, MaxHp, copy.MaxHp, Coins, copy.Coins);
        }

        /// <summary>3택의 한 자리를 고르면 무엇이 되는지. 3택과 교체 차례에만 있다.</summary>
        public OfferCard PreviewOffer(int offerSlot)
        {
            if (Phase != AdventurePhase.Offer && Phase != AdventurePhase.Replace) throw new InvalidOperationException("no offer is open");
            if (offerSlot < 0 || offerSlot >= Offer.AugmentIds.Count) throw new ArgumentOutOfRangeException(nameof(offerSlot));
            return _rules.Outcome(_hand.Owned, Offer.AugmentIds[offerSlot]);
        }

        /// <summary>런에서 얻은 카드마다 단련할 수 있는지와 그 이유(규칙 8-2).</summary>
        public IReadOnlyList<TrainOption> TrainOptions() =>
            _hand.Owned.Select(card => new TrainOption(card,
                !_rules.Catalog[card.AugmentId].IsSkill ? TrainBlock.StatCard : _rules.IsEvolved(card) ? TrainBlock.Evolved : TrainBlock.None)).ToList();

        /// <summary>얻은 순서 order 인 카드를 단련하면 레벨이 어떻게 되는지(규칙 8-4). 단련할 수 없는 카드면 ArgumentException 이다.</summary>
        public TrainPreview PreviewTrain(int order)
        {
            var before = _hand.Owned.FirstOrDefault(card => card.Order == order) ?? throw new ArgumentException("no owned augment has order " + order);
            var after = _rules.Train(_hand.Owned, order).Single(card => card.Order == order);
            return new TrainPreview(order, before.Level, after.Level, _rules.IsEvolved(after));
        }

        /// <summary>
        /// 엘리트 문을 골라 이기면 고를 유물. 이긴 뒤 뽑을 때와 같은 함수·같은 난수(유물 줄기, 그 depth)라 같은 것이 나온다.
        /// 엘리트 문이 아니거나 남은 유물이 없으면 비어 있다(비어 있으면 유물 대신 코인이다).
        /// </summary>
        public IReadOnlyList<RelicDef> PreviewRelics(int door)
        {
            if (Phase != AdventurePhase.Crossroad) throw new InvalidOperationException("no crossroad is open");
            if (door < 0 || door >= Doors.Count) throw new ArgumentOutOfRangeException(nameof(door));
            if (Doors[door].Kind != RoomKind.Elite) return Array.Empty<RelicDef>();
            return DrawRelics(_hand, Depth).Select(id => _data.Relics[id]).ToList();
        }

        /// <summary>문 하나의 적. 전투·엘리트 문이 아니면 null 이다.</summary>
        public EncounterParty PreviewParty(int door)
        {
            if (Phase != AdventurePhase.Crossroad) throw new InvalidOperationException("no crossroad is open");
            if (door < 0 || door >= Doors.Count) throw new ArgumentOutOfRangeException(nameof(door));
            var d = Doors[door];
            return d.EncounterId == null ? null : Party(d.EncounterId, d.TraitId, Depth);
        }

        /// <summary>방 하나에서 싸운(싸울) 적. 싸우지 않는 방이면 null 이다.</summary>
        public EncounterParty PartyOf(Room room) => room?.EncounterId == null ? null : Party(room.EncounterId, room.TraitId, room.Depth);

        /// <summary>
        /// 다음에 싸울 판을 지금 가진 것과 지금 HP 로 만든 것. 화면이 스킬 칸과 패시브 줄을 그릴 때 본다. 난수를 쓰지 않으므로 시드는 0 이다.
        /// 지금 방에 전투가 있으면 그 적이 들고, 없으면 적이 비어 있다.
        /// </summary>
        public BattleSetup PreviewBattle()
        {
            var setup = Assemble(_hand, Hp > 0 ? Hp : (int?)null).ApplyTo(_data.Frame(0));
            var party = Phase == AdventurePhase.Crossroad ? null : PartyOf(Room);
            return party == null ? setup : party.ApplyTo(setup);
        }

        /// <summary>
        /// 지금 방의 판을 그 depth 의 전투 시드로 만든다(규칙 7). 플레이어는 시작 구성에 카드·유물·이벤트 보정을 입히고 지금 HP 로 시작한다(규칙 3).
        /// </summary>
        public BattleSetup PrepareBattle()
        {
            if (Phase != AdventurePhase.Battle) throw new InvalidOperationException("the adventure is not waiting for a battle");
            var setup = Assemble(_hand, Hp).ApplyTo(_data.Frame(RunSeeds.Battle(RunSeed, Depth)));
            return PartyOf(Room).ApplyTo(setup);
        }

        /// <summary>
        /// 판의 결과를 넣는다. hpLeft 는 전투가 끝났을 때 플레이어의 HP 다. 이기면 회복 → 코인 → (엘리트면) 유물 → 3택 순이다(규칙 4).
        /// 보스를 이기면 3택 없이 끝난다. 지면 모험이 끝난다.
        /// </summary>
        public void FinishBattle(Result result, int hpLeft)
        {
            if (Phase != AdventurePhase.Battle) throw new InvalidOperationException("the adventure is not waiting for a battle");
            if (result != Result.Win && result != Result.Lose) throw new ArgumentException("result must be Win or Lose");
            if (hpLeft < 0) throw new ArgumentException("hpLeft is negative");
            var s = _state;
            if (result == Result.Lose)
            {
                _state = End(AdventurePhase.Lost, 0);
                return;
            }

            if (hpLeft == 0) throw new ArgumentException("a won battle leaves the player alive");
            var room = Room;
            var node = room.Node.Value;
            var slot = Chapter.SlotAt(room.Depth);
            var percent = slot == RoomSlot.StageEnd || slot == RoomSlot.ChapterEnd ? Chapter.Heal.StageEndPercent : Chapter.Heal.WinPercent;
            var hp = (int)Math.Min(_maxHp, (long)Math.Min(hpLeft, _maxHp) + (long)_maxHp * percent / 100);
            var coins = s.Coins + (node == EncounterNode.Boss ? Chapter.Coins.Boss : node == EncounterNode.Elite ? Chapter.Coins.Elite : Chapter.Coins.Battle);
            if (node == EncounterNode.Boss)
            {
                _state = s.With(AdventurePhase.Won, hp: hp, coins: coins);
                return;
            }

            var won = s.With(hp: hp, coins: coins);
            if (!RelicDraw.IsRewardedBy(node))
            {
                _state = OpenOffer(won, _hand, false);
                return;
            }

            var relics = DrawRelics(_hand, room.Depth);
            _state = relics.Count == 0
                ? OpenOffer(won.With(coins: coins + Chapter.Coins.RelicFallback), _hand, true)
                : won.With(AdventurePhase.Relic, relicOffer: relics);
        }

        /// <summary>
        /// 모험을 포기한다. 끝나지 않은 모험이면 어느 차례에서든 진 모험으로 끝나고, 떠 있던 문·유물·3택은 버린다. 얻은 기록은 결과 화면을 위해 남는다.
        /// 이미 끝난 모험이면 아무것도 바꾸지 않고 false 다.
        /// </summary>
        public bool Abandon()
        {
            if (IsOver) return false;
            _state = End(AdventurePhase.Lost, 0);
            return true;
        }

        /// <summary>
        /// 이벤트 선택지마다 고를 수 있는지와 갈래마다의 결과 숫자(규칙 5-1, 5-3). HP 가 0 이하가 되는 갈래나 코인이 모자란 갈래가 있으면 고를 수 없다.
        /// 이벤트와 결과 차례에만 있다.
        /// </summary>
        public IReadOnlyList<EventOptionView> EventOptions()
        {
            if (Phase != AdventurePhase.Event && Phase != AdventurePhase.EventResult) throw new InvalidOperationException("no event is open");
            var def = CurrentEvent;
            return def.Options.Select((option, index) =>
            {
                var views = option.Branches.Select(branch => Apply(branch, Depth).View).ToList();
                var block = views.Any(view => view.HpAfter <= 0) ? EventBlock.NotEnoughHp : views.Any(view => view.CoinsAfter < 0) ? EventBlock.NotEnoughCoins : EventBlock.None;
                return new EventOptionView(index, option, block, views);
            }).ToList();
        }

        /// <summary>결과 차례의 굴린 결과. 그 밖의 차례에는 null 이다.</summary>
        public EventOutcome EventOutcome
        {
            get
            {
                if (Phase != AdventurePhase.EventResult) return null;
                var room = Room;
                var branch = CurrentEvent.Options[room.Option.Value].Branches[room.Branch.Value];
                return new EventOutcome(room.Option.Value, room.Branch.Value, Apply(branch, room.Depth).View, room.EncounterId);
            }
        }

        private AdventureState End(AdventurePhase phase, int hp) => _state.With(phase, hp: hp);

        /// <summary>depth 의 방에 들어간다. 갈림길이면 문을 뽑고, 고정 방이면 구성을 뽑아 전투 차례가 된다.</summary>
        private AdventureState Enter(AdventureState s, int depth)
        {
            if (depth > Chapter.LastDepth) throw new InvalidOperationException("the chapter has no room after the boss");
            if (Chapter.SlotAt(depth) == RoomSlot.Crossroad)
            {
                return s.With(AdventurePhase.Crossroad, doors: Adventure.Doors.Draw(_data, s.RunSeed, s.Challenge, s.Rooms, depth));
            }

            var room = Adventure.Doors.FixedRoom(_data, s.RunSeed, s.Challenge, s.Rooms, depth);
            return s.With(AdventurePhase.Battle, rooms: s.Rooms.Append(room));
        }

        /// <summary>고른 문의 방에 들어간다. 이벤트는 아직 나오지 않은 것 중 같은 확률로 뽑는다(이벤트 줄기, 규칙 5-5).</summary>
        private AdventureState EnterDoor(AdventureState s, Door door)
        {
            var depth = s.Rooms.Count;
            switch (door.Kind)
            {
                case RoomKind.Event:
                {
                    var left = Adventure.Doors.RemainingEvents(_data, s.Rooms);
                    var id = left[RunSeeds.Event(s.RunSeed, depth).Range(0, left.Count - 1)];
                    return s.With(AdventurePhase.Event, rooms: s.Rooms.Append(new Room(depth, RoomKind.Event, eventId: id)));
                }
                case RoomKind.Treasure:
                    return s.With(AdventurePhase.Treasure, rooms: s.Rooms.Append(new Room(depth, RoomKind.Treasure)));
                case RoomKind.Rest:
                    return s.With(AdventurePhase.Rest, rooms: s.Rooms.Append(new Room(depth, RoomKind.Rest)));
                default:
                    return s.With(AdventurePhase.Battle, rooms: s.Rooms.Append(new Room(depth, door.Kind, door.EncounterId, door.TraitId)));
            }
        }

        /// <summary>3택을 연다. 번호는 지금까지 뜬 3택의 수이고 난수는 그 번호의 줄기다. 엘리트 뒤에는 희귀 이상을 보장한다(10 규칙 1-2).</summary>
        private AdventureState OpenOffer(AdventureState s, AdventureHand hand, bool rare)
        {
            var offer = _rules.Draw(hand.OfferCount, RunSeeds.Offer(s.RunSeed, hand.OfferCount), hand.Owned, rare);
            return s.With(AdventurePhase.Offer, offer: offer);
        }

        /// <summary>3택에서 고른 것(또는 건너뛰기)을 얹고 다음 방으로 간다.</summary>
        private void TakeCard(AdventureGain gain)
        {
            var s = _state;
            var (hand, hp) = Gain(gain);
            Commit(hand, Enter(s.With(hp: hp, gains: s.Gains.Append(gain)), Depth + 1));
        }

        /// <summary>이벤트 선택지를 고르고 갈래를 굴린다(이벤트 결과 줄기). 결과가 전투면 그 depth 의 일반 전투 구성도 그 줄기로 뽑는다.</summary>
        private AdventureState RollEvent(AdventureState s, int optionIndex)
        {
            var room = Room;
            var option = CurrentEvent.Options[optionIndex];
            var random = RunSeeds.EventRoll(s.RunSeed, room.Depth);
            var roll = random.Range(1, 100);
            var branchIndex = 0;
            while ((roll -= option.Branches[branchIndex].Chance) > 0) branchIndex++;
            string encounterId = null;
            if (option.Branches[branchIndex].Fights)
            {
                var before = s.Rooms.Take(s.Rooms.Count - 1).ToList();
                encounterId = EncounterDraw.Encounter(_data.Monsters, Chapter.EncounterTableId, EncounterNode.Battle, room.Depth, Adventure.Doors.PreviousEncounter(before), null, random).Id;
            }

            var rooms = s.Rooms.Take(s.Rooms.Count - 1).Append(room.With(encounterId, optionIndex, branchIndex));
            return s.With(AdventurePhase.EventResult, rooms: rooms);
        }

        /// <summary>굴린 갈래의 결과를 얹는다. 전투면 전투 차례, 아니면 다음 방이다.</summary>
        private void ApplyEvent()
        {
            var s = _state;
            var room = Room;
            var branch = CurrentEvent.Options[room.Option.Value].Branches[room.Branch.Value];
            var applied = Apply(branch, room.Depth);
            var next = s.With(hp: applied.View.HpAfter, coins: applied.View.CoinsAfter, gains: s.Gains.Concat(applied.Gains), rooms: s.Rooms);
            var state = branch.Fights ? next.With(AdventurePhase.Battle) : Enter(next, room.Depth + 1);
            Commit(applied.Hand, state);
        }

        /// <summary>
        /// 갈래의 결과를 차례로 얹은 숫자. HP % 는 그때의 최대 HP 기준이고, 보정으로 최대 HP 가 늘면 그만큼 HP 도 오른다(규칙 3-5).
        /// 미리보기와 얹기가 같이 쓴다.
        /// </summary>
        private (EventBranchView View, AdventureHand Hand, List<AdventureGain> Gains) Apply(EventBranch branch, int depth)
        {
            var hand = _hand;
            var max = _maxHp;
            long hp = Hp;
            long coins = Coins;
            var gains = new List<AdventureGain>();
            foreach (var effect in branch.Effects)
            {
                switch (effect.Kind)
                {
                    case EventEffectKind.HpPercent:
                        var amount = (long)max * Math.Abs(effect.Value) / 100;
                        hp = effect.Value > 0 ? Math.Min(max, hp + amount) : hp - amount;
                        break;
                    case EventEffectKind.Coins:
                        coins += effect.Value;
                        break;
                    case EventEffectKind.Modifier:
                        var gain = AdventureGain.Modifier(depth, effect.Change);
                        gains.Add(gain);
                        hand = hand.Add(_data, _rules, gain, false);
                        var newMax = MaxHpOf(hand);
                        hp = Math.Min(newMax, hp + Math.Max(0, newMax - max));
                        max = newMax;
                        break;
                }
            }

            var view = new EventBranchView(branch, Hp, (int)hp, _maxHp, max, Coins, (int)Math.Max(int.MinValue, Math.Min(int.MaxValue, coins)));
            return (view, hand, gains);
        }

        /// <summary>얻은 것 하나를 얹은 결과와 HP. 최대 HP 가 늘면 늘어난 만큼 HP 도 오르고, 줄면 줄어든 최대치로 자른다(규칙 3-5, 12-1 규칙 2-4).</summary>
        private (AdventureHand Hand, int Hp) Gain(AdventureGain gain)
        {
            var hand = _hand.Add(_data, _rules, gain, false);
            var max = MaxHpOf(hand);
            return (hand, Math.Max(1, Math.Min(max, Hp + Math.Max(0, max - _maxHp))));
        }

        private void Commit(AdventureHand hand, AdventureState state)
        {
            _hand = hand;
            _maxHp = MaxHpOf(hand);
            _state = state;
        }

        private int Heal(int hp, int percent) => (int)Math.Min(_maxHp, hp + (long)_maxHp * percent / 100);

        /// <summary>엘리트를 이긴 뒤 고를 유물. 가진 것은 빼고, 닫힌 유물은 아직 열 수 없어 나오지 않는다(12-1 규칙 1).</summary>
        private IReadOnlyList<string> DrawRelics(AdventureHand hand, int depth) =>
            RelicDraw.Offer(_data.Relics, hand.Relics.Select(own => own.Relic.Id).ToList(), Array.Empty<string>(), RunSeeds.Relic(RunSeed, depth));

        private EncounterParty Party(string encounterId, string traitId, int depth) =>
            EncounterAssembler.Assemble(_data.Monsters, _data.Monsters.Encounter(encounterId), depth, Chapter.Number, traitId == null ? null : _data.Monsters.Traits[traitId]);

        /// <summary>시작 구성에 가진 것의 스킬·보정과 시작 HP 를 넣어 조립한 파티(08 조립).</summary>
        private Party Assemble(AdventureHand hand, int? startHp) => AdventureCheck.Assemble(_data, _rules, _state.Start, hand, startHp);

        private int MaxHpOf(AdventureHand hand) => AdventureCheck.MaxHp(_data, _rules, _state.Start, hand);
    }
}
