using System;
using System.Collections.Generic;
using System.Linq;
using DungeonGO2.Battle;
using DungeonGO2.Battle.Monsters;
using DungeonGO2.Run;

namespace DungeonGO2.Adventure
{
    /// <summary>
    /// 갈림길의 문 묶음(기획서 11 규칙 2)과 고정 방의 구성. 난수는 (런 시드, depth)의 갈림길 줄기 하나를 차례대로 쓴다.
    /// 뽑기와 저장한 문의 확인(<see cref="Check"/>)이 같은 규칙을 쓴다.
    /// </summary>
    public static class Doors
    {
        /// <summary>한 갈림길에 전투 문은 둘까지다. 둘째는 첫째와 다른 구성일 때만 나온다(규칙 2-3).</summary>
        public const int MaxBattleDoors = 2;

        /// <summary>depth 의 갈림길 문 묶음을 뽑는다. rooms 는 지금까지 들어간 방이다.</summary>
        public static IReadOnlyList<Door> Draw(AdventureData data, int runSeed, int challenge, IReadOnlyList<Room> rooms, int depth)
        {
            var chapter = data.Chapter;
            if (chapter.SlotAt(depth) != RoomSlot.Crossroad) throw new ArgumentException("depth " + depth + " is not a crossroad");
            var random = RunSeeds.Map(runSeed, depth);
            var count = random.Range(chapter.MinDoors, chapter.MaxDoors);

            var kinds = new List<RoomKind> { RoomKind.Battle };
            if (depth == chapter.RestDoorDepth) kinds.Add(RoomKind.Rest);
            while (kinds.Count < count)
            {
                var pool = chapter.RoomWeights.Where(pair => pair.Value > 0 && CanAdd(data, rooms, depth, kinds, pair.Key)).ToList();
                if (pool.Count == 0) break;
                var roll = random.Range(1, pool.Sum(pair => pair.Value));
                kinds.Add(pool.First(pair => (roll -= pair.Value) <= 0).Key);
            }

            var doors = new List<Door>();
            foreach (var kind in kinds)
            {
                var node = ChapterDef.NodeOf(kind);
                if (kind == RoomKind.Event || node == null)
                {
                    doors.Add(new Door(kind));
                    continue;
                }

                var taken = doors.Where(door => door.EncounterId != null).Select(door => door.EncounterId).ToList();
                var encounter = EncounterDraw.Encounter(data.Monsters, chapter.EncounterTableId, node.Value, depth, PreviousEncounter(rooms), taken, random);
                doors.Add(new Door(kind, encounter.Id, TraitFor(data, challenge, rooms, depth, encounter, random)));
            }

            for (var i = doors.Count - 1; i > 0; i--)
            {
                var j = random.Range(0, i);
                (doors[i], doors[j]) = (doors[j], doors[i]);
            }

            return doors.AsReadOnly();
        }

        /// <summary>고정 방(스테이지 첫 방, 스테이지 마지막 엘리트, 보스)에 들어갈 때 그 방을 만든다. 구성은 그 depth 의 갈림길 줄기로 뽑는다(12 규칙 2-4).</summary>
        public static Room FixedRoom(AdventureData data, int runSeed, int challenge, IReadOnlyList<Room> rooms, int depth)
        {
            var chapter = data.Chapter;
            var kind = chapter.FixedKind(depth);
            var random = RunSeeds.Map(runSeed, depth);
            var encounter = EncounterDraw.Encounter(data.Monsters, chapter.EncounterTableId, ChapterDef.NodeOf(kind).Value, depth, PreviousEncounter(rooms), null, random);
            return new Room(depth, kind, encounter.Id, TraitFor(data, challenge, rooms, depth, encounter, random));
        }

