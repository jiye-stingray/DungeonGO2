using System;
using System.Linq;

namespace DungeonGO2.Battle
{
    /// <summary>피해의 종류. 종류마다 지나는 층이 다르다.</summary>
    public enum DamageKind { Basic, Skill, Dot, True }

    /// <summary>피해 하나의 입력.</summary>
    public sealed class DamageRequest
    {
        public DamageRequest(BattleUnit attacker, BattleUnit target, DamageKind kind)
        {
            Attacker = attacker ?? throw new ArgumentNullException(nameof(attacker));
            Target = target ?? throw new ArgumentNullException(nameof(target));
            if (!Enum.IsDefined(typeof(DamageKind), kind)) throw new ArgumentException("damage kind is unknown");
            Kind = kind;
        }

        /// <summary>스탯을 읽는 유닛. 죽었어도 된다.</summary>
        public BattleUnit Attacker { get; }
        public BattleUnit Target { get; }
        public DamageKind Kind { get; }
        /// <summary>공격자의 지금 공격력 대신 쓰는 부여 시점의 공격력. Dot 에만 넣는다.</summary>
        public int? SnapshotAtk { get; set; }
        /// <summary>공격력에 곱하는 퍼센트.</summary>
        public StatNumber CoefPercent { get; set; } = 100;
        /// <summary>공격력 × 계수 대신 쓰는 고정값. True 에만 넣는다.</summary>
        public int? FlatDamage { get; set; }
        public StatNumber IgnoreDefensePercent { get; set; }
        /// <summary>명중을 판정하지 않는다.</summary>
        public bool Unavoidable { get; set; }
        /// <summary>쉴드를 거치지 않고 HP 를 깎는다.</summary>
        public bool PiercesShield { get; set; }
        /// <summary>원인이 된 공격자의 스킬. 일반 공격이면 null 이다.</summary>
        public SkillInstance Skill { get; set; }
        /// <summary>연출상 발동 주체. 비우면 공격자다.</summary>
        public SourceRef? SourceRef { get; set; }

        internal void Validate()
        {
            CheckCoef(CoefPercent);
            CheckIgnoreDefense(IgnoreDefensePercent);
            if (FlatDamage.HasValue && Kind != DamageKind.True) throw new ArgumentException("flatDamage is only for True damage");
            if (FlatDamage < 1) throw new ArgumentException("flatDamage must be 1 or more");
            if (SnapshotAtk.HasValue && Kind != DamageKind.Dot) throw new ArgumentException("snapshotAtk is only for Dot damage");
            if (SnapshotAtk < 1) throw new ArgumentException("snapshotAtk must be 1 or more");
            if (Skill != null && !Attacker.Skills.Contains(Skill)) throw new ArgumentException("the skill does not belong to the attacker");
        }

        internal static void CheckCoef(StatNumber percent)
        {
            if (percent.Tenths <= 0 || percent.Tenths > 100000)
            {
                throw new ArgumentException("coefPercent must be greater than 0 and at most 10000");
            }
        }

        internal static void CheckIgnoreDefense(StatNumber percent)
        {
            if (percent.Tenths < 0 || percent.Tenths > 1000)
            {
                throw new ArgumentException("ignoreDefensePercent must be between 0 and 100");
            }
        }
    }
}
