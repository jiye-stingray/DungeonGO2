using System;
using System.Collections.Generic;
using System.Linq;

namespace DungeonGO2.Battle.Monsters
{
    /// <summary>싸우는 노드의 종류(기획서 11 NodeType 중 전투 셋). 모험 규칙의 노드 종류가 이것으로 구성표를 찾는다.</summary>
    public enum EncounterNode { Battle, Elite, Boss }

    /// <summary>진행도 범위. 양 끝을 포함한다.</summary>
    public readonly struct DepthRange
    {
        /// <summary>진행도의 상한. 빠진 진행도를 하나씩 세어 보는 검사가 끝없이 돌지 않게 한다.</summary>
        public const int MaxDepth = 999;

        public DepthRange(int min, int max)
        {
            if (min < 0) throw new ArgumentException("minDepth is negative");
            if (max < min) throw new ArgumentException("maxDepth is lower than minDepth");
            if (max > MaxDepth) throw new ArgumentException("maxDepth must be " + MaxDepth + " or less");
            Min = min;
            Max = max;
        }

        public int Min { get; }
        public int Max { get; }

        public bool Contains(int depth) => depth >= Min && depth <= Max;
    }

    /// <summary>적 구성 하나(기획서 12 EncounterDef). 몬스터는 배치 슬롯 순서다(12 규칙 2-1).</summary>
    public sealed class EncounterDef
    {
        public EncounterDef(string id, string tableId, EncounterNode node, IEnumerable<string> monsterIds, DepthRange depths, int weight)
        {
            if (string.IsNullOrEmpty(id)) throw new ArgumentException("encounter id is empty");
            if (string.IsNullOrEmpty(tableId)) throw new ArgumentException("encounter " + id + ": tableId is empty");
            if (!Enum.IsDefined(typeof(EncounterNode), node)) throw new ArgumentException("encounter " + id + ": nodeType is unknown");
            var monsters = monsterIds?.ToArray() ?? throw new ArgumentException("encounter " + id + ": monsterIds is null");
            if (monsters.Length == 0 || monsters.Any(string.IsNullOrEmpty)) throw new ArgumentException("encounter " + id + ": monsterIds is empty or has an empty value");
            if (weight < 1) throw new ArgumentException("encounter " + id + ": weight must be 1 or more");
            Id = id;
            TableId = tableId;
            Node = node;
            MonsterIds = Array.AsReadOnly(monsters);
            Depths = depths;
            Weight = weight;
        }

        public string Id { get; }
        public string TableId { get; }
        public EncounterNode Node { get; }
        public IReadOnlyList<string> MonsterIds { get; }
        /// <summary>나올 수 있는 진행도(12 규칙 2-2).</summary>
        public DepthRange Depths { get; }
        public int Weight { get; }
    }

    /// <summary>챕터 하나의 구성표. 노드마다 구성이 빠짐없이 있어야 하는 진행도를 가진다(12 규칙 2-5).</summary>
    public sealed class EncounterTable
    {
        public EncounterTable(string id, IReadOnlyDictionary<EncounterNode, DepthRange> required)
        {
            if (string.IsNullOrEmpty(id)) throw new ArgumentException("encounter table id is empty");
            if (required == null || required.Count == 0) throw new ArgumentException("encounter table " + id + ": depths is empty");
            Id = id;
            Required = new ReadOnlyDictionaryView<EncounterNode, DepthRange>(required.OrderBy(pair => pair.Key).ToDictionary(pair => pair.Key, pair => pair.Value));
        }

        public string Id { get; }
        /// <summary>그 노드가 나올 수 있는 진행도. 이 안의 모든 진행도에 맞는 구성이 있어야 한다.</summary>
        public IReadOnlyDictionary<EncounterNode, DepthRange> Required { get; }
    }
}
