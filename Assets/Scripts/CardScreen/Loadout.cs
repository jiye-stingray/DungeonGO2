using System;
using System.Collections.Generic;
using System.Linq;
using DungeonGO2.Battle;
using DungeonGO2.Hero;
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

    /// <summary>패시브 줄의 칸 하나. 펫이면 Skill 은 펫의 전투 스킬이고 Pet 은 그 펫이다.</summary>
    public sealed class PassiveCell
    {
        public PassiveCell(SkillDef skill, PetDef pet, OwnedAugment card)
        {
            Skill = skill;
            Pet = pet;
            Card = card;
        }

        public SkillDef Skill { get; }
        /// <summary>펫 칸이면 그 펫. 칸에는 펫의 그림을 그린다.</summary>
        public PetDef Pet { get; }
        public bool FromPet => Pet != null;
        /// <summary>런에서 얻은 패시브면 그 카드.</summary>
        public OwnedAugment Card { get; }
    }

    /// <summary>
    /// 다음 판에 들고 가는 스킬 칸 4개와 패시브 줄. 런의 다음 판(<see cref="ICardRun.PreviewBattle"/>)과 보유 카드로 만든다.
    /// 칸은 잠긴 캐릭터·무기 스킬이 앞이고 런 카드는 그 카드의 칸이다. 패시브는 그 판의 전투가 놓은 순서다.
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

        public static Loadout Of(RunSession run) => Of(new RunCardRun(run ?? throw new ArgumentNullException(nameof(run))));

        public static Loadout Of(ICardRun run)
        {
            if (run == null) throw new ArgumentNullException(nameof(run));
            var setup = run.PreviewBattle();
            // 칸 번호, 패시브의 순서, 어느 펫의 것인지는 전투가 정한다. 그 판의 전투를 만들어(돌리지 않는다) 플레이어의 스킬을 그대로 읽는다.
            var battle = new BattleSimulation(setup, new TemporaryBattleRules()).State;
            var player = battle.Units[0];
            var slots = new SlotView[SkillSlots.Count];
            foreach (var skill in player.Skills.Where(skill => skill.SlotIndex.HasValue && skill.Locked)) slots[skill.SlotIndex.Value] = new SlotView(skill.Def, skill.Source, null, false);
            foreach (var card in run.Owned.Where(card => card.SlotIndex.HasValue))
            {
                slots[card.SlotIndex.Value] = new SlotView(run.SkillOf(card), SkillSource.Run, card, run.IsEvolved(card));
            }

            for (var i = 0; i < slots.Length; i++) slots[i] = slots[i] ?? new SlotView(null, SkillSource.Run, null, false);

            var pets = run.Pets;
            var passiveCards = run.Owned.Where(card => run.Catalog[card.AugmentId].Kind == AugmentKind.Passive).ToDictionary(card => run.SkillOf(card).Id);
            // 런에서 온 패시브 가운데 카드가 아닌 것(유물)은 런 막대와 전투 위 벽에 따로 보이므로 이 줄에 두지 않는다.
            var passives = player.Skills.Where(skill => skill.Def.Kind == SkillKind.Passive && (skill.Source != SkillSource.Run || passiveCards.ContainsKey(skill.Def.Id))).Select(skill =>
            {
                var pet = skill.SourceRef.Kind == SourceKind.Companion ? pets[battle.Companions.First(companion => companion.CompanionId == skill.SourceRef.Id).PetId] : null;
                var card = skill.Source == SkillSource.Run ? passiveCards[skill.Def.Id] : null;
                return new PassiveCell(skill.Def, pet, card);
            }).ToList();
            return new Loadout(slots, passives);
        }
    }
}
