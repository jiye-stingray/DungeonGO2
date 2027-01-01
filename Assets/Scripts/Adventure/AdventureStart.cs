using System;
using System.Collections.Generic;
using System.Linq;
using DungeonGO2.Battle;
using DungeonGO2.Run;

namespace DungeonGO2.Adventure
{
    /// <summary>모험을 시작할 때 고정하는 펫 하나. 진화한 펫은 아직 조립하지 않으므로 받지 않는다.</summary>
    public sealed class StartPet
    {
        public StartPet(string petId, int level)
        {
            if (string.IsNullOrEmpty(petId)) throw new ArgumentException("petId is empty");
            if (level < 1) throw new ArgumentException("pet level must be 1 or more");
            PetId = petId;
            Level = level;
        }

        public string PetId { get; }
        public int Level { get; }

        public override bool Equals(object obj) => obj is StartPet other && PetId == other.PetId && Level == other.Level;
        public override int GetHashCode() => PetId.GetHashCode() * 31 + Level;
    }

    /// <summary>
    /// 모험을 시작할 때 복사해 두는 캐릭터·레벨·무기·펫(기획서 11 규칙 6-1). 모험 중에 런 밖 상태가 바뀌어도 이것은 바뀌지 않는다.
    /// 펫은 칸 순서이고 빈 칸은 null 이다.
    /// </summary>
    public sealed class AdventureStart
    {
        public AdventureStart(string characterId, int level, string weaponSkillId, IEnumerable<StartPet> pets)
        {
            if (string.IsNullOrEmpty(characterId)) throw new ArgumentException("characterId is empty");
            if (level < 1) throw new ArgumentException("level must be 1 or more");
            var slots = (pets ?? Enumerable.Empty<StartPet>()).ToArray();
            if (slots.Length > BattleSetup.MaxCompanions) throw new ArgumentException("at most " + BattleSetup.MaxCompanions + " pet slots");
            var ids = slots.Where(pet => pet != null).Select(pet => pet.PetId).ToArray();
            if (ids.Distinct().Count() != ids.Length) throw new ArgumentException("the same pet is in two slots");
            CharacterId = characterId;
            Level = level;
            WeaponSkillId = string.IsNullOrEmpty(weaponSkillId) ? null : weaponSkillId;
            Pets = Array.AsReadOnly(slots.Concat(Enumerable.Repeat<StartPet>(null, BattleSetup.MaxCompanions - slots.Length)).ToArray());
        }

        /// <summary>시험 런의 시작 구성과 같은 것. 펫은 레벨 1 이다.</summary>
        public static AdventureStart Of(RunStart start)
        {
            if (start == null) throw new ArgumentException("start is null");
            return new AdventureStart(start.CharacterId, start.Level, start.WeaponSkillId, start.PetIds.Select(id => new StartPet(id, 1)));
        }

        public string CharacterId { get; }
        public int Level { get; }
        /// <summary>무기 스킬. 없으면 null 이다.</summary>
        public string WeaponSkillId { get; }
        /// <summary>펫 칸. 길이는 언제나 <see cref="BattleSetup.MaxCompanions"/> 이고 빈 칸은 null 이다.</summary>
        public IReadOnlyList<StartPet> Pets { get; }

        public override bool Equals(object obj) =>
            obj is AdventureStart other && CharacterId == other.CharacterId && Level == other.Level && WeaponSkillId == other.WeaponSkillId &&
            Pets.SequenceEqual(other.Pets);

        public override int GetHashCode() => CharacterId.GetHashCode() * 31 + Level;
    }
}
