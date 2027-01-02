using System;
using System.Collections.Generic;
using System.Linq;
using DungeonGO2.Battle;
using DungeonGO2.Battle.Monsters;
using DungeonGO2.Run;

namespace DungeonGO2.Adventure
{
    /// <summary>모험의 차례. 차례마다 낼 수 있는 선택이 정해져 있다.</summary>
    public enum AdventurePhase
    {
        /// <summary>갈림길에서 문을 고른다.</summary>
        Crossroad,
        /// <summary>지금 방의 전투를 치른다. 선택이 아니라 <c>PrepareBattle</c>/<c>FinishBattle</c> 이다.</summary>
        Battle,
        /// <summary>엘리트를 이긴 뒤 유물을 고른다.</summary>
        Relic,
        /// <summary>전투를 이긴 뒤 카드 3택.</summary>
        Offer,
        /// <summary>런 칸이 찬 채 새 능동 스킬을 골라 버릴 칸을 고른다.</summary>
        Replace,
        /// <summary>이벤트의 선택지를 고른다.</summary>
        Event,
        /// <summary>굴린 이벤트 결과를 보고 넘어간다.</summary>
        EventResult,
        /// <summary>보물: 코인 또는 회복.</summary>
        Treasure,
        /// <summary>쉼터: 쉬기 또는 단련.</summary>
        Rest,
        Won,
        Lost
    }

    /// <summary>갈림길의 문 하나. 전투·엘리트 문은 구성과 특성을 미리 보인다(규칙 2-9).</summary>
    public sealed class Door
    {
        public Door(RoomKind kind, string encounterId = null, string traitId = null)
        {
            Kind = kind;
            EncounterId = string.IsNullOrEmpty(encounterId) ? null : encounterId;
            TraitId = string.IsNullOrEmpty(traitId) ? null : traitId;
        }

        public RoomKind Kind { get; }
        /// <summary>전투·엘리트 문의 구성. 나머지는 null 이다.</summary>
        public string EncounterId { get; }
        /// <summary>엘리트 문의 특성. 특성이 붙지 않는 단계와 나머지는 null 이다.</summary>
        public string TraitId { get; }

        public override bool Equals(object obj) => obj is Door other && Kind == other.Kind && EncounterId == other.EncounterId && TraitId == other.TraitId;
        public override int GetHashCode() => (int)Kind * 397 ^ (EncounterId?.GetHashCode() ?? 0);
        public override string ToString() => Kind + (EncounterId == null ? "" : "(" + EncounterId + (TraitId == null ? "" : "+" + TraitId) + ")");
    }

    /// <summary>
    /// 들어간 방 하나. 전투면 구성과 특성, 이벤트면 어느 이벤트인지와 고른 선택지·굴린 갈래(결과가 전투면 그 구성)를 든다.
    /// </summary>
    public sealed class Room
    {
        public Room(int depth, RoomKind kind, string encounterId = null, string traitId = null, string eventId = null, int? option = null, int? branch = null)
        {
            if (depth < 0) throw new ArgumentException("depth is negative");
            Depth = depth;
            Kind = kind;
            EncounterId = string.IsNullOrEmpty(encounterId) ? null : encounterId;
            TraitId = string.IsNullOrEmpty(traitId) ? null : traitId;
            EventId = string.IsNullOrEmpty(eventId) ? null : eventId;
            Option = option;
            Branch = branch;
        }

        public int Depth { get; }
        public RoomKind Kind { get; }
        public string EncounterId { get; }
        public string TraitId { get; }
        public string EventId { get; }
        /// <summary>이벤트에서 고른 선택지. 고르기 전과 이벤트가 아니면 null 이다.</summary>
        public int? Option { get; }
        /// <summary>굴린 갈래. 고르기 전과 이벤트가 아니면 null 이다.</summary>
        public int? Branch { get; }

