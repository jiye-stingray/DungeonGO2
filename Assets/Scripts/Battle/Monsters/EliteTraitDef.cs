using System;
using System.Collections.Generic;
using System.Linq;

namespace DungeonGO2.Battle.Monsters
{
    /// <summary>
    /// 엘리트 특성 하나(기획서 12 EliteTraitDef, 규칙 7). 기본값에 더하는 값이나 패시브 하나로 만든다(7-5).
    /// 이름은 전투에서 몬스터 이름 앞에 붙는다(7-6).
    /// </summary>
    public sealed class EliteTraitDef
    {
        public EliteTraitDef(string id, string name, IReadOnlyDictionary<StatType, StatNumber> statChanges, SkillDef passive)
        {
            if (string.IsNullOrEmpty(id)) throw new ArgumentException("elite trait id is empty");
            if (string.IsNullOrEmpty(name)) throw new ArgumentException("elite trait " + id + ": name is empty");
            var changes = statChanges ?? throw new ArgumentException("elite trait " + id + ": statChanges is null");
            if (changes.Keys.Any(stat => !Enum.IsDefined(typeof(StatType), stat))) throw new ArgumentException("elite trait " + id + ": statChanges has an unknown stat");
            if (changes.Values.Any(value => value.Tenths == 0)) throw new ArgumentException("elite trait " + id + ": a stat change of 0 does nothing");
            // 에너지가 바뀌면 그 몬스터의 패턴을 낼 수 있는지가 달라진다. 특성은 패턴을 건드리지 않는다.
            if (changes.Keys.Any(BattleSetup.EnergyStats.Contains)) throw new ArgumentException("elite trait " + id + ": energy stats cannot change");
            if (changes.Count == 0 == (passive == null)) throw new ArgumentException("elite trait " + id + ": give statChanges or one passive, not both");
            if (passive != null && passive.Kind != SkillKind.Passive) throw new ArgumentException("elite trait " + id + ": " + passive.Id + " is not a passive");
            Id = id;
            Name = name;
            StatChanges = new ReadOnlyDictionaryView<StatType, StatNumber>(changes.OrderBy(pair => pair.Key).ToDictionary(pair => pair.Key, pair => pair.Value));
            Passive = passive;
        }

        public string Id { get; }
        public string Name { get; }
        /// <summary>진행도 배율을 곱한 기본값에 더한다. 퍼센트형 스탯은 퍼센트 포인트다.</summary>
        public IReadOnlyDictionary<StatType, StatNumber> StatChanges { get; }
        public SkillDef Passive { get; }

        /// <summary>stats 에 스탯 변경을 더한 것. 바꾸지 않는 스탯은 그대로다.</summary>
        public StatBlock ApplyTo(StatBlock stats)
        {
            if (stats == null) throw new ArgumentException("stats is null");
            return new StatBlock(stat => StatChanges.TryGetValue(stat, out var change) ? StatNumber.FromTenths(stats[stat].Tenths + change.Tenths) : stats[stat]);
        }
    }

    /// <summary>특성 목록과 붙는 때(12 규칙 7-2).</summary>
    public sealed class EliteTraits
    {
        public EliteTraits(IEnumerable<EliteTraitDef> traits, int firstStageChallenge)
        {
            var all = traits?.ToArray() ?? throw new ArgumentException("traits is null");
            // 바로 앞 엘리트의 특성을 빼고도 뽑을 것이 있어야 한다(12 규칙 7-4).
            if (all.Length < 2 || all.Contains(null)) throw new ArgumentException("traits needs 2 or more and no null value");
            var twice = all.GroupBy(trait => trait.Id).FirstOrDefault(group => group.Count() > 1);
            if (twice != null) throw new ArgumentException("elite trait " + twice.Key + " is defined twice");
            if (firstStageChallenge < 0) throw new ArgumentException("firstStageChallenge is negative");
            Traits = Array.AsReadOnly(all);
            FirstStageChallenge = firstStageChallenge;
        }

        /// <summary>파일 순서. 뽑기가 이 순서를 쓴다.</summary>
        public IReadOnlyList<EliteTraitDef> Traits { get; }
        /// <summary>첫 스테이지의 엘리트도 특성을 가지는 도전 단계(11 규칙 9).</summary>
        public int FirstStageChallenge { get; }

        public EliteTraitDef this[string id] => Traits.FirstOrDefault(trait => trait.Id == id) ?? throw new ArgumentException("unknown elite trait: " + id);

        /// <summary>스테이지(0 부터)와 도전 단계에서 엘리트가 특성을 가지는가. 첫 스테이지는 도전 단계가 닿아야 한다.</summary>
        public bool AppliesAt(int stageIndex, int challenge)
        {
            if (stageIndex < 0) throw new ArgumentException("stageIndex is negative");
            if (challenge < 0) throw new ArgumentException("challenge is negative");
            return stageIndex > 0 || challenge >= FirstStageChallenge;
        }
    }
}
