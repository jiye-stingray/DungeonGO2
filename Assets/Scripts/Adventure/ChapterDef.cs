using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using DungeonGO2.Battle.Monsters;

namespace DungeonGO2.Adventure
{
    /// <summary>
    /// 방의 종류(기획서 11 규칙 2 의 표). 상점은 가중치에만 있고 만들기 전이라 뽑지 않는다(규칙 2-7).
    /// </summary>
    public enum RoomKind { Battle, Elite, Boss, Event, Treasure, Rest, Shop }

    /// <summary>방이 챕터의 어느 자리인가(규칙 1). 고정 방은 갈림길 없이 들어가고, 갈림길 방은 문을 골라 들어간다.</summary>
    public enum RoomSlot { StageStart, Crossroad, StageEnd, ChapterEnd }

    /// <summary>회복량. 모두 최대 HP 의 % 다.</summary>
    public sealed class ChapterHeal
    {
        public ChapterHeal(int winPercent, int stageEndPercent, int restPercent, int treasurePercent)
        {
            WinPercent = Percent(winPercent, "winPercent");
            StageEndPercent = Percent(stageEndPercent, "stageEndPercent");
            RestPercent = Percent(restPercent, "restPercent");
            TreasurePercent = Percent(treasurePercent, "treasurePercent");
        }

        /// <summary>전투에서 이길 때(규칙 3-3).</summary>
        public int WinPercent { get; }
        /// <summary>스테이지의 마지막 방을 이길 때. 이때는 WinPercent 대신이다(규칙 3-4).</summary>
        public int StageEndPercent { get; }
        /// <summary>쉼터의 쉬기(규칙 8-1).</summary>
        public int RestPercent { get; }
        /// <summary>보물의 회복(규칙 2 표).</summary>
        public int TreasurePercent { get; }

        private static int Percent(int value, string name) =>
            value >= 0 && value <= 100 ? value : throw new ArgumentException(name + " must be between 0 and 100");
    }

    /// <summary>받는 코인(규칙 2 표, 4-1, 12-1 규칙 1-2).</summary>
    public sealed class ChapterCoins
    {
        public ChapterCoins(int battle, int elite, int boss, int relicFallback, int treasure)
        {
            Battle = NotNegative(battle, "battle");
            Elite = NotNegative(elite, "elite");
            Boss = NotNegative(boss, "boss");
            RelicFallback = NotNegative(relicFallback, "relicFallback");
            Treasure = NotNegative(treasure, "treasure");
        }

        /// <summary>일반 전투(이벤트가 연 전투 포함)를 이길 때.</summary>
        public int Battle { get; }
        public int Elite { get; }
        public int Boss { get; }
        /// <summary>엘리트를 이겼는데 보일 유물이 없을 때 대신 주는 코인.</summary>
        public int RelicFallback { get; }
        /// <summary>보물의 코인.</summary>
        public int Treasure { get; }

        private static int NotNegative(int value, string name) => value >= 0 ? value : throw new ArgumentException(name + " is negative");
    }

    /// <summary>
    /// 챕터 하나(기획서 11 ChapterDef). 스테이지 × 방의 자리, 갈림길의 문 수와 가중치, 회복과 코인의 값을 데이터로 둔다.
    /// depth 는 지난 방의 수로 첫 방이 0, 마지막 방(보스)이 <see cref="LastDepth"/> 다(규칙 1-5).
    /// </summary>
    public sealed class ChapterDef
    {
        public ChapterDef(string id, string name, int number, int stageCount, int roomsPerStage, int minDoors, int maxDoors,
            IReadOnlyDictionary<RoomKind, int> roomWeights, string encounterTableId, IEnumerable<string> eventIds, ChapterHeal heal, ChapterCoins coins)
        {
            if (string.IsNullOrEmpty(id)) throw new ArgumentException("chapter id is empty");
            if (string.IsNullOrEmpty(name)) throw new ArgumentException("chapter name is empty");
            if (number < 1) throw new ArgumentException("number must be 1 or more");
            if (stageCount < 1) throw new ArgumentException("stageCount must be 1 or more");
            // 첫 방(전투)과 마지막 방(엘리트, 보스) 사이에 갈림길 방이 둘 이상 있어야 보스 앞 쉼터 규칙(2-8)이 선다.
            if (roomsPerStage < 4) throw new ArgumentException("roomsPerStage must be 4 or more");
            if (minDoors < 2 || maxDoors < minDoors) throw new ArgumentException("doors must be 2 or more and min must not be above max");
            if (roomWeights == null) throw new ArgumentException("roomWeights is null");
            var drawn = new[] { RoomKind.Battle, RoomKind.Elite, RoomKind.Event, RoomKind.Treasure, RoomKind.Rest, RoomKind.Shop };
            var missing = drawn.Where(kind => !roomWeights.ContainsKey(kind)).ToList();
            if (missing.Count > 0) throw new ArgumentException("roomWeights has no " + string.Join(", ", missing));
            if (roomWeights.ContainsKey(RoomKind.Boss)) throw new ArgumentException("roomWeights cannot have Boss; the boss is the last room");
            if (roomWeights.Values.Any(weight => weight < 0)) throw new ArgumentException("roomWeights has a negative weight");
            if (roomWeights[RoomKind.Battle] < 1 || roomWeights[RoomKind.Rest] < 1) throw new ArgumentException("Battle and Rest need a weight above 0");
            if (string.IsNullOrEmpty(encounterTableId)) throw new ArgumentException("encounterTableId is empty");
            var events = (eventIds ?? throw new ArgumentException("eventIds is null")).ToList();
            if (events.Any(string.IsNullOrEmpty)) throw new ArgumentException("eventIds has an empty id");
            if (events.Distinct().Count() != events.Count) throw new ArgumentException("eventIds has a duplicate");

            Id = id;
            Name = name;
            Number = number;
            StageCount = stageCount;
            RoomsPerStage = roomsPerStage;
            MinDoors = minDoors;
            MaxDoors = maxDoors;
            RoomWeights = new ReadOnlyDictionary<RoomKind, int>(drawn.ToDictionary(kind => kind, kind => roomWeights[kind]));
            EncounterTableId = encounterTableId;
            EventIds = events.AsReadOnly();
            Heal = heal ?? throw new ArgumentException("heal is null");
            Coins = coins ?? throw new ArgumentException("coins is null");
        }

