using System.Collections.Generic;
using System.Linq;
using DungeonGO2.Battle.Monsters;
using DungeonGO2.Run;

namespace DungeonGO2.Adventure
{
    /// <summary>이벤트 방의 뽑기(기획서 11 규칙 5). 진행과 저장한 상태의 확인이 같은 함수를 쓴다.</summary>
    internal static class EventDraw
    {
        /// <summary>아직 나오지 않은 이벤트. 챕터의 순서다(규칙 5-5).</summary>
        public static IReadOnlyList<string> Remaining(AdventureData data, IReadOnlyList<Room> rooms) =>
            data.Chapter.EventIds.Where(id => rooms.All(room => room.EventId != id)).ToList();

        /// <summary>depth 의 이벤트 문에 들어갈 때 어느 이벤트인지. 남은 것 중 같은 확률이다(이벤트 줄기). before 는 그 앞의 방이다.</summary>
        public static string Pick(AdventureData data, int runSeed, IReadOnlyList<Room> before, int depth)
        {
            var left = Remaining(data, before);
            return left[RunSeeds.Event(runSeed, depth).Range(0, left.Count - 1)];
        }

        /// <summary>
        /// 선택지를 고를 때 갈래를 굴린다(이벤트 결과 줄기). 결과가 전투면 그 depth 의 일반 전투 구성도 같은 줄기로 뽑는다.
        /// 문에 보이지 않는 전투라 갈림길 줄기를 쓰지 않는다. before 는 그 앞의 방이다.
        /// </summary>
        public static (int Branch, string EncounterId) Roll(AdventureData data, int runSeed, IReadOnlyList<Room> before, int depth, EventOption option)
        {
            var random = RunSeeds.EventRoll(runSeed, depth);
            var roll = random.Range(1, 100);
            var branch = 0;
            while ((roll -= option.Branches[branch].Chance) > 0) branch++;
            if (!option.Branches[branch].Fights) return (branch, null);
            var encounter = EncounterDraw.Encounter(data.Monsters, data.Chapter.EncounterTableId, EncounterNode.Battle, depth, Doors.PreviousEncounter(before), null, random);
            return (branch, encounter.Id);
        }
    }
}
