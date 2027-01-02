using System;
using System.Collections.Generic;
using System.Linq;
using DungeonGO2.Battle;
using DungeonGO2.Battle.Monsters;
using DungeonGO2.Battle.Relics;
using DungeonGO2.Run;

namespace DungeonGO2.Adventure
{
    /// <summary>
    /// 저장한 모험 상태의 확인. 방·문·이벤트 결과·3택·유물과 얻은 카드·유물을 시드에서 다시 뽑아 같은지 보므로,
    /// 데이터가 바뀌어 같은 시드로 다른 모험이 되면 잇지 않는다.
    /// </summary>
    internal static class AdventureCheck
    {
        /// <summary>저장한 상태가 데이터·시드와 맞는지 본다. 맞으면 조립, 얹은 결과, 최대 HP 를 준다. 아니면 ArgumentException 이다.</summary>
        public static (AdventurePlayer Player, AdventureHand Hand, int MaxHp) Check(AdventureData data, AdventureState s)
        {
            var chapter = data.Chapter;
            if (s.ChapterId != chapter.Id) throw new ArgumentException("chapter " + s.ChapterId + " is not " + chapter.Id);
            if (!Enum.IsDefined(typeof(AdventurePhase), s.Phase)) throw new ArgumentException("phase is unknown");
            data.Challenges.At(s.Challenge);
            var player = new AdventurePlayer(data, s.Start);
            var rules = player.Rules;
            var rooms = s.Rooms;
            if (rooms.Count == 0 || rooms.Count > chapter.RoomCount) throw new ArgumentException("rooms must have 1 to " + chapter.RoomCount + " rooms");

            for (var i = 0; i < rooms.Count; i++) CheckRoom(data, s, i);
            var last = rooms.Count - 1;
            var open = s.Phase == AdventurePhase.Crossroad ? -1 : last;
            if (rooms.Take(rooms.Count - 1).Any(room => room.Kind == RoomKind.Event && room.Option == null)) throw new ArgumentException("a passed event room has no option");
            if (rooms[last].Kind == RoomKind.Event && rooms[last].Option == null && s.Phase != AdventurePhase.Event && s.Phase != AdventurePhase.Lost)
            {
                throw new ArgumentException("an event room waits for an option");
            }

            CheckGains(data, s, open);
            var hand = Replay(data, rules, s);
            var maxHp = player.MaxHp(hand);
            if (s.Hp < 0 || s.Hp > maxHp) throw new ArgumentException("hp is out of range");
            if ((s.Phase == AdventurePhase.Lost) != (s.Hp == 0)) throw new ArgumentException("only a lost adventure has hp 0");
            if (s.Phase == AdventurePhase.Battle && rooms.Count == 1 && s.Hp != maxHp) throw new ArgumentException("the first battle starts with full hp");
            if (!PossibleCoins(data, s, open).Contains(s.Coins)) throw new ArgumentException("coins " + s.Coins + " do not match the rooms");

            CheckPhase(data, rules, s, hand);
            return (player, hand, maxHp);
        }

        /// <summary>
        /// 들어간 방과 기록으로 지금 있을 수 있는 코인. 이긴 전투·유물 대신·이벤트 결과의 코인은 방에서 정해진다.
        /// 보물에서 코인과 회복 중 무엇을 골랐는지는 적지 않으므로 보물 방마다 두 갈래다.
        /// 이벤트 선택지는 그 방에 들어갈 때의 코인으로 고를 수 있었던 갈래만 남긴다(코인이 모자란 선택지는 고를 수 없다).
        /// 포기한 모험의 마지막 방은 어디까지 했는지 몰라 모두 받는다. 단, 그 방에 카드나 유물 기록이 있으면 전투 보상을 이미 받았다.
        /// HP 는 전투 결과를 적지 않아 이렇게 셀 수 없다.
        /// </summary>
        private static HashSet<long> PossibleCoins(AdventureData data, AdventureState s, int open)
        {
            var totals = new HashSet<long> { 0 };
            var last = s.Rooms.Count - 1;
            for (var i = 0; i < s.Rooms.Count; i++)
            {
                var room = s.Rooms[i];
                var cost = EventCost(data, room);
                var rewarded = s.Gains.Any(gain => gain.Depth == i && (gain.Kind == AdventureGainKind.Card || gain.Kind == AdventureGainKind.Relic));
                var here = i != open ? RoomCoins(data, s, room)
                    : s.Phase == AdventurePhase.Lost && i == last ? (rewarded ? RoomCoins(data, s, room) : RoomCoins(data, s, room).Concat(PartialCoins(data, s, room)).Append(0L))
                    : OpenCoins(data, s, room);
                totals = new HashSet<long>(totals.Where(total => total >= cost).SelectMany(total => here.Select(add => total + add)));
            }

            return totals;
        }

