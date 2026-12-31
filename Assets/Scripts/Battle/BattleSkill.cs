using System;
using System.Linq;

namespace DungeonGO2.Battle
{
    /// <summary>스킬의 임시 정의. 효과 하나와 계수뿐이다.</summary>
    public sealed class SkillDef
    {
        public SkillDef(string id, int cost, TargetType targetType, EffectType effect, int coefPercent)
        {
            if (string.IsNullOrEmpty(id) || id.Any(c => char.IsWhiteSpace(c) || char.IsControl(c)))
            {
                throw new ArgumentException("skill id is empty or has a space or a control character");
            }


            if (cost <= 0) throw new ArgumentException("skill cost must be 1 or more");
            if (!Enum.IsDefined(typeof(TargetType), targetType)) throw new ArgumentException("skill targetType is unknown");
            if (!Enum.IsDefined(typeof(EffectType), effect)) throw new ArgumentException("skill effect is unknown");
            if (coefPercent < 1 || coefPercent > 10000) throw new ArgumentException("skill coefPercent must be between 1 and 10000");
            if (targetType == TargetType.Attacker || (effect == EffectType.Heal) != (targetType == TargetType.Self))
            {
                throw new ArgumentException("skill targetType must be Self for Heal and an enemy type for Damage");
            }

            Id = id;
            Cost = cost;
            TargetType = targetType;
            Effect = effect;
            CoefPercent = coefPercent;
        }

        public string Id { get; }
        public int Cost { get; }
        public TargetType TargetType { get; }
        public EffectType Effect { get; }
        public int CoefPercent { get; }
    }

    /// <summary>전투 안의 스킬 하나.</summary>
    public sealed class SkillInstance
    {
        internal SkillInstance(int instanceId, int ownerUnitId, SkillDef def)
        {
            InstanceId = instanceId;
            OwnerUnitId = ownerUnitId;
            Def = def;
        }

        public int InstanceId { get; }
        public int OwnerUnitId { get; }
        public SkillDef Def { get; }
    }
}