        /// <summary>
        /// 문 묶음이 규칙 2 를 지키는지 본다. 맞지 않으면 ArgumentException 이다. 저장한 문을 이을 때와 뽑기의 시험이 쓴다.
        /// 문 수, 전투 문, 종류 중복, 첫 스테이지 엘리트, 앞 방과 같은 종류, 상점, 보스 앞 쉼터, 남은 이벤트, 구성과 특성.
        /// </summary>
        public static void Check(AdventureData data, int challenge, IReadOnlyList<Room> rooms, int depth, IReadOnlyList<Door> doors)
        {
            var chapter = data.Chapter;
            if (chapter.SlotAt(depth) != RoomSlot.Crossroad) throw new ArgumentException("depth " + depth + " is not a crossroad");
            if (doors == null || doors.Count == 0 || doors.Count > chapter.MaxDoors) throw new ArgumentException("a crossroad has 1 to " + chapter.MaxDoors + " doors");
            var battles = doors.Where(door => door.Kind == RoomKind.Battle).ToList();
            if (battles.Count == 0) throw new ArgumentException("a crossroad has a battle door");
            if (battles.Count > MaxBattleDoors || battles.Select(door => door.EncounterId).Distinct().Count() != battles.Count)
            {
                throw new ArgumentException("a crossroad has at most " + MaxBattleDoors + " battle doors with different encounters");
            }

            var others = doors.Where(door => door.Kind != RoomKind.Battle).Select(door => door.Kind).ToList();
            if (others.Distinct().Count() != others.Count) throw new ArgumentException("a crossroad has one door of each kind");
            if (doors.Any(door => door.Kind == RoomKind.Boss || door.Kind == RoomKind.Shop)) throw new ArgumentException("a crossroad has no boss or shop door");
            if (doors.Any(door => door.Kind == RoomKind.Elite) && chapter.StageOf(depth) == 0) throw new ArgumentException("the first stage has no elite door");
            var previous = rooms.Count > 0 ? rooms[rooms.Count - 1].Kind : (RoomKind?)null;
            if (IsNoRepeat(previous) && doors.Any(door => door.Kind == previous)) throw new ArgumentException("a crossroad right after " + previous + " has no " + previous + " door");
            if (depth == chapter.RestDoorDepth && doors.All(door => door.Kind != RoomKind.Rest)) throw new ArgumentException("the crossroad before the boss has a rest door");
            if (depth == chapter.NoRestDoorDepth && doors.Any(door => door.Kind == RoomKind.Rest)) throw new ArgumentException("the crossroad two before the boss has no rest door");
            if (doors.Any(door => door.Kind == RoomKind.Event) && RemainingEvents(data, rooms).Count == 0) throw new ArgumentException("no event is left for an event door");
            if (doors.Any(door => chapter.RoomWeights[door.Kind] == 0)) throw new ArgumentException("a door kind has weight 0");

            var previousTrait = PreviousTrait(rooms);
            var traits = data.Monsters.Traits.AppliesAt(chapter.StageOf(depth), challenge);
            foreach (var door in doors)
            {
                var node = door.Kind == RoomKind.Event ? null : ChapterDef.NodeOf(door.Kind);
                if (node == null)
                {
                    if (door.EncounterId != null || door.TraitId != null) throw new ArgumentException(door.Kind + " door has no encounter");
                    continue;
                }

                if (data.Monsters.Candidates(chapter.EncounterTableId, node.Value, depth).All(encounter => encounter.Id != door.EncounterId))
                {
                    throw new ArgumentException("encounter " + door.EncounterId + " is not a " + node + " encounter at depth " + depth);
                }

                CheckTrait(data, traits && node == EncounterNode.Elite, previousTrait, door.EncounterId, door.TraitId);
            }
        }

        /// <summary>고정 방이 그 자리에 맞는지 본다.</summary>
        public static void CheckFixed(AdventureData data, int challenge, IReadOnlyList<Room> before, Room room)
        {
            var chapter = data.Chapter;
            if (room.Kind != chapter.FixedKind(room.Depth)) throw new ArgumentException("room " + room.Depth + " must be " + chapter.FixedKind(room.Depth));
            var node = ChapterDef.NodeOf(room.Kind).Value;
            if (data.Monsters.Candidates(chapter.EncounterTableId, node, room.Depth).All(encounter => encounter.Id != room.EncounterId))
            {
                throw new ArgumentException("encounter " + room.EncounterId + " is not a " + node + " encounter at depth " + room.Depth);
            }

            CheckTrait(data, node == EncounterNode.Elite && data.Monsters.Traits.AppliesAt(chapter.StageOf(room.Depth), challenge), PreviousTrait(before),
                room.EncounterId, room.TraitId);
        }

