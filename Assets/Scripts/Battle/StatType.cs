using System;
using System.Collections.Generic;

namespace DungeonGO2.Battle
{
    /// <summary>스탯의 키. 내역과 로그는 이 순서로 적는다.</summary>
    public enum StatType
    {
        Hp, Atk, Def, Spd,
        CritRate, CritDmg, Dodge, Accuracy,
        EnergyMax, EnergyGainPerTurn, EnergyGainPerBasic,
        DmgDealt, DmgTaken, SkillDmg, BasicDmg, HealPower, ShieldPower
    }

    public static class StatTypes
    {
        public static readonly IReadOnlyList<StatType> All = ((StatType[])Enum.GetValues(typeof(StatType))).ToReadOnlyView();

        /// <summary>
        /// 값 자체가 퍼센트인 스탯. 포인트 더하기만 받고 소수 1자리를 지킨다.
        /// 나머지는 수치형이고 퍼센트 보정도 받으며 최종값은 정수다.
        /// </summary>
        public static bool IsPercent(this StatType stat)
        {
            switch (stat)
            {
                case StatType.Hp:
                case StatType.Atk:
                case StatType.Def:
                case StatType.Spd:
                case StatType.EnergyMax:
                case StatType.EnergyGainPerTurn:
                case StatType.EnergyGainPerBasic:
                    return false;
                default:
                    return true;
            }
        }
    }
}