        /// <summary>고른 이벤트 선택지를 고르는 데 있어야 했던 코인. 이벤트가 아니거나 고르기 전이면 0 이다.</summary>
        private static long EventCost(AdventureData data, Room room) => room.Option == null ? 0 : data.Event(room.EventId).Options[room.Option.Value].Cost;

        /// <summary>끝난 방의 코인. 보물은 코인 또는 회복이다.</summary>
        private static IEnumerable<long> RoomCoins(AdventureData data, AdventureState s, Room room)
        {
            switch (room.Kind)
            {
                case RoomKind.Treasure:
                    return new long[] { 0, data.Chapter.Coins.Treasure };
                case RoomKind.Event:
                    return new[] { EventCoins(data, room) + (room.EncounterId != null ? BattleCoins(data, s, room) : 0) };
                case RoomKind.Rest:
                    return new long[] { 0 };
                default:
                    return new[] { BattleCoins(data, s, room) };
            }
        }

        /// <summary>끝나지 않은 지금 방의 코인. 이긴 뒤의 유물·3택 차례면 전투 코인이, 이벤트 전투 앞이면 이벤트 결과가 든다.</summary>
        private static IEnumerable<long> OpenCoins(AdventureData data, AdventureState s, Room room)
        {
            switch (s.Phase)
            {
                case AdventurePhase.Battle:
                    return new[] { room.Kind == RoomKind.Event ? EventCoins(data, room) : 0 };
                case AdventurePhase.Relic:
                    return new long[] { BattleReward(data, room) };
                case AdventurePhase.Offer:
                case AdventurePhase.Replace:
                case AdventurePhase.Won:
                    return RoomCoins(data, s, room);
                default:
                    return new long[] { 0 };
            }
        }

        /// <summary>포기한 방에서 가능한 중간 값: 이벤트 결과만 얹고 그 전투 전, 유물 차례(유물 대신 코인 전).</summary>
        private static IEnumerable<long> PartialCoins(AdventureData data, AdventureState s, Room room) =>
            room.Kind == RoomKind.Event ? new[] { EventCoins(data, room) } : room.Node != null ? new long[] { BattleReward(data, room) } : Array.Empty<long>();

        private static long EventCoins(AdventureData data, Room room) =>
            room.Option == null ? 0 : data.Event(room.EventId).Options[room.Option.Value].Branches[room.Branch.Value].Effects
                .Where(effect => effect.Kind == EventEffectKind.Coins).Sum(effect => (long)effect.Value);

        /// <summary>그 방의 전투를 이긴 코인(전투, 엘리트, 보스).</summary>
        private static long BattleReward(AdventureData data, Room room)
        {
            var coins = data.Chapter.Coins;
            return room.Node == EncounterNode.Boss ? coins.Boss : room.Node == EncounterNode.Elite ? coins.Elite : coins.Battle;
        }