        /// <summary>이 방에서 싸우는 노드. 이벤트는 결과가 전투일 때 일반 전투다.</summary>
        public EncounterNode? Node => Kind == RoomKind.Event ? (EncounterId == null ? (EncounterNode?)null : EncounterNode.Battle) : ChapterDef.NodeOf(Kind);

        internal Room With(string encounterId = null, int? option = null, int? branch = null) =>
            new Room(Depth, Kind, encounterId ?? EncounterId, TraitId, EventId, option ?? Option, branch ?? Branch);

        public override bool Equals(object obj) =>
            obj is Room other && Depth == other.Depth && Kind == other.Kind && EncounterId == other.EncounterId && TraitId == other.TraitId &&
            EventId == other.EventId && Option == other.Option && Branch == other.Branch;

        public override int GetHashCode() => Depth * 397 ^ (int)Kind;
    }

    /// <summary>얻은 것 기록의 종류.</summary>
    /// <summary>
    /// 방 하나를 뽑는 자리: 런 시드, 도전 단계, 그 앞에 들어간 방. 뽑을 방의 depth 는 앞 방의 수다.
    /// 갈림길 문, 고정 방, 이벤트 뽑기가 이것 하나를 받는다.
    /// </summary>
    public sealed class AdventureSpot
    {
        public AdventureSpot(int runSeed, int challenge, IReadOnlyList<Room> before)
        {
            RunSeed = runSeed;
            Challenge = challenge;
            Before = before ?? throw new ArgumentException("before is null");
        }

        public int RunSeed { get; }
        public int Challenge { get; }
        public IReadOnlyList<Room> Before { get; }
        public int Depth => Before.Count;

        /// <summary>상태의 다음 방을 뽑는 자리.</summary>
        public static AdventureSpot Next(AdventureState state) => new AdventureSpot(state.RunSeed, state.Challenge, state.Rooms);

        /// <summary>상태의 depth 번째 방을 뽑은 자리.</summary>
        public static AdventureSpot At(AdventureState state, int depth) => new AdventureSpot(state.RunSeed, state.Challenge, state.Rooms.Take(depth).ToList());
    }

    public enum AdventureGainKind
    {
        /// <summary>3택에서 고른 카드. 건너뛰기는 AugmentId 가 null 이다.</summary>
        Card,
        /// <summary>쉼터에서 단련한 카드. Order 는 그 카드의 얻은 순서다.</summary>
        Train,
        /// <summary>고른 유물.</summary>
        Relic,
        /// <summary>이벤트가 준 런 보정.</summary>
        Modifier
    }

    /// <summary>
    /// 얻은 것 하나. 모험의 카드·유물·보정·최대 HP 는 이 기록을 차례로 얹어 구한다. Depth 는 얻은 방이다.
    /// </summary>
    public sealed class AdventureGain
    {
        private AdventureGain(AdventureGainKind kind, int depth, string augmentId, string replacedId, int order, string relicId, StatChange change)
        {
            if (depth < 0) throw new ArgumentException("depth is negative");
            Kind = kind;
            Depth = depth;
            AugmentId = augmentId;
            ReplacedId = replacedId;
            Order = order;
            RelicId = relicId;
            Change = change;
        }

        public static AdventureGain Card(int depth, string augmentId, string replacedId) =>
            new AdventureGain(AdventureGainKind.Card, depth, string.IsNullOrEmpty(augmentId) ? null : augmentId, string.IsNullOrEmpty(replacedId) ? null : replacedId, 0, null, null);

        public static AdventureGain Train(int depth, int order) =>
            order >= 0 ? new AdventureGain(AdventureGainKind.Train, depth, null, null, order, null, null) : throw new ArgumentException("order is negative");

        public static AdventureGain Relic(int depth, string relicId) =>
            !string.IsNullOrEmpty(relicId) ? new AdventureGain(AdventureGainKind.Relic, depth, null, null, 0, relicId, null) : throw new ArgumentException("relicId is empty");

