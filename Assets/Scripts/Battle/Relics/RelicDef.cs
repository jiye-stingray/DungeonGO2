using System;
using System.Collections.Generic;
using System.Linq;

namespace DungeonGO2.Battle.Relics
{
    /// <summary>
    /// 유물 하나(기획서 12-1 RelicDef). 효과는 06 의 패시브, 04 의 보정, 또는 둘 다이고 출처는 Run 이다(12-1 규칙 2-1).
    /// 레벨과 진화는 없다(2-3).
    /// </summary>
    public sealed class RelicDef
    {
        public RelicDef(string id, string name, string description, IEnumerable<SkillDef> passives, IEnumerable<StatChange> modifiers, bool unlockedByDefault, string iconKey)
        {
            if (string.IsNullOrEmpty(id)) throw new ArgumentException("relic id is empty");
            string Fail(string message) => "relic " + id + ": " + message;
            if (string.IsNullOrEmpty(name)) throw new ArgumentException(Fail("name is empty"));
            if (string.IsNullOrEmpty(description)) throw new ArgumentException(Fail("description is empty"));
            var skills = passives?.ToArray() ?? throw new ArgumentException(Fail("passiveIds is null"));
            var changes = modifiers?.ToArray() ?? throw new ArgumentException(Fail("modifiers is null"));
            if (skills.Contains(null) || changes.Contains(null)) throw new ArgumentException(Fail("passiveIds or modifiers has a null value"));
            if (skills.Length + changes.Length == 0) throw new ArgumentException(Fail("a relic needs a passive or a modifier"));
            var active = skills.FirstOrDefault(skill => skill.Kind != SkillKind.Passive);
            if (active != null) throw new ArgumentException(Fail(active.Id + " is not a passive"));
            if (skills.Select(skill => skill.Id).Distinct().Count() != skills.Length) throw new ArgumentException(Fail("passiveIds has a duplicate"));
            if (string.IsNullOrEmpty(iconKey)) throw new ArgumentException(Fail("iconKey is empty"));
            // 보정의 스탯·종류·값의 규칙은 전투의 보정과 같다. 전투에 넣을 수 없는 보정은 정의를 읽을 때 거절한다.
            foreach (var change in changes) ToModifier(change, 0);

            Id = id;
            Name = name;
            Description = description;
            Passives = Array.AsReadOnly(skills);
            Modifiers = Array.AsReadOnly(changes);
            UnlockedByDefault = unlockedByDefault;
            IconKey = iconKey;
        }

        public string Id { get; }
        public string Name { get; }
        /// <summary>효과 한 줄.</summary>
        public string Description { get; }
        public IReadOnlyList<SkillDef> Passives { get; }
        public IReadOnlyList<StatChange> Modifiers { get; }
        /// <summary>false 면 열린 목록에 있어야 나온다(12-1 규칙 1-5).</summary>
        public bool UnlockedByDefault { get; }
        public string IconKey { get; }

        /// <summary>
        /// 패시브를 런 스킬로. 카드와 유물의 패시브는 같은 출처(Run) 안에서 넣은 순서로 발동하므로(12-1 규칙 2-2),
        /// 부르는 쪽이 카드와 유물을 얻은 순서대로 <c>PlayerLoadout.RunSkills</c> 에 넣는다.
        /// </summary>
        public IEnumerable<SkillSetup> RunSkills() => Passives.Select(skill => new SkillSetup(skill, SkillSource.Run));

        /// <summary>보정을 런 보정으로. order 는 카드와 함께 센 얻은 순서이고 보정의 출처 번호가 된다.</summary>
        public IEnumerable<StatModifier> RunModifiers(int order)
        {
            if (order < 0) throw new ArgumentException("order is negative");
            return Modifiers.Select(change => ToModifier(change, order));
        }

        private static StatModifier ToModifier(StatChange change, int order) =>
            new StatModifier(change.Stat, change.Kind, change.Value, new StatSource(StatSourceKind.Run, order));
    }
}
