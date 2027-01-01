using System;
using System.Collections.Generic;
using System.Linq;
using DungeonGO2.Battle;

namespace DungeonGO2.Hero
{
    /// <summary>가진 펫 하나와 그 성장(기획서 09 PetInstance). 프로토타입은 레벨 1, 진화 0 이다.</summary>
    public sealed class PetInstance
    {
        public PetInstance(PetDef def, int level = 1, int evolution = 0)
        {
            Def = def ?? throw new ArgumentException("pet is null");
            if (level < 1) throw new ArgumentException("pet " + def.Id + ": level must be 1 or more");
            if (evolution < 0 || evolution > PetDef.MaxEvolution) throw new ArgumentException("pet " + def.Id + ": evolution must be between 0 and " + PetDef.MaxEvolution);
            Level = level;
            Evolution = evolution;
        }

        public PetDef Def { get; }
        public int Level { get; }
        public int Evolution { get; }
    }

    /// <summary>
    /// 전투 하나의 플레이어 쪽 준비물. 캐릭터·무기·펫 장착은 런 밖에서 정하고, 런 스킬·런 보정·시작 HP 는 런이 채운다.
    /// <see cref="PartyAssembler"/> 가 이것으로 전투의 플레이어 유닛과 펫을 만든다.
    /// </summary>
    public sealed class PlayerLoadout
    {
        public CharacterDef Character { get; set; }
        /// <summary>캐릭터 레벨(08 규칙 4). 프로토타입은 1 이다.</summary>
        public int Level { get; set; } = 1;
        /// <summary>무기 스킬. 없으면 null 이고 런에서 채우는 칸이 하나 는다.</summary>
        public SkillDef WeaponSkill { get; set; }
        /// <summary>장착 칸 0 ~ 2 의 펫. 빈 칸은 null 이다.</summary>
        public PetInstance[] Pets { get; set; } = new PetInstance[BattleSetup.MaxCompanions];
        /// <summary>런에서 얻은 스킬. 얻은 순서이고 출처는 Run 이다. 능동 스킬은 런에서 채우는 칸 수까지다.</summary>
        public List<SkillSetup> RunSkills { get; set; } = new List<SkillSetup>();
        /// <summary>런에서 얻은 스탯 보정. 출처는 Run 이다.</summary>
        public List<StatModifier> RunModifiers { get; set; } = new List<StatModifier>();
        /// <summary>앞 전투에서 남은 HP. null 이면 최대 HP 로 시작한다.</summary>
        public int? StartHp { get; set; }
    }

    /// <summary>조립한 플레이어 쪽. 판의 플레이어와 펫 자리에 넣는다.</summary>
    public sealed class Party
    {
        internal Party(UnitSetup player, List<CompanionSetup> companions)
        {
            Player = player;
            Companions = companions;
        }

        public UnitSetup Player { get; }
        /// <summary>장착 칸 순서다.</summary>
        public List<CompanionSetup> Companions { get; }

        /// <summary>판의 플레이어와 펫을 이것으로 바꾼다. 적과 설정은 그대로다.</summary>
        public BattleSetup ApplyTo(BattleSetup setup)
        {
            if (setup == null) throw new ArgumentNullException(nameof(setup));
            setup.Player = Player;
            setup.Companions = Companions;
            return setup;
        }
    }

    /// <summary>캐릭터와 펫 데이터에서 전투의 플레이어 유닛을 만든다(기획서 08, 09). 엔진을 쓰지 않는다.</summary>
    public static class PartyAssembler
    {
        /// <summary>런에서 채우는 능동 스킬 칸 수(08 규칙 2 표).</summary>
        public static int RunSkillSlots(CharacterDef character, bool hasWeapon)
        {
            if (character == null) throw new ArgumentNullException(nameof(character));
            return SkillSlots.Count - character.Skills.Count - (hasWeapon ? 1 : 0);
        }

        public static Party Assemble(PlayerLoadout loadout)
        {
            if (loadout == null) throw new ArgumentNullException(nameof(loadout));
            var character = loadout.Character ?? throw new ArgumentException("the loadout has no character");
            if (loadout.WeaponSkill != null && loadout.WeaponSkill.Kind != SkillKind.Active) throw new ArgumentException("the weapon skill " + loadout.WeaponSkill.Id + " is not active");
            var pets = CheckPets(loadout.Pets);
            var runSkills = loadout.RunSkills ?? throw new ArgumentException("runSkills is null");
            if (runSkills.Contains(null)) throw new ArgumentException("runSkills has a null value");
            var wrongSource = runSkills.FirstOrDefault(skill => skill.Source != SkillSource.Run);
            if (wrongSource != null) throw new ArgumentException("run skill " + wrongSource.Def.Id + " must come from Run, not " + wrongSource.Source);
            var runSlots = RunSkillSlots(character, loadout.WeaponSkill != null);
            var runActive = runSkills.Count(skill => skill.Def.Kind == SkillKind.Active);
            if (runActive > runSlots) throw new ArgumentException("the run fills " + runSlots + " skill slots, not " + runActive);
            var runModifiers = loadout.RunModifiers ?? throw new ArgumentException("runModifiers is null");
            if (runModifiers.Contains(null)) throw new ArgumentException("runModifiers has a null value");
            var wrongModifier = runModifiers.FirstOrDefault(modifier => modifier.Source.Kind != StatSourceKind.Run);
            if (wrongModifier != null) throw new ArgumentException("run modifiers must come from Run, not " + wrongModifier.Source.Kind);

            var skills = character.Skills.Select(def => new SkillSetup(def, SkillSource.Character)).ToList();
            if (loadout.WeaponSkill != null) skills.Add(new SkillSetup(loadout.WeaponSkill, SkillSource.Weapon));
            skills.AddRange(runSkills);

            var player = new UnitSetup
            {
                SourceId = character.Id,
                UnitType = UnitType.Player,
                BaseStats = character.StatsAt(loadout.Level),
                Modifiers = pets.SelectMany(pet => pet.Pet.Def.Modifiers.Select(modifier =>
                        new StatModifier(modifier.Stat, modifier.Kind, modifier.ValueAt(pet.Pet.Level), new StatSource(StatSourceKind.Pet, pet.Slot))))
                    .Concat(runModifiers).ToList(),
                InitialEnergy = character.InitialEnergy,
                Skills = skills,
                StartHp = loadout.StartHp
            };
            var companions = pets.Select(pet => new CompanionSetup
            {
                Slot = pet.Slot,
                PetId = pet.Pet.Def.Id,
                Skills = new List<SkillDef> { pet.Pet.Def.BattleSkillAt(pet.Pet.Evolution) }
            }).ToList();
            return new Party(player, companions);
        }

        /// <summary>장착 칸은 3개이고 같은 펫을 두 칸에 넣을 수 없다(09 규칙 1).</summary>
        private static (int Slot, PetInstance Pet)[] CheckPets(PetInstance[] slots)
        {
            if (slots == null || slots.Length != BattleSetup.MaxCompanions) throw new ArgumentException("pets must have " + BattleSetup.MaxCompanions + " slots");
            var equipped = slots.Select((pet, slot) => (Slot: slot, Pet: pet)).Where(pair => pair.Pet != null).ToArray();
            var twice = equipped.GroupBy(pair => pair.Pet.Def.Id).FirstOrDefault(group => group.Count() > 1);
            if (twice != null) throw new ArgumentException("pet " + twice.Key + " is in two slots");
            return equipped;
        }
    }
}
