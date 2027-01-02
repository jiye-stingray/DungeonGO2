using System;

namespace DungeonGO2.Battle
{
    /// <summary>Flat 은 더하고 Percent 는 모아서 한 번 곱한다. 퍼센트형 스탯에는 Flat 이 퍼센트 포인트다.</summary>
    public enum ModifierKind { Flat, Percent }

    /// <summary>보정이 온 곳. Buff 는 전투 중에만, 나머지는 전투 밖에서만 붙는다. 내역은 이 순서로 적는다.</summary>
    public enum StatSourceKind { Equipment, Pet, Talent, Run, Buff }

    /// <summary>보정을 준 것 하나. 번호는 종류마다 따로 센다.</summary>
    public readonly struct StatSource
    {
        public StatSource(StatSourceKind kind, int id)
        {
            if (!Enum.IsDefined(typeof(StatSourceKind), kind)) throw new ArgumentException("modifier source is unknown");
            Kind = kind;
            Id = id;
        }

        public StatSourceKind Kind { get; }
        public int Id { get; }
    }

    /// <summary>스탯 보정 하나. 음수면 줄인다.</summary>
    public sealed class StatModifier
    {
        public StatModifier(StatType stat, ModifierKind kind, StatNumber value, StatSource source)
        {
            if (!Enum.IsDefined(typeof(StatType), stat)) throw new ArgumentException("modifier stat is unknown");
            if (!Enum.IsDefined(typeof(ModifierKind), kind)) throw new ArgumentException("modifier kind is unknown");
            if (kind == ModifierKind.Percent && stat.IsPercent())
            {
                throw new ArgumentException("modifier kind of " + stat + " must be Flat");
            }

            Stat = stat;
            Kind = kind;
            Value = value.InRange();
            Source = source;
        }

        public StatType Stat { get; }
        public ModifierKind Kind { get; }
        public StatNumber Value { get; }
        public StatSource Source { get; }
    }
}