        /// <summary>이긴 코인에, 엘리트면서 고를 유물이 없었으면 유물 대신 코인을 더한다. 그때 가진 유물은 그 방 앞에서 얻은 것이다.</summary>
        private static long BattleCoins(AdventureData data, AdventureState s, Room room)
        {
            if (room.Node != EncounterNode.Elite) return BattleReward(data, room);
            var owned = s.Gains.Where(gain => gain.Kind == AdventureGainKind.Relic && gain.Depth < room.Depth).Select(gain => gain.RelicId).ToList();
            var empty = RelicDraw.Offer(data.Relics, owned, Array.Empty<string>(), RunSeeds.Relic(s.RunSeed, room.Depth)).Count == 0;
            return BattleReward(data, room) + (empty ? data.Chapter.Coins.RelicFallback : 0);
        }

        /// <summary>
        /// 얻은 것 기록을 처음부터 얹으며, 카드는 그때 뜬 3택(3택 번호의 줄기, 엘리트 방이면 희귀 보장)에 있었는지,
        /// 유물은 그 방의 유물 고르기(유물 줄기)에 있었는지 본다. 교체와 단련은 카드 규칙이 본다.
        /// </summary>
        private static AdventureHand Replay(AdventureData data, AugmentRules rules, AdventureState s)
        {
            var hand = AdventureHand.Empty;
            foreach (var gain in s.Gains)
            {
                var room = s.Rooms[gain.Depth];
                if (gain.Kind == AdventureGainKind.Card && gain.AugmentId != null)
                {
                    var offer = rules.Draw(hand.OfferCount, RunSeeds.Offer(s.RunSeed, hand.OfferCount), hand.Owned, room.Node == EncounterNode.Elite);
                    if (!offer.AugmentIds.Contains(gain.AugmentId)) throw new ArgumentException("card " + gain.AugmentId + " was not in offer " + hand.OfferCount);
                }
                else if (gain.Kind == AdventureGainKind.Relic)
                {
                    var offer = RelicDraw.Offer(data.Relics, hand.Relics.Select(own => own.Relic.Id).ToList(), Array.Empty<string>(), RunSeeds.Relic(s.RunSeed, gain.Depth));
                    if (!offer.Contains(gain.RelicId)) throw new ArgumentException("relic " + gain.RelicId + " was not offered at depth " + gain.Depth);
                }

                hand = hand.Add(data, rules, gain, true);
            }

            return hand;
        }

        /// <summary>i 번째 방이 그 자리에서 시드로 나올 수 있는 방인지 본다.</summary>
        private static void CheckRoom(AdventureData data, AdventureState s, int i)
        {
            var chapter = data.Chapter;
            var room = s.Rooms[i];
            if (room.Depth != i) throw new ArgumentException("room " + i + " has depth " + room.Depth);
            var spot = AdventureSpot.At(s, i);
            if (chapter.SlotAt(i) != RoomSlot.Crossroad)
            {
                if (!room.Equals(Doors.FixedRoom(data, spot))) throw new ArgumentException("room " + i + " does not match the seed");
                return;
            }

            var doors = Doors.Draw(data, spot);
            if (room.Kind != RoomKind.Event)
            {
                if (room.EventId != null || room.Option != null || room.Branch != null) throw new ArgumentException("room " + i + " is not an event");
                if (!doors.Contains(new Door(room.Kind, room.EncounterId, room.TraitId))) throw new ArgumentException("room " + i + " was not a door");
                return;
            }

            if (doors.All(door => door.Kind != RoomKind.Event)) throw new ArgumentException("room " + i + " was not a door");
            var eventId = EventDraw.Pick(data, spot);
            if (room.EventId != eventId || room.TraitId != null) throw new ArgumentException("event room " + i + " does not match the seed");
            if (room.Option == null)
            {
                if (room.Branch != null || room.EncounterId != null) throw new ArgumentException("event room " + i + " has a result before an option");
                return;
            }

            var def = data.Event(eventId);
            if (room.Option < 0 || room.Option >= def.Options.Count) throw new ArgumentException("event room " + i + " option is out of range");
            var (branch, encounter) = EventDraw.Roll(data, spot, def.Options[room.Option.Value]);
            if (room.Branch != branch || room.EncounterId != encounter) throw new ArgumentException("event room " + i + " result does not match the seed");
        }