        public static AdventureGain Modifier(int depth, StatChange change) =>
            new AdventureGain(AdventureGainKind.Modifier, depth, null, null, 0, null, change ?? throw new ArgumentException("change is null"));

        public AdventureGainKind Kind { get; }
        public int Depth { get; }
        /// <summary>Card 의 카드. 건너뛰기는 null 이다.</summary>
        public string AugmentId { get; }
        /// <summary>Card 가 칸에서 밀어낸 카드. 없으면 null 이다.</summary>
        public string ReplacedId { get; }
        /// <summary>Train 이 올린 카드의 얻은 순서.</summary>
        public int Order { get; }
        public string RelicId { get; }
        public StatChange Change { get; }

        public override bool Equals(object obj) =>
            obj is AdventureGain other && Kind == other.Kind && Depth == other.Depth && AugmentId == other.AugmentId && ReplacedId == other.ReplacedId &&
            Order == other.Order && RelicId == other.RelicId && SameChange(Change, other.Change);

        private static bool SameChange(StatChange a, StatChange b) =>
            a == null ? b == null : b != null && a.Stat == b.Stat && a.Kind == b.Kind && a.Value.Tenths == b.Value.Tenths;

        public override int GetHashCode() => (int)Kind * 397 ^ Depth;
    }

    public enum AdventureChoiceKind { Door, Relic, SkipRelic, Pick, Skip, Replace, Cancel, EventOption, Continue, TakeCoins, TakeHeal, RestHeal, Train }

    /// <summary>
    /// 플레이어가 낼 수 있는 선택 하나. Index 는 Door 의 문 자리, Relic 의 유물 자리, Pick 의 3택 자리, Replace 의 스킬 칸,
    /// EventOption 의 선택지, Train 의 카드 얻은 순서다. 나머지는 0 이다.
    /// </summary>
    public readonly struct AdventureChoice : IEquatable<AdventureChoice>
    {
        private AdventureChoice(AdventureChoiceKind kind, int index)
        {
            Kind = kind;
            Index = index;
        }

        public AdventureChoiceKind Kind { get; }
        public int Index { get; }

        public static AdventureChoice Door(int door) => new AdventureChoice(AdventureChoiceKind.Door, door);
        public static AdventureChoice Relic(int slot) => new AdventureChoice(AdventureChoiceKind.Relic, slot);
        public static AdventureChoice SkipRelic => new AdventureChoice(AdventureChoiceKind.SkipRelic, 0);
        public static AdventureChoice Pick(int offerSlot) => new AdventureChoice(AdventureChoiceKind.Pick, offerSlot);
        public static AdventureChoice Skip => new AdventureChoice(AdventureChoiceKind.Skip, 0);
        public static AdventureChoice Replace(int skillSlot) => new AdventureChoice(AdventureChoiceKind.Replace, skillSlot);
        public static AdventureChoice Cancel => new AdventureChoice(AdventureChoiceKind.Cancel, 0);
        public static AdventureChoice EventOption(int option) => new AdventureChoice(AdventureChoiceKind.EventOption, option);
        public static AdventureChoice Continue => new AdventureChoice(AdventureChoiceKind.Continue, 0);
        public static AdventureChoice TakeCoins => new AdventureChoice(AdventureChoiceKind.TakeCoins, 0);
        public static AdventureChoice TakeHeal => new AdventureChoice(AdventureChoiceKind.TakeHeal, 0);
        public static AdventureChoice RestHeal => new AdventureChoice(AdventureChoiceKind.RestHeal, 0);
        public static AdventureChoice Train(int order) => new AdventureChoice(AdventureChoiceKind.Train, order);

        private bool HasIndex => Kind == AdventureChoiceKind.Door || Kind == AdventureChoiceKind.Relic || Kind == AdventureChoiceKind.Pick ||
                                 Kind == AdventureChoiceKind.Replace || Kind == AdventureChoiceKind.EventOption || Kind == AdventureChoiceKind.Train;

        public bool Equals(AdventureChoice other) => Kind == other.Kind && Index == other.Index;
        public override bool Equals(object obj) => obj is AdventureChoice other && Equals(other);
        public override int GetHashCode() => (int)Kind * 397 ^ Index;
        public override string ToString() => HasIndex ? Kind + "(" + Index + ")" : Kind.ToString();
    }

