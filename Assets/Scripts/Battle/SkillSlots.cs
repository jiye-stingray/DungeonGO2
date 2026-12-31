using System;
using System.Collections.Generic;
using System.Linq;

namespace DungeonGO2.Battle
{
    /// <summary>플레이어의 능동 스킬 슬롯. 출처 순서로 앞에서부터 놓이고 남는 자리는 비어 있다.</summary>
    public sealed class SkillSlots
    {
        public const int Count = 4;
        private const int MaxCharacterSkills = 2;
        private const int MaxWeaponSkills = 1;

        internal SkillSlots(IEnumerable<SkillInstance> skills)
        {
            var placed = skills.Where(skill => skill.SlotIndex.HasValue).ToArray();
            InstanceIds = Enumerable.Range(0, Count)
                .Select(slot => placed.FirstOrDefault(skill => skill.SlotIndex == slot)?.InstanceId)
                .ToReadOnlyView();
            LockedCount = placed.Count(skill => skill.Locked);
        }

        /// <summary>슬롯마다 놓인 스킬의 번호. 비면 null 이다.</summary>
        public IReadOnlyList<int?> InstanceIds { get; }
        public int LockedCount { get; }

        /// <summary>플레이어의 능동 스킬이 슬롯에 다 들어가는지 본다.</summary>
        internal static void Validate(IEnumerable<SkillSetup> skills)
        {
            var active = skills.Where(skill => skill.Def.Kind == SkillKind.Active).ToArray();
            foreach (var skill in active)
            {
                if (skill.Source != SkillSource.Character && skill.Source != SkillSource.Weapon && skill.Source != SkillSource.Run)
                {
                    throw new ArgumentException("skills: " + skill.Def.Id + " is active, so its source cannot be " + skill.Source);
                }
            }

            Limit("Character", active.Count(skill => skill.Source == SkillSource.Character), MaxCharacterSkills);
            Limit("Weapon", active.Count(skill => skill.Source == SkillSource.Weapon), MaxWeaponSkills);
            Limit("all sources", active.Length, Count);
        }

        private static void Limit(string from, int count, int max)
        {
            if (count > max) throw new ArgumentException("skills has " + count + " active skills from " + from + ", at most " + max + " are allowed");
        }
    }
}