        private static void CheckTrait(AdventureData data, bool applies, string previousTrait, string encounterId, string traitId)
        {
            if (!(applies && HasElite(data, encounterId)))
            {
                if (traitId != null) throw new ArgumentException("encounter " + encounterId + " has no trait here");
                return;
            }

            if (traitId == null) throw new ArgumentException("encounter " + encounterId + " needs a trait");
            _ = data.Monsters.Traits[traitId];
            if (traitId == previousTrait) throw new ArgumentException("trait " + traitId + " repeats the previous elite");
        }

        private static bool HasElite(AdventureData data, string encounterId) =>
            data.Monsters.Encounter(encounterId).MonsterIds.Any(id => data.Monsters.Monster(id).UnitType == UnitType.Elite);

        /// <summary>남은 자리에 그 종류를 더할 수 있는가(규칙 2-3, 2-5 ~ 2-8, 5-5).</summary>
        private static bool CanAdd(AdventureData data, IReadOnlyList<Room> rooms, int depth, IReadOnlyList<RoomKind> kinds, RoomKind kind)
        {
            var chapter = data.Chapter;
            switch (kind)
            {
                case RoomKind.Boss:
                case RoomKind.Shop:
                    return false;
                case RoomKind.Battle:
                    return kinds.Count(taken => taken == RoomKind.Battle) < MaxBattleDoors && BattleChoices(data, rooms, depth) >= MaxBattleDoors;
                case RoomKind.Elite:
                    if (chapter.StageOf(depth) == 0) return false;
                    break;
                case RoomKind.Rest:
                    if (depth == chapter.NoRestDoorDepth) return false;
                    break;
                case RoomKind.Event:
                    if (RemainingEvents(data, rooms).Count == 0) return false;
                    break;
            }

            if (kinds.Contains(kind)) return false;
            var previous = rooms.Count > 0 ? rooms[rooms.Count - 1].Kind : (RoomKind?)null;
            return !(IsNoRepeat(previous) && previous == kind);
        }

        /// <summary>그 depth 의 전투 문이 고를 수 있는 구성 수. 바로 앞 구성은 다른 것이 있을 때만 빠진다.</summary>
        private static int BattleChoices(AdventureData data, IReadOnlyList<Room> rooms, int depth)
        {
            var all = data.Monsters.Candidates(data.Chapter.EncounterTableId, EncounterNode.Battle, depth);
            var previous = PreviousEncounter(rooms);
            var left = all.Count(encounter => encounter.Id != previous);
            return left > 0 ? left : all.Count;
        }

        /// <summary>바로 앞에서 지난 이벤트·보물·쉼터는 다음 갈림길에 나오지 않는다(규칙 2-6).</summary>
        private static bool IsNoRepeat(RoomKind? kind) => kind == RoomKind.Event || kind == RoomKind.Treasure || kind == RoomKind.Rest;

        /// <summary>바로 앞 전투의 구성. 이벤트가 연 전투도 든다.</summary>
        internal static string PreviousEncounter(IReadOnlyList<Room> rooms) => rooms.LastOrDefault(room => room.EncounterId != null)?.EncounterId;

        /// <summary>바로 앞 엘리트의 특성.</summary>
        internal static string PreviousTrait(IReadOnlyList<Room> rooms) => rooms.LastOrDefault(room => room.TraitId != null)?.TraitId;

        /// <summary>아직 나오지 않은 이벤트. 챕터의 순서다.</summary>
        internal static IReadOnlyList<string> RemainingEvents(AdventureData data, IReadOnlyList<Room> rooms) =>
            data.Chapter.EventIds.Where(id => rooms.All(room => room.EventId != id)).ToList();

        /// <summary>엘리트 구성에 특성이 붙는 단계면 바로 앞 엘리트와 다른 특성을 뽑는다(12 규칙 7).</summary>
        private static string TraitFor(AdventureData data, int challenge, IReadOnlyList<Room> rooms, int depth, EncounterDef encounter, BattleRandom random)
        {
            if (encounter.Node != EncounterNode.Elite || !HasElite(data, encounter.Id) || !data.Monsters.Traits.AppliesAt(data.Chapter.StageOf(depth), challenge)) return null;
            return EncounterDraw.Trait(data.Monsters.Traits, PreviousTrait(rooms), random).Id;
        }
    }
}
