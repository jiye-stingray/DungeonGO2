using System.Collections.Generic;
using System.Linq;

namespace DungeonGO2.Battle
{
    public sealed class StatBlock
    {
        public int Hp { get; set; }
        public int Atk { get; set; }
        public int Spd { get; set; }
    }

    public sealed class BattleUnit
    {
        internal BattleUnit(int unitId, Side side, UnitType unitType, UnitSetup setup, int firstSkillInstanceId)
        {
            UnitId = unitId;
            Side = side;
            UnitType = unitType;
            SourceId = setup.SourceId;
            SlotIndex = setup.SlotIndex;
            Stats = new StatBlock { Hp = setup.Stats.Hp, Atk = setup.Stats.Atk, Spd = setup.Stats.Spd };
            CurrentHp = Stats.Hp;
            EnergyConfig = setup.EnergyConfig;
            Energy = EnergyConfig?.InitialEnergy;
            Skills = setup.Skills.Select((def, i) => new SkillInstance(firstSkillInstanceId + i, unitId, def)).ToList().AsReadOnly();
            IsAlive = true;
        }

        public int UnitId { get; }
        public Side Side { get; }
        public UnitType UnitType { get; }
        public string SourceId { get; }
        public int SlotIndex { get; }
        public StatBlock Stats { get; }
        public int CurrentHp { get; internal set; }
        public int Shield { get; internal set; }
        public int? Energy { get; internal set; }
        public EnergyConfig EnergyConfig { get; }
        public IReadOnlyList<SkillInstance> Skills { get; }
        public bool IsAlive { get; internal set; }

        /// <summary>자기 스킬이고 코스트를 낼 수 있는가.</summary>
        public bool CanUse(SkillInstance skill) => Skills.Contains(skill) && Energy >= skill.Def.Cost;
    }
}