        public string Id { get; }
        public string Name { get; }
        /// <summary>몇 번째 챕터인가(1 부터). 적의 챕터 배율에 쓴다(12 규칙 3).</summary>
        public int Number { get; }
        public int StageCount { get; }
        public int RoomsPerStage { get; }
        public int MinDoors { get; }
        public int MaxDoors { get; }
        /// <summary>갈림길 가중치. 상점의 가중치도 적혀 있지만 뽑지 않는다(규칙 2-7).</summary>
        public IReadOnlyDictionary<RoomKind, int> RoomWeights { get; }
        /// <summary>12 의 구성표.</summary>
        public string EncounterTableId { get; }
        /// <summary>나올 수 있는 이벤트. 이 순서로 뽑는다.</summary>
        public IReadOnlyList<string> EventIds { get; }
        public ChapterHeal Heal { get; }
        public ChapterCoins Coins { get; }

        public int RoomCount => StageCount * RoomsPerStage;
        /// <summary>보스 방의 depth.</summary>
        public int LastDepth => RoomCount - 1;

        /// <summary>depth 의 스테이지(0 부터).</summary>
        public int StageOf(int depth) => Depth(depth) / RoomsPerStage;

        /// <summary>depth 가 스테이지의 몇 번째 방인가(0 부터).</summary>
        public int RoomInStage(int depth) => Depth(depth) % RoomsPerStage;

        /// <summary>depth 의 자리: 스테이지의 첫 방은 전투, 마지막 방은 엘리트, 챕터의 마지막 방은 보스, 나머지는 갈림길이다(규칙 1-2 ~ 1-4).</summary>
        public RoomSlot SlotAt(int depth)
        {
            if (Depth(depth) == LastDepth) return RoomSlot.ChapterEnd;
            var room = RoomInStage(depth);
            return room == 0 ? RoomSlot.StageStart : room == RoomsPerStage - 1 ? RoomSlot.StageEnd : RoomSlot.Crossroad;
        }

        /// <summary>보스 바로 앞 갈림길의 depth. 여기에는 쉼터가 언제나 있다(규칙 2-8).</summary>
        public int RestDoorDepth => LastDepth - 1;

        /// <summary>보스 바로 앞 갈림길의 앞 갈림길의 depth. 여기에는 쉼터가 나오지 않는다(규칙 2-8).</summary>
        public int NoRestDoorDepth => LastDepth - 2;

        /// <summary>고정 방(갈림길이 아닌 방)의 종류.</summary>
        public RoomKind FixedKind(int depth)
        {
            switch (SlotAt(depth))
            {
                case RoomSlot.StageStart: return RoomKind.Battle;
                case RoomSlot.StageEnd: return RoomKind.Elite;
                case RoomSlot.ChapterEnd: return RoomKind.Boss;
                default: throw new ArgumentException("depth " + depth + " is a crossroad");
            }
        }

        /// <summary>
        /// 문과 고정 방에 구성이 보이는 종류(전투, 엘리트, 보스)의 노드. 그 밖의 종류는 null 이다.
        /// 이벤트 방은 결과가 전투일 때만 싸우므로 종류만으로 정할 수 없다. 방 하나의 노드는 <see cref="Room.Node"/> 다.
        /// </summary>
        public static EncounterNode? NodeOf(RoomKind kind)
        {
            switch (kind)
            {
                case RoomKind.Battle: return EncounterNode.Battle;
                case RoomKind.Elite: return EncounterNode.Elite;
                case RoomKind.Boss: return EncounterNode.Boss;
                default: return null;
            }
        }

        private int Depth(int depth) => depth >= 0 && depth <= LastDepth ? depth : throw new ArgumentException("depth " + depth + " is outside 0.." + LastDepth);
    }
}