        /// <summary>
        /// 얻은 것 기록이 방과 맞는지 본다: 카드는 이긴 전투 방마다 하나(보스 제외), 유물은 엘리트 방에 하나까지, 단련은 쉼터에 하나까지,
        /// 보정은 그 이벤트 갈래의 것. open 은 아직 끝나지 않은 방(없으면 -1)이다.
        /// </summary>
        private static void CheckGains(AdventureData data, AdventureState s, int open)
        {
            var rooms = s.Rooms;
            var gains = s.Gains;
            for (var g = 0; g < gains.Count; g++)
            {
                if (gains[g].Depth >= rooms.Count) throw new ArgumentException("gain " + g + " is in a room not entered");
                if (g > 0 && gains[g].Depth < gains[g - 1].Depth) throw new ArgumentException("gains are not in room order");
            }

            var lost = s.Phase == AdventurePhase.Lost;
            for (var i = 0; i < rooms.Count; i++)
            {
                var room = rooms[i];
                var here = gains.Where(gain => gain.Depth == i).ToList();
                int Count(AdventureGainKind kind) => here.Count(gain => gain.Kind == kind);
                var node = room.Node;
                var isOpen = i == open;
                // 포기한 모험의 마지막 방은 끝났는지 알 수 없어 둘 다 받는다.
                var either = lost && i == rooms.Count - 1;

                var cards = Count(AdventureGainKind.Card);
                var wantsCard = node != null && node != EncounterNode.Boss && !isOpen;
                if (either ? cards > 1 || (cards == 1 && (node == null || node == EncounterNode.Boss)) : cards != (wantsCard ? 1 : 0)) throw new ArgumentException("room " + i + " has " + cards + " card gains");
                if (here.Any(gain => gain.Kind == AdventureGainKind.Card) && here.Last(gain => gain.Kind == AdventureGainKind.Card) != here.Last())
                {
                    throw new ArgumentException("room " + i + " gains something after its card");
                }

                var relics = Count(AdventureGainKind.Relic);
                if (relics > 1 || (relics == 1 && node != EncounterNode.Elite)) throw new ArgumentException("room " + i + " has " + relics + " relic gains");
                if (relics == 1 && isOpen && s.Phase != AdventurePhase.Offer && s.Phase != AdventurePhase.Replace && !lost)
                {
                    throw new ArgumentException("room " + i + " took a relic before its relic choice");
                }

                var trains = Count(AdventureGainKind.Train);
                if (trains > 1 || (trains == 1 && (room.Kind != RoomKind.Rest || (isOpen && !lost)))) throw new ArgumentException("room " + i + " has " + trains + " train gains");

                var modifiers = here.Where(gain => gain.Kind == AdventureGainKind.Modifier).Select(gain => gain.Change).ToList();
                var result = room.Kind == RoomKind.Event && room.Option != null
                    ? data.Event(room.EventId).Options[room.Option.Value].Branches[room.Branch.Value].Modifiers
                    : Array.Empty<StatChange>();
                var applied = !(isOpen && (s.Phase == AdventurePhase.Event || s.Phase == AdventurePhase.EventResult));
                // 결과 차례에서 포기하면 결과를 얹기 전에 끝나므로, 포기한 모험의 마지막 방은 얹기 전과 뒤를 둘 다 받는다.
                var fits = SameChanges(modifiers, applied ? result : Array.Empty<StatChange>()) || (either && SameChanges(modifiers, Array.Empty<StatChange>()));
                if (!fits) throw new ArgumentException("room " + i + " modifiers do not match its event result");
            }
        }

        private static bool SameChanges(IReadOnlyList<StatChange> a, IReadOnlyList<StatChange> b) =>
            a.Count == b.Count && a.Zip(b, (x, y) => x.Stat == y.Stat && x.Kind == y.Kind && x.Value.Tenths == y.Value.Tenths).All(same => same);