    /// <summary>
    /// 모험 하나의 저장 대상 전부(기획서 11-1). 만든 뒤 바뀌지 않는다. 카드·유물·보정·최대 HP 는 <see cref="Gains"/> 에서 구하므로 따로 두지 않는다.
    /// </summary>
    public sealed class AdventureState
    {
        public AdventureState(int runSeed, string chapterId, int challenge, AdventureStart start, AdventurePhase phase, int hp, int coins,
            IEnumerable<Room> rooms, IEnumerable<Door> doors, IEnumerable<AdventureGain> gains, AugmentOffer offer, int? pendingPick, IEnumerable<string> relicOffer)
        {
            if (string.IsNullOrEmpty(chapterId)) throw new ArgumentException("chapterId is empty");
            if (challenge < 0) throw new ArgumentException("challenge is negative");
            RunSeed = runSeed;
            ChapterId = chapterId;
            Challenge = challenge;
            Start = start ?? throw new ArgumentException("start is null");
            Phase = phase;
            Hp = hp;
            Coins = coins;
            Rooms = ReadOnly(rooms, "rooms");
            Doors = ReadOnly(doors, "doors");
            Gains = ReadOnly(gains, "gains");
            Offer = offer;
            PendingPick = pendingPick;
            RelicOffer = ReadOnly(relicOffer, "relicOffer");
        }

        private static IReadOnlyList<T> ReadOnly<T>(IEnumerable<T> items, string name)
        {
            var all = (items ?? Enumerable.Empty<T>()).ToArray();
            if (all.Any(item => item == null)) throw new ArgumentException(name + " has a null value");
            return Array.AsReadOnly(all);
        }

        public int RunSeed { get; }
        public string ChapterId { get; }
        /// <summary>도전 단계(규칙 9). 0 이 보통이고, 모험을 시작할 때 정해 바뀌지 않는다.</summary>
        public int Challenge { get; }
        public AdventureStart Start { get; }
        public AdventurePhase Phase { get; }
        public int Hp { get; }
        public int Coins { get; }
        /// <summary>들어간 방. depth 순서이고 i 번째 방의 depth 는 i 다.</summary>
        public IReadOnlyList<Room> Rooms { get; }
        /// <summary>갈림길 차례의 문. 그 밖의 차례에는 비어 있다.</summary>
        public IReadOnlyList<Door> Doors { get; }
        public IReadOnlyList<AdventureGain> Gains { get; }
        /// <summary>3택과 교체 차례의 3택. 그 밖에는 null 이다.</summary>
        public AugmentOffer Offer { get; }
        public int? PendingPick { get; }
        /// <summary>유물 차례의 유물. 그 밖에는 비어 있다.</summary>
        public IReadOnlyList<string> RelicOffer { get; }

        internal AdventureState With(AdventurePhase? phase = null, int? hp = null, int? coins = null, IEnumerable<Room> rooms = null, IEnumerable<Door> doors = null,
            IEnumerable<AdventureGain> gains = null, AugmentOffer offer = null, int? pendingPick = null, IEnumerable<string> relicOffer = null) =>
            new AdventureState(RunSeed, ChapterId, Challenge, Start, phase ?? Phase, hp ?? Hp, coins ?? Coins, rooms ?? Rooms, doors ?? Enumerable.Empty<Door>(),
                gains ?? Gains, offer, pendingPick, relicOffer ?? Enumerable.Empty<string>());
    }
}
