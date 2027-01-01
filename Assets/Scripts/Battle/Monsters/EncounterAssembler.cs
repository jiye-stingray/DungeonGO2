using System;
using System.Collections.Generic;
using System.Linq;

namespace DungeonGO2.Battle.Monsters
{
    /// <summary>구성 안의 몬스터 한 마리. 전투 입력과 표시 이름을 함께 든다.</summary>
    public sealed class EncounterFoe
    {
        internal EncounterFoe(MonsterDef monster, EliteTraitDef trait, UnitSetup setup)
        {
            Monster = monster;
            Trait = trait;
            Setup = setup;
        }

        public MonsterDef Monster { get; }
        /// <summary>엘리트 등급에만 붙는다. 없으면 null 이다.</summary>
        public EliteTraitDef Trait { get; }
        public UnitSetup Setup { get; }
        /// <summary>특성의 이름을 앞에 붙인 이름. "재빠른 오크 전사"(12 규칙 7-6).</summary>
        public string Name => Trait == null ? Monster.Name : Trait.Name + " " + Monster.Name;
    }

    /// <summary>조립한 적 진영. 판의 적 자리에 넣는다.</summary>
    public sealed class EncounterParty
    {
        internal EncounterParty(EncounterDef encounter, int depth, int chapter, IEnumerable<EncounterFoe> foes)
        {
            Encounter = encounter;
            Depth = depth;
            Chapter = chapter;
            Foes = Array.AsReadOnly(foes.ToArray());
        }

        public EncounterDef Encounter { get; }
        public int Depth { get; }
        public int Chapter { get; }
        /// <summary>배치 슬롯 순서다.</summary>
        public IReadOnlyList<EncounterFoe> Foes { get; }

        /// <summary>판의 적을 이것으로 바꾼다. 플레이어와 설정은 그대로다.</summary>
        public BattleSetup ApplyTo(BattleSetup setup)
        {
            if (setup == null) throw new ArgumentNullException(nameof(setup));
            setup.Enemies = Foes.Select(foe => foe.Setup).ToList();
            return setup;
        }
    }

    /// <summary>구성 하나를 진행도·챕터·특성에 맞춰 전투의 적 유닛으로 만든다(기획서 12 규칙 1, 3, 5, 7).</summary>
    public static class EncounterAssembler
    {
        /// <param name="trait">엘리트 등급 몬스터에 붙일 특성. 없으면 null 이다. 엘리트가 없는 구성에 주면 거절한다.</param>
        public static EncounterParty Assemble(MonsterBook book, EncounterDef encounter, int depth, int chapter, EliteTraitDef trait = null)
        {
            if (book == null) throw new ArgumentException("book is null");
            if (encounter == null || book.Encounter(encounter.Id) != encounter) throw new ArgumentException("the encounter is not in the book");
            if (!encounter.Depths.Contains(depth)) throw new ArgumentException("encounter " + encounter.Id + " does not appear at depth " + depth);
            var monsters = encounter.MonsterIds.Select(book.Monster).ToArray();
            if (trait != null && monsters.All(monster => monster.UnitType != UnitType.Elite)) throw new ArgumentException("encounter " + encounter.Id + " has no Elite for trait " + trait.Id);

            var foes = monsters.Select((monster, slot) =>
            {
                var own = monster.UnitType == UnitType.Elite ? trait : null;
                return new EncounterFoe(monster, own, Unit(book.Scaling, monster, own, slot, depth, chapter));
            });
            return new EncounterParty(encounter, depth, chapter, foes);
        }

        private static UnitSetup Unit(MonsterScaling scaling, MonsterDef monster, EliteTraitDef trait, int slot, int depth, int chapter)
        {
            var scaled = scaling.Apply(monster.BaseStats, depth, chapter);
            var stats = trait == null ? scaled : new StatBlock(stat =>
                trait.StatChanges.TryGetValue(stat, out var change) ? StatNumber.FromTenths(scaled[stat].Tenths + change.Tenths) : scaled[stat]);
            var skills = monster.Skills.Select(def => new SkillSetup(def, SkillSource.Monster)).ToList();
            if (trait?.Passive != null) skills.Add(new SkillSetup(trait.Passive, SkillSource.Monster));
            return new UnitSetup
            {
                SourceId = monster.Id,
                UnitType = monster.UnitType,
                SlotIndex = slot,
                BaseStats = stats,
                InitialEnergy = monster.InitialEnergy,
                Skills = skills,
                ImmuneCategories = monster.ImmuneCategories.ToList(),
                Pattern = monster.Pattern
            };
        }
    }
}
