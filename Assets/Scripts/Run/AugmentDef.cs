using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using DungeonGO2.Battle;

namespace DungeonGO2.Run
{
    public enum AugmentKind { ActiveSkill, Passive, Stat }

    /// <summary>나올 확률만 정한다. 레벨이 올라도 그대로다.</summary>
    public enum AugmentGrade { Common, Rare, Legendary }

    /// <summary>카드 고르기를 돕는 표시. 나올 확률은 바꾸지 않는다.</summary>
    public enum AugmentTag { Burn, Poison, Stun, Attack, Defense, Heal, Energy }

    /// <summary>카드 한 장의 정의. 스킬 카드는 스킬과 진화한 스킬을, 스탯 카드는 보정과 이름을 가진다.</summary>
    public sealed class AugmentDef
    {
        public const int MaxTags = 2;

        public AugmentDef(string id, AugmentKind kind, AugmentGrade grade, IEnumerable<AugmentTag> tags, SkillDef skill = null, SkillDef evolvedSkill = null,
            IEnumerable<StatChange> modifiers = null, string name = null)
        {
            if (string.IsNullOrEmpty(id) || id.Any(c => char.IsWhiteSpace(c) || char.IsControl(c))) throw new ArgumentException("id is empty or has a space or a control character");
            if (!Enum.IsDefined(typeof(AugmentKind), kind)) throw new ArgumentException("kind is unknown");
            if (!Enum.IsDefined(typeof(AugmentGrade), grade)) throw new ArgumentException("grade is unknown");

            Id = id;
            Kind = kind;
            Grade = grade;
            Tags = Array.AsReadOnly((tags ?? throw new ArgumentException("tags is null")).ToArray());
            Skill = skill;
            EvolvedSkill = evolvedSkill;
            Modifiers = Array.AsReadOnly((modifiers ?? Enumerable.Empty<StatChange>()).ToArray());
            _name = name;

            if (Tags.Count > MaxTags) throw new ArgumentException("tags has more than " + MaxTags);
            if (Tags.Any(tag => !Enum.IsDefined(typeof(AugmentTag), tag))) throw new ArgumentException("tags has an unknown tag");
            if (Tags.Distinct().Count() != Tags.Count) throw new ArgumentException("tags has a duplicate");
            if (kind == AugmentKind.Stat) CheckStat();
            else CheckSkill();
        }

        private readonly string _name;

        public string Id { get; }
        public AugmentKind Kind { get; }
        public AugmentGrade Grade { get; }
        public IReadOnlyList<AugmentTag> Tags { get; }
        /// <summary>레벨 1 과 2 의 스킬. 스탯 카드는 null 이다.</summary>
        public SkillDef Skill { get; }
        /// <summary>진화한 뒤의 스킬. 스탯 카드는 null 이다.</summary>
        public SkillDef EvolvedSkill { get; }
        /// <summary>스탯 카드가 고를 때마다 한 벌씩 더 쌓는 보정. 스킬 카드는 비어 있다.</summary>
        public IReadOnlyList<StatChange> Modifiers { get; }
        /// <summary>스킬 카드는 스킬의 이름, 스탯 카드는 카드에 적은 이름이다.</summary>
        public string Name => Skill?.Name ?? _name;
        public bool IsSkill => Kind != AugmentKind.Stat;

        private void CheckStat()
        {
            if (Skill != null || EvolvedSkill != null) throw new ArgumentException("a Stat augment has no skillId or evolvedSkillId");
            if (Modifiers.Count == 0 || Modifiers.Contains(null)) throw new ArgumentException("modifiers of a Stat augment is empty or has a null value");
            if (string.IsNullOrEmpty(_name)) throw new ArgumentException("name is required for a Stat augment");
            foreach (var modifier in Modifiers)
            {
                // 전투에 넣을 수 있는 보정인지 미리 본다. 퍼센트형 스탯의 Percent 같은 것을 여기서 거절한다.
                new StatModifier(modifier.Stat, modifier.Kind, modifier.Value, new StatSource(StatSourceKind.Run, 0));
            }
        }

        private void CheckSkill()
        {
            if (Skill == null) throw new ArgumentException("skillId is required for " + Kind);
            if (EvolvedSkill == null) throw new ArgumentException("evolvedSkillId is required for " + Kind);
            if (Modifiers.Count != 0) throw new ArgumentException("modifiers is only for a Stat augment");
            if (_name != null) throw new ArgumentException("name is only for a Stat augment, a skill augment uses the skill name");
            if (Skill.Id == EvolvedSkill.Id) throw new ArgumentException("evolvedSkillId must be another skill than skillId");

            var skillKind = Kind == AugmentKind.ActiveSkill ? SkillKind.Active : SkillKind.Passive;
            if (Skill.Kind != skillKind) throw new ArgumentException("skill " + Skill.Id + " must be " + skillKind + " for " + Kind);
            if (EvolvedSkill.Kind != skillKind) throw new ArgumentException("evolved skill " + EvolvedSkill.Id + " must be " + skillKind + " for " + Kind);
            // 진화해도 코스트와 대상 타입은 그대로다(규칙 5-5). 대상 타입은 고를 때 정하는 능동 스킬만 본다. 패시브는 발동이 대상을 정한다.
            if (EvolvedSkill.Cost != Skill.Cost) throw new ArgumentException("evolved skill " + EvolvedSkill.Id + " must keep the cost " + Skill.Cost);
            if (Kind == AugmentKind.ActiveSkill && EvolvedSkill.TargetType != Skill.TargetType)
            {
                throw new ArgumentException("evolved skill " + EvolvedSkill.Id + " must keep the targetType " + Skill.TargetType);
            }
        }
    }

