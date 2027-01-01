using System;
using System.Collections.Generic;
using System.Linq;
using DungeonGO2.Battle;
using DungeonGO2.Hero;
using DungeonGO2.Run;

namespace DungeonGO2.CardScreen
{
    /// <summary>
    /// 카드 화면이 3택과 칸 교체에 쓰는 창구. 시험 런(<see cref="RunSession"/>)과 모험이 같은 카드 화면을 쓰도록, 카드 규칙은 이 창구 뒤의 세션이 정한다.
    /// 화면은 이 값만 읽고 고른 것은 이 창구로만 낸다.
    /// </summary>
    public interface ICardRun
    {
        /// <summary>3택이 떠 있다.</summary>
        bool ShowingOffer { get; }
        /// <summary>런 칸이 찬 채 새 능동 스킬을 골라 버릴 칸을 고르는 중이다.</summary>
        bool ShowingReplace { get; }
        /// <summary>교체 화면에서 들고 있는 3택 자리. 교체 중이 아니면 null.</summary>
        int? PendingPick { get; }
        /// <summary>3택의 카드 수.</summary>
        int OfferCount { get; }
        /// <summary>3택의 한 자리를 고르면 무엇이 되는지.</summary>
        OfferCard Preview(int offerSlot);

        bool Pick(int offerSlot);
        bool Skip();
        bool Replace(int skillSlot);
        bool Cancel();
        /// <summary>교체 화면에서 그 칸을 버릴 수 있다.</summary>
        bool CanReplace(int skillSlot);

        /// <summary>위 막대 윗줄의 작은 글자("전투", "스테이지")와 그 옆 값("2/5", "2-3").</summary>
        string PlaceLabel { get; }
        string PlaceValue { get; }
        /// <summary>엘리트나 보스를 이긴 뒤의 3택이다.</summary>
        bool Elite { get; }

        /// <summary>다음 판을 지금 가진 것으로 만든 것. 칸과 패시브 줄을 그릴 때 본다.</summary>
        BattleSetup PreviewBattle();
        IReadOnlyList<OwnedAugment> Owned { get; }
        SkillDef SkillOf(OwnedAugment card);
        bool IsEvolved(OwnedAugment card);
        AugmentCatalog Catalog { get; }
        /// <summary>시작 구성의 펫(펫 id → 정의). 패시브 줄의 펫 칸에 쓴다.</summary>
        IReadOnlyDictionary<string, PetDef> Pets { get; }
    }

    /// <summary>시험 런을 카드 화면의 창구로.</summary>
    public sealed class RunCardRun : ICardRun
    {
        private readonly RunSession _run;
        private IReadOnlyDictionary<string, PetDef> _pets;

        public RunCardRun(RunSession run)
        {
            _run = run ?? throw new ArgumentNullException(nameof(run));
        }

        public RunSession Session => _run;
        public bool ShowingOffer => _run.Phase == RunPhase.Offer;
        public bool ShowingReplace => _run.Phase == RunPhase.Replace;
        public int? PendingPick => _run.State.PendingPick;
        public int OfferCount => _run.Offer.AugmentIds.Count;
        public OfferCard Preview(int offerSlot) => _run.Preview(offerSlot);
        public bool Pick(int offerSlot) => _run.Submit(RunChoice.Pick(offerSlot));
        public bool Skip() => _run.Submit(RunChoice.Skip);
        public bool Replace(int skillSlot) => _run.Submit(RunChoice.Replace(skillSlot));
        public bool Cancel() => _run.Submit(RunChoice.Cancel);
        public bool CanReplace(int skillSlot) => _run.Choices().Contains(RunChoice.Replace(skillSlot));
        public string PlaceLabel => "전투";
        public string PlaceValue => $"{_run.State.BattleIndex + 1}/{_run.Data.BattleCount}";
        public bool Elite => _run.Data.GuaranteesRare(_run.State.BattleIndex);
        public BattleSetup PreviewBattle() => _run.PreviewBattle();
        public IReadOnlyList<OwnedAugment> Owned => _run.Owned;
        public SkillDef SkillOf(OwnedAugment card) => _run.SkillOf(card);
        public bool IsEvolved(OwnedAugment card) => _run.IsEvolved(card);
        public AugmentCatalog Catalog => _run.Data.Catalog;

        public IReadOnlyDictionary<string, PetDef> Pets =>
            _pets ?? (_pets = _run.Data.StartLoadout().Pets.Where(pet => pet != null).ToDictionary(pet => pet.Def.Id, pet => pet.Def));
    }
}
