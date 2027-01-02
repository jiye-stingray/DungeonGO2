using System;
using System.Collections.Generic;
using System.Linq;

namespace DungeonGO2.Battle
{
    public sealed class BattleUnit
    {
        internal BattleUnit(int unitId, Side side, UnitType unitType, UnitSetup setup, StatLimits limits,
            IEnumerable<SkillSetup> skills, int firstSkillInstanceId)
        {
            UnitId = unitId;
            Side = side;
            UnitType = unitType;
            SourceId = setup.SourceId;
            SlotIndex = setup.SlotIndex;
            StartStats = new StatSheet(setup.BaseStats, setup.Modifiers, limits);
            CurrentStats = StartStats;
            if (setup.StartHp < 1 || setup.StartHp > MaxHp) throw new ArgumentException("startHp must be between 1 and the max HP " + MaxHp);
            StartHp = setup.StartHp ?? MaxHp;
            CurrentHp = StartHp;
            InitialEnergy = setup.InitialEnergy.HasValue ? Math.Min(setup.InitialEnergy.Value, MaxEnergy) : (int?)null;
            Energy = InitialEnergy;
            Skills = Own(skills, firstSkillInstanceId).ToReadOnlyView();
            IsAlive = true;
            Statuses = new ReadOnlyListView<StatusInstance>(StatusList);
            ImmuneCategories = setup.ImmuneCategories.ToArray();
            Pattern = setup.Pattern == null ? null : new PatternCursor(setup.Pattern, Skills);
        }

        public int UnitId { get; }
        public Side Side { get; }
        public UnitType UnitType { get; }
        public string SourceId { get; }
        public int SlotIndex { get; }
        /// <summary>트리거와 규칙이 전투 중 붙인 보정과 뗄 때 쓰는 번호. 붙은 순서다. 상태의 보정은 StatusList 에 있다.</summary>
        internal readonly List<KeyValuePair<int, StatModifier>> Buffs = new List<KeyValuePair<int, StatModifier>>();

        /// <summary>붙은 순서다. 붙이고 떼는 것은 Statuses 만 한다.</summary>
        internal readonly List<StatusInstance> StatusList = new List<StatusInstance>();
        internal readonly StatusCategory[] ImmuneCategories;
        /// <summary>행동 패턴에서의 자리. 패턴이 없으면 null 이다.</summary>
        internal readonly PatternCursor Pattern;

        /// <summary>행동 패턴의 지금 단계. 0 부터이고 패턴이 없으면 null 이다.</summary>
        public int? PatternPhase => Pattern?.Phase;
        /// <summary>지금 단계에서 다음에 할 행동의 자리. 0 부터이고 패턴이 없으면 null 이다.</summary>
        public int? PatternPosition => Pattern?.Position;

        /// <summary>전투를 시작할 때 확정한 스탯과 내역.</summary>
        public StatSheet StartStats { get; }
        /// <summary>전투 중 보정까지 든 지금의 스탯과 내역.</summary>
        public StatSheet CurrentStats { get; internal set; }
        /// <summary>지금의 최종 스탯.</summary>
        public StatBlock Stats => CurrentStats.Final;
        public int MaxHp => Stats[StatType.Hp].Whole;
        public int MaxEnergy => Stats[StatType.EnergyMax].Whole;
        /// <summary>전투를 시작할 때의 HP. 주지 않았으면 시작 최대 HP 다.</summary>
        public int StartHp { get; }
        public int CurrentHp { get; internal set; }
        /// <summary>피해를 HP 보다 먼저 받는다.</summary>
        public int Shield { get; internal set; }
        /// <summary>전투를 시작할 때의 에너지. 에너지가 없는 유닛은 null 이다.</summary>
        public int? InitialEnergy { get; }
        public int? Energy { get; internal set; }
        /// <summary>능동 스킬과 패시브. 출처 순서이고 같은 출처는 얻은 순서다.</summary>
        public IReadOnlyList<SkillInstance> Skills { get; }
        /// <summary>지금 붙어 있는 상태. 붙은 순서다.</summary>
        public IReadOnlyList<StatusInstance> Statuses { get; }
        public bool IsAlive { get; internal set; }

        /// <summary>자기 능동 스킬이고 코스트를 낼 수 있는가.</summary>
        public bool CanUse(SkillInstance skill) => Skills.Contains(skill) && skill.Def.Kind == SkillKind.Active && Energy >= skill.Def.Cost;

        /// <summary>시작 스탯에 지금 붙은 보정을 모두 더해 다시 구한다.</summary>
        internal void RecalculateStats()
        {
            var buffs = Buffs.Select(buff => buff.Value);
            CurrentStats = StartStats.With(buffs.Concat(StatusList.Select(status => status.Modifier).Where(modifier => modifier != null)));
        }

        private IEnumerable<SkillInstance> Own(IEnumerable<SkillSetup> skills, int firstInstanceId)
        {
            var instanceId = firstInstanceId;
            var slot = 0;
            // 정렬은 같은 출처의 얻은 순서를 지킨다.
            foreach (var skill in skills.OrderBy(skill => skill.Source))
            {
                var hasSlot = Side == Side.Ally && skill.Def.Kind == SkillKind.Active;
                yield return new SkillInstance(instanceId++, UnitId, skill, hasSlot ? slot++ : (int?)null);
            }
        }
    }
}