    /// <summary>카드 공통 설정.</summary>
    public sealed class AugmentConfig
    {
        public AugmentConfig(int choices, IReadOnlyDictionary<AugmentGrade, int> gradeWeights, int maxLevel)
        {
            if (choices < 1) throw new ArgumentException("choices must be 1 or more");
            if (gradeWeights == null) throw new ArgumentException("gradeWeights is null");
            var grades = (AugmentGrade[])Enum.GetValues(typeof(AugmentGrade));
            if (gradeWeights.Count != grades.Length || grades.Any(grade => !gradeWeights.ContainsKey(grade)))
            {
                throw new ArgumentException("gradeWeights needs " + string.Join(", ", grades) + " and nothing else");
            }

            // 0 인 등급은 후보가 그 등급뿐일 때 뽑을 수 없게 된다.
            if (gradeWeights.Values.Any(weight => weight < 1)) throw new ArgumentException("gradeWeights must be 1 or more");
            if (gradeWeights.Values.Sum(weight => (long)weight) > int.MaxValue) throw new ArgumentException("gradeWeights is too large");
            if (maxLevel < 2) throw new ArgumentException("maxLevel must be 2 or more");

            Choices = choices;
            GradeWeights = new ReadOnlyDictionary<AugmentGrade, int>(grades.ToDictionary(grade => grade, grade => gradeWeights[grade]));
            MaxLevel = maxLevel;
        }

        /// <summary>한 번에 보여 주는 카드 수.</summary>
        public int Choices { get; }
        public IReadOnlyDictionary<AugmentGrade, int> GradeWeights { get; }
        /// <summary>이 레벨에 이르면 진화한다.</summary>
        public int MaxLevel { get; }
    }

    /// <summary>카드 전부와 공통 설정. 카드 순서는 파일의 순서이고, 같은 등급 안에서 뽑을 때 이 순서를 쓴다.</summary>
    public sealed class AugmentCatalog
    {
        private readonly Dictionary<string, AugmentDef> _byId;
        private readonly Dictionary<string, AugmentDef> _bySkill;

        /// <summary>카드 파일(augments.json)을 읽는다. 카드의 스킬과 진화한 스킬은 skills 에서 찾는다. 잘못된 내용은 ArgumentException 이다.</summary>
        public static AugmentCatalog Read(byte[] json, IReadOnlyDictionary<string, SkillDef> skills) => RunDataReader.Guard(() => RunDataReader.Catalog(json, skills));

        public AugmentCatalog(AugmentConfig config, IEnumerable<AugmentDef> augments)
        {
            Config = config ?? throw new ArgumentException("config is null");
            Augments = Array.AsReadOnly((augments ?? throw new ArgumentException("augments is null")).ToArray());
            if (Augments.Contains(null)) throw new ArgumentException("augments has a null value");

            _byId = new Dictionary<string, AugmentDef>();
            foreach (var augment in Augments)
            {
                if (_byId.ContainsKey(augment.Id)) throw new ArgumentException("augment " + augment.Id + " is defined twice");
                _byId.Add(augment.Id, augment);
            }

            // 진화하기 전의 레벨(1 부터 maxLevel - 1)은 스킬의 레벨표에 있어야 한다(규칙 5-2).
            foreach (var augment in Augments.Where(augment => augment.IsSkill))
            {
                for (var level = 2; level < config.MaxLevel; level++)
                {
                    if (!augment.Skill.Levels.ContainsKey(level)) throw new ArgumentException("augment " + augment.Id + ": skill " + augment.Skill.Id + " has no level " + level + " in levelTable");
                }
            }

            _bySkill = new Dictionary<string, AugmentDef>();
            foreach (var augment in Augments.Where(augment => augment.IsSkill))
            {
                foreach (var skill in new[] { augment.Skill.Id, augment.EvolvedSkill.Id })
                {
                    if (_bySkill.ContainsKey(skill)) throw new ArgumentException("skill " + skill + " is given by two augments");
                    _bySkill.Add(skill, augment);
                }
            }

            // 스탯 카드는 몇 번이든 나오므로, 그 수가 한 번에 보여 주는 수 이상이면 후보가 모자라지 않는다(규칙 4-7).
            var stats = Augments.Count(augment => augment.Kind == AugmentKind.Stat);
            if (stats < config.Choices) throw new ArgumentException("augments needs at least " + config.Choices + " Stat augments, it has " + stats);
        }

        public AugmentConfig Config { get; }
        public IReadOnlyList<AugmentDef> Augments { get; }

        public AugmentDef this[string id] => _byId.TryGetValue(id ?? "", out var augment) ? augment : throw new ArgumentException("unknown augment: " + id);

        public bool Contains(string id) => id != null && _byId.ContainsKey(id);

        /// <summary>그 스킬(레벨 1 이든 진화든)을 주는 카드. 어느 카드도 주지 않으면 null 이다.</summary>
        public AugmentDef OfSkill(string skillId) => skillId != null && _bySkill.TryGetValue(skillId, out var augment) ? augment : null;
    }
}