        /// <summary>차례마다 있어야 할 것(문, 3택, 유물, 지금 방의 종류)이 있고, 떠 있는 것이 시드로 다시 뽑은 것과 같은지 본다.</summary>
        private static void CheckPhase(AdventureData data, AugmentRules rules, AdventureState s, AdventureHand hand)
        {
            var chapter = data.Chapter;
            var phase = s.Phase;
            var room = s.Rooms[s.Rooms.Count - 1];
            if ((phase == AdventurePhase.Crossroad) != (s.Doors.Count > 0)) throw new ArgumentException("doors are only for Crossroad");
            var offering = phase == AdventurePhase.Offer || phase == AdventurePhase.Replace;
            if (offering != (s.Offer != null)) throw new ArgumentException("offer is only for Offer and Replace");
            if ((phase == AdventurePhase.Replace) != s.PendingPick.HasValue) throw new ArgumentException("pendingPick is only for Replace");
            if ((phase == AdventurePhase.Relic) != (s.RelicOffer.Count > 0)) throw new ArgumentException("relicOffer is only for Relic");

            switch (phase)
            {
                case AdventurePhase.Crossroad:
                {
                    var depth = s.Rooms.Count;
                    if (depth > chapter.LastDepth || chapter.SlotAt(depth) != RoomSlot.Crossroad) throw new ArgumentException("depth " + depth + " is not a crossroad");
                    var spot = AdventureSpot.Next(s);
                    Doors.Check(data, spot, s.Doors);
                    if (!s.Doors.SequenceEqual(Doors.Draw(data, spot))) throw new ArgumentException("doors do not match the seed");
                    break;
                }
                case AdventurePhase.Battle:
                    if (room.Node == null) throw new ArgumentException("the room has no battle");
                    if (room.Kind == RoomKind.Event && room.Option == null) throw new ArgumentException("the event has no result yet");
                    break;
                case AdventurePhase.Relic:
                {
                    if (room.Node != EncounterNode.Elite) throw new ArgumentException("only an elite gives a relic");
                    var expected = RelicDraw.Offer(data.Relics, hand.Relics.Select(own => own.Relic.Id).ToList(), Array.Empty<string>(), RunSeeds.Relic(s.RunSeed, room.Depth));
                    if (!s.RelicOffer.SequenceEqual(expected)) throw new ArgumentException("relicOffer does not match the seed");
                    break;
                }
                case AdventurePhase.Offer:
                case AdventurePhase.Replace:
                {
                    if (room.Node == null || room.Node == EncounterNode.Boss) throw new ArgumentException("the room gives no offer");
                    var rare = room.Node == EncounterNode.Elite;
                    var expected = rules.Draw(hand.OfferCount, RunSeeds.Offer(s.RunSeed, hand.OfferCount), hand.Owned, rare);
                    if (s.Offer.OfferIndex != expected.OfferIndex || s.Offer.GuaranteeRare != expected.GuaranteeRare || !s.Offer.AugmentIds.SequenceEqual(expected.AugmentIds))
                    {
                        throw new ArgumentException("offer does not match the seed");
                    }

                    if (phase == AdventurePhase.Replace) rules.CheckReplace(s.Offer, s.PendingPick.Value, hand.Owned);
                    break;
                }
                case AdventurePhase.Event:
                    if (room.Kind != RoomKind.Event || room.Option != null) throw new ArgumentException("the room is not an open event");
                    break;
                case AdventurePhase.EventResult:
                    if (room.Kind != RoomKind.Event || room.Option == null) throw new ArgumentException("the room has no event result");
                    break;
                case AdventurePhase.Treasure:
                    if (room.Kind != RoomKind.Treasure) throw new ArgumentException("the room is not a treasure");
                    break;
                case AdventurePhase.Rest:
                    if (room.Kind != RoomKind.Rest) throw new ArgumentException("the room is not a rest");
                    break;
                case AdventurePhase.Won:
                    if (s.Rooms.Count != chapter.RoomCount || room.Kind != RoomKind.Boss) throw new ArgumentException("a won adventure ends at the boss");
                    break;
            }
        }
    }
}
