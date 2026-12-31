using System.Collections.Generic;

namespace DungeonGO2.Battle
{
    /// <summary>피해에 곱하는 층. 로그는 이 순서로 적는다.</summary>
    public enum DamageLayer { Defense, Attacker, Target, Crit, Variance }

    /// <summary>
    /// 피해 하나의 결과. Damaged 와 Miss 이벤트가 담는다. 빗나가면 수는 모두 0 이고 층은 비어 있다.
    /// 중간 피해는 0.1 아래를 버린 값, 층은 0.1 아래를 반올림한 퍼센트다. 보여 주는 값이라 다시 곱하면 최종 피해와 다를 수 있다.
    /// </summary>
    public sealed class DamageResult
    {
        internal DamageResult(DamageRequest request, IReadOnlyDictionary<DamageLayer, StatNumber> layers)
        {
            Kind = request.Kind;
            SkillInstanceId = request.Skill?.InstanceId;
            Layers = new ReadOnlyDictionaryView<DamageLayer, StatNumber>(layers);
        }

        public DamageKind Kind { get; }
        public int? SkillInstanceId { get; }
        public bool IsMiss { get; internal set; }
        public bool IsCrit { get; internal set; }
        /// <summary>공격력 × 계수, 또는 고정값.</summary>
        public StatNumber BaseDamage { get; internal set; }
        public StatNumber AfterDefense { get; internal set; }
        /// <summary>공격 측과 피격 측의 피해 층까지 곱한 피해.</summary>
        public StatNumber AfterBonus { get; internal set; }
        public StatNumber AfterCrit { get; internal set; }
        /// <summary>편차까지 곱하고 내린 피해. 쉴드가 막기 전이다.</summary>
        public int FinalDamage { get; internal set; }
        public int ShieldAbsorbed { get; internal set; }
        /// <summary>쉴드를 지나 HP 로 간 피해. 남은 HP 보다 클 수 있다.</summary>
        public int HpDamage { get; internal set; }
        public int TargetHpAfter { get; internal set; }
        /// <summary>실제로 지난 층만 있다.</summary>
        public IReadOnlyDictionary<DamageLayer, StatNumber> Layers { get; }
    }
}
