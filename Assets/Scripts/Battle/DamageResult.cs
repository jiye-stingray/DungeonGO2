using System;
using System.Collections.Generic;

namespace DungeonGO2.Battle
{
    /// <summary>피해에 곱하는 층. 로그는 이 순서로 적는다.</summary>
    public enum DamageLayer { Defense, Attacker, Target, Crit, Variance }

    /// <summary>
    /// 피해 하나의 결과. Damaged, StatusTicked, Miss 이벤트가 담는다. 빗나가면 수는 모두 0 이고 층은 비어 있다.
    /// 중간 피해는 0.1 아래를 버린 값, 층은 0.1 아래를 반올림한 퍼센트다. 보여 주는 값이라 다시 곱하면 최종 피해와 다를 수 있다.
    /// </summary>
    public sealed class DamageResult
    {
        private static readonly IReadOnlyList<ConditionalBonus> NoBonuses = new ConditionalBonus[0].ToReadOnlyView();

        /// <summary>빗나갔다.</summary>
        internal DamageResult(DamageRequest request)
        {
            Kind = request.Kind;
            SkillInstanceId = request.Skill?.InstanceId;
            IsMiss = true;
            Layers = new ReadOnlyDictionaryView<DamageLayer, StatNumber>(new Dictionary<DamageLayer, StatNumber>());
            ConditionalBonuses = NoBonuses;
        }

        /// <summary>맞았다. 쉴드와 HP 로 가는 몫은 대상의 지금 상태에서 나온다.</summary>
        internal DamageResult(DamageRequest request, bool isCrit, StatNumber baseDamage, StatNumber afterDefense, StatNumber afterBonus,
            StatNumber afterCrit, int finalDamage, IReadOnlyDictionary<DamageLayer, StatNumber> layers, IEnumerable<ConditionalBonus> conditionalBonuses)
        {
            Kind = request.Kind;
            SkillInstanceId = request.Skill?.InstanceId;
            IsCrit = isCrit;
            BaseDamage = baseDamage;
            AfterDefense = afterDefense;
            AfterBonus = afterBonus;
            AfterCrit = afterCrit;
            FinalDamage = finalDamage;
            ShieldAbsorbed = request.PiercesShield ? 0 : Math.Min(request.Target.Shield, finalDamage);
            HpDamage = finalDamage - ShieldAbsorbed;
            TargetHpAfter = Math.Max(0, request.Target.CurrentHp - HpDamage);
            Layers = new ReadOnlyDictionaryView<DamageLayer, StatNumber>(layers);
            ConditionalBonuses = conditionalBonuses == null ? NoBonuses : conditionalBonuses.ToReadOnlyView();
        }

        public DamageKind Kind { get; }
        public int? SkillInstanceId { get; }
        public bool IsMiss { get; }
        public bool IsCrit { get; }
        /// <summary>공격력 × 계수, 또는 고정값.</summary>
        public StatNumber BaseDamage { get; }
        public StatNumber AfterDefense { get; }
        /// <summary>공격 측과 피격 측의 피해 층까지 곱한 피해.</summary>
        public StatNumber AfterBonus { get; }
        public StatNumber AfterCrit { get; }
        /// <summary>편차까지 곱하고 내린 피해. 쉴드가 막기 전이다.</summary>
        public int FinalDamage { get; }
        public int ShieldAbsorbed { get; }
        /// <summary>쉴드를 지나 HP 로 간 피해. 남은 HP 보다 클 수 있다.</summary>
        public int HpDamage { get; }
        public int TargetHpAfter { get; }
        /// <summary>실제로 지난 층만 있다.</summary>
        public IReadOnlyDictionary<DamageLayer, StatNumber> Layers { get; }
        /// <summary>공격 측 피해 층에 더해진 조건부 피해. 주인의 스킬 순서다.</summary>
        public IReadOnlyList<ConditionalBonus> ConditionalBonuses { get; }
    }
}
