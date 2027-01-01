using System;
using System.Collections.Generic;
using System.Linq;
using DungeonGO2.Adventure;
using DungeonGO2.Battle;
using DungeonGO2.Battle.Monsters;
using DungeonGO2.CardScreen;
using DungeonGO2.Hero;
using DungeonGO2.Run;

namespace DungeonGO2.AdventureScreen
{
    /// <summary>모험의 3택·교체 차례를 카드 화면의 창구로. 고른 것은 모험의 <see cref="AdventureSession.Submit"/> 로 낸다.</summary>
    public sealed class AdventureCardRun : ICardRun
    {
        private readonly AdventureSession _adventure;
        private readonly IReadOnlyDictionary<string, PetDef> _pets;
        private readonly Room _room;

        /// <param name="pets">시작 구성의 펫(펫 id → 정의).</param>
        public AdventureCardRun(AdventureSession adventure, IReadOnlyDictionary<string, PetDef> pets)
        {
            _adventure = adventure ?? throw new ArgumentNullException(nameof(adventure));
            _pets = pets ?? throw new ArgumentNullException(nameof(pets));
            _room = adventure.Room;
        }

        public bool ShowingOffer => _adventure.Phase == AdventurePhase.Offer;
        public bool ShowingReplace => _adventure.Phase == AdventurePhase.Replace;
        public int? PendingPick => _adventure.State.PendingPick;
        public int OfferCount => _adventure.Offer.AugmentIds.Count;
        public OfferCard Preview(int offerSlot) => _adventure.PreviewOffer(offerSlot);
        public bool Pick(int offerSlot) => _adventure.Submit(AdventureChoice.Pick(offerSlot));
        public bool Skip() => _adventure.Submit(AdventureChoice.Skip);
        public bool Replace(int skillSlot) => _adventure.Submit(AdventureChoice.Replace(skillSlot));
        public bool Cancel() => _adventure.Submit(AdventureChoice.Cancel);
        public bool CanReplace(int skillSlot) => _adventure.Choices().Contains(AdventureChoice.Replace(skillSlot));
        public string PlaceLabel => "스테이지";
        public string PlaceValue => AdventureViewBuilder.Where(_adventure);
        public bool Elite => _adventure.Room?.Node == EncounterNode.Elite || _adventure.Room?.Node == EncounterNode.Boss;
        /// <summary>
        /// 지금 가진 것으로 만든 판. 고른 뒤에는 모험이 갈림길로 넘어가 다음 적이 정해지지 않으므로, 이번 3택을 준 방의 적을 세운다.
        /// 카드 화면은 이 판에서 플레이어의 칸과 패시브만 읽는다.
        /// </summary>
        public BattleSetup PreviewBattle()
        {
            var setup = _adventure.PreviewBattle();
            var party = setup.Enemies.Count == 0 ? _adventure.PartyOf(_room) : null;
            return party == null ? setup : party.ApplyTo(setup);
        }
        public IReadOnlyList<OwnedAugment> Owned => _adventure.Hand;
        public SkillDef SkillOf(OwnedAugment card) => _adventure.SkillOf(card);
        public bool IsEvolved(OwnedAugment card) => _adventure.IsEvolved(card);
        public AugmentCatalog Catalog => _adventure.Rules.Catalog;
        public IReadOnlyDictionary<string, PetDef> Pets => _pets;
    }
}
