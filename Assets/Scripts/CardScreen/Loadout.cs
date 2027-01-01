using System;
using System.Collections.Generic;
using System.Linq;
using DungeonGO2.Battle;
using DungeonGO2.Run;

namespace DungeonGO2.CardScreen
{
    /// <summary>스킬 칸 하나. 빈칸이면 Skill 이 null 이다.</summary>
    public sealed class SlotView
    {
        public SlotView(SkillDef skill, SkillSource source, OwnedAugment card, bool evolved)
        {
            Skill = skill;
            Source = source;
            Card = card;
            Evolved = evolved;
        }

        public SkillDef Skill { get; }
        public SkillSource Source { get; }
        /// <summary>런 칸이면 그 칸의 카드. 잠긴 칸과 빈칸은 null 이다.</summary>
        public OwnedAugment Card { get; }
        public bool Evolved { get; }
        public bool IsEmpty => Skill == null;
        /// <summary>캐릭터·무기 스킬이라 바꿀 수 없는 칸.</summary>
        public bool Locked => Skill != null && Card == null;
    }

    /// <summary>패시브 줄의 칸 하나. 펫이면 Skill 은 펫의 스킬이다.</summary>
    public sealed class PassiveCell
    {
        public PassiveCell(SkillDef skill, bool fromPet, OwnedAugment card)
        {
            Skill = skill;
            FromPet = fromPet;
            Card = card;
        }

        public SkillDef Skill { get; }
        public bool FromPet { get; }
        /// <summary>런에서 얻은 패시브면 그 카드.</summary>
        public OwnedAugment Card { get; }
    }

    /// <summary>
    /// 다음 판에 들고 가는 스킬 칸 4개와 패시브 줄. 런의 다음 판(<see cref="RunSession.PreviewBattle"/>)과 보유 카드로 만든다.
    /// 칸은 잠긴 캐릭터·무기 스킬이 앞이고 런 카드는 그 카드의 칸이다. 패시브는 전투와 같은 출처 순서다.
    /// </summary>
    public sealed class Loadout
    {
        private Loadout(IReadOnlyList<SlotView> slots, IReadOnlyList<PassiveCell> passives)
        {
            Slots = slots;
            Passives = passives;
        }

        public IReadOnlyList<SlotView> Slots { get; }
        public IReadOnlyList<PassiveCell> Passives { get; }

        public static Loadout Of(RunSession run)
        {
            if (run == null) throw new ArgumentNullException(nameof(run));
            var setup = run.PreviewBattle();
            var slots = new SlotView[SkillSlots.Count];
            // 전투는 출처 순서(같은 출처 안에서는 넣은 순서)로 능동 스킬에 칸을 준다. 런 출처가 마지막이라 잠긴 칸이 앞이다.
            var locked = setup.Player.Skills.OrderBy(skill => skill.Source).Where(skill => skill.Def.Kind == SkillKind.Active && skill.Source != SkillSource.Run).ToList();
            for (var i = 0; i < locked.Count && i < slots.Length; i++) slots[i] = new SlotView(locked[i].Def, locked[i].Source, null, false);
            foreach (var card in run.Owned.Where(card => card.SlotIndex.HasValue))
            {
                slots[card.SlotIndex.Value] = new SlotView(run.SkillOf(card), SkillSource.Run, card, run.IsEvolved(card));
            }

            for (var i = 0; i < slots.Length; i++) slots[i] = slots[i] ?? new SlotView(null, SkillSource.Run, null, false);

            // 전투처럼 출처 순서(캐릭터, 무기, 펫, 재능, 런)로 놓는다. 같은 출처 안에서는 넣은 순서, 펫은 자리 순서다.
            var passives = setup.Player.Skills.Where(skill => skill.Def.Kind == SkillKind.Passive && skill.Source != SkillSource.Run)
                .Select(skill => (skill.Source, Cell: new PassiveCell(skill.Def, false, null)))
                .Concat(setup.Companions.OrderBy(pet => pet.Slot).SelectMany(pet => pet.Skills).Select(skill => (Source: SkillSource.Pet, Cell: new PassiveCell(skill, true, null))))
                .Concat(run.Owned.Where(card => run.Data.Catalog[card.AugmentId].Kind == AugmentKind.Passive).OrderBy(card => card.Order).Select(card => (Source: SkillSource.Run, Cell: new PassiveCell(run.SkillOf(card), false, card))))
                .OrderBy(entry => entry.Source)
                .Select(entry => entry.Cell)
                .ToList();
            return new Loadout(slots, passives);
        }
    }
}
