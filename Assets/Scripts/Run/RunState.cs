using System;
using System.Collections.Generic;
using System.Linq;

namespace DungeonGO2.Run
{
    /// <summary>
    /// 런이 기다리는 것. Battle 은 판 하나를 싸울 차례, Offer 는 3택을 고를 차례, Replace 는 칸이 차서 버릴 능동 스킬을 고를 차례다.
    /// Won 과 Lost 는 끝난 런이다.
    /// </summary>
    public enum RunPhase { Battle, Offer, Replace, Won, Lost }

    /// <summary>런에서 얻은 카드 하나.</summary>
    public sealed class OwnedAugment
    {
        public OwnedAugment(string augmentId, int level, int order, int? slotIndex)
        {
            if (string.IsNullOrEmpty(augmentId)) throw new ArgumentException("augmentId is empty");
            if (level < 1) throw new ArgumentException("level must be 1 or more");
            if (order < 0) throw new ArgumentException("order is negative");
            AugmentId = augmentId;
            Level = level;
            Order = order;
            SlotIndex = slotIndex;
        }

        public string AugmentId { get; }
        /// <summary>능동·패시브는 1 부터 진화 레벨까지, 스탯은 쌓인 수다.</summary>
        public int Level { get; }
        /// <summary>얻은 순서. 패시브 발동 순서와 스탯 보정의 번호에 쓴다. 레벨이 올라도 그대로다.</summary>
        public int Order { get; }
        /// <summary>능동 스킬이 든 스킬 칸(0 부터, 잠긴 칸 포함 번호). 나머지는 null 이다.</summary>
        public int? SlotIndex { get; }

        internal OwnedAugment LevelUp() => new OwnedAugment(AugmentId, Level + 1, Order, SlotIndex);
    }

    /// <summary>3택에서 한 일 하나. 런 결과 화면의 "얻은 카드"가 이 기록이다(규칙 9-2).</summary>
    public sealed class RunPick
    {
        public RunPick(int offerIndex, string augmentId, int level, string replacedAugmentId)
        {
            OfferIndex = offerIndex;
            AugmentId = augmentId;
            Level = level;
            ReplacedAugmentId = replacedAugmentId;
        }

        public int OfferIndex { get; }
        /// <summary>고른 카드. 건너뛰었으면 null 이다.</summary>
        public string AugmentId { get; }
        /// <summary>고른 뒤의 레벨. 건너뛰었으면 0 이다.</summary>
        public int Level { get; }
        /// <summary>칸을 비우려고 버린 카드. 없으면 null 이다.</summary>
        public string ReplacedAugmentId { get; }
        public bool Skipped => AugmentId == null;
    }

    /// <summary>런의 모든 상태. 이것만 저장하면 같은 런을 이어 간다. 만든 뒤 바뀌지 않는다.</summary>
    public sealed class RunState
    {
        public RunState(int runSeed, RunPhase phase, int battleIndex, int hp, int maxHp, int nextOrder, IEnumerable<OwnedAugment> owned,
            AugmentOffer offer, int? pendingPick, IEnumerable<RunPick> picks)
        {
            RunSeed = runSeed;
            Phase = phase;
            BattleIndex = battleIndex;
            Hp = hp;
            MaxHp = maxHp;
            NextOrder = nextOrder;
            Owned = Array.AsReadOnly((owned ?? throw new ArgumentException("owned is null")).ToArray());
            Offer = offer;
            PendingPick = pendingPick;
            Picks = Array.AsReadOnly((picks ?? throw new ArgumentException("picks is null")).ToArray());
            if (Owned.Contains(null) || Picks.Contains(null)) throw new ArgumentException("owned or picks has a null value");
        }

        public int RunSeed { get; }
        public RunPhase Phase { get; }
        /// <summary>Battle 이면 싸울 판, Offer 와 Replace 면 방금 이긴 판, 끝났으면 마지막으로 싸운 판. 0 부터다.</summary>
        public int BattleIndex { get; }
        /// <summary>다음 전투를 시작할 HP. 전투 사이에 이어진다(11 규칙 3-1).</summary>
        public int Hp { get; }
        /// <summary>런 카드까지 붙인 전투 밖의 최대 HP.</summary>
        public int MaxHp { get; }
        /// <summary>다음에 얻는 카드의 얻은 순서.</summary>
        public int NextOrder { get; }
        /// <summary>얻은 순서.</summary>
        public IReadOnlyList<OwnedAugment> Owned { get; }
        /// <summary>떠 있는 3택. Offer 와 Replace 에만 있다.</summary>
        public AugmentOffer Offer { get; }
        /// <summary>교체를 기다리는 카드의 3택 자리. Replace 에만 있다.</summary>
        public int? PendingPick { get; }
        public IReadOnlyList<RunPick> Picks { get; }
    }

    /// <summary>3택의 카드 한 장을 고르면 무엇이 되는지. <see cref="RunSession.Preview"/> 가 만든다.</summary>
    public sealed class OfferCard
    {
        public OfferCard(AugmentDef card, int level, int nextLevel, bool evolves, int? slotIndex, bool needsReplace)
        {
            Card = card ?? throw new ArgumentException("card is null");
            Level = level;
            NextLevel = nextLevel;
            Evolves = evolves;
            SlotIndex = slotIndex;
            NeedsReplace = needsReplace;
        }

        public AugmentDef Card { get; }
        /// <summary>지금 가진 레벨(스탯은 쌓인 수). 가지지 않았으면 0 이다.</summary>
        public int Level { get; }
        /// <summary>고른 뒤의 레벨.</summary>
        public int NextLevel { get; }
        public bool IsNew => Level == 0;
        /// <summary>고르면 진화한다(규칙 5-3).</summary>
        public bool Evolves { get; }
        /// <summary>능동 스킬이 들 칸. 가진 능동은 그 칸, 새 능동은 가장 작은 빈 런 칸이다. 빈칸이 없거나 능동이 아니면 null 이다.</summary>
        public int? SlotIndex { get; }
        /// <summary>새 능동 스킬인데 런 칸이 가득이라, 고르면 교체 차례가 된다(규칙 6-2).</summary>
        public bool NeedsReplace { get; }
    }

    public enum RunChoiceKind { Pick, Skip, Replace, Cancel }

    /// <summary>플레이어가 낼 수 있는 선택 하나. Pick 의 Index 는 3택의 자리, Replace 의 Index 는 버릴 스킬 칸이다.</summary>
    public readonly struct RunChoice : IEquatable<RunChoice>
    {
        private RunChoice(RunChoiceKind kind, int index)
        {
            Kind = kind;
            Index = index;
        }

        public RunChoiceKind Kind { get; }
        public int Index { get; }

        public static RunChoice Pick(int offerSlot) => new RunChoice(RunChoiceKind.Pick, offerSlot);
        public static RunChoice Skip => new RunChoice(RunChoiceKind.Skip, 0);
        public static RunChoice Replace(int skillSlot) => new RunChoice(RunChoiceKind.Replace, skillSlot);
        public static RunChoice Cancel => new RunChoice(RunChoiceKind.Cancel, 0);

        public bool Equals(RunChoice other) => Kind == other.Kind && Index == other.Index;
        public override bool Equals(object obj) => obj is RunChoice other && Equals(other);
        public override int GetHashCode() => (int)Kind * 397 ^ Index;
        public override string ToString() => Kind == RunChoiceKind.Pick || Kind == RunChoiceKind.Replace ? Kind + "(" + Index + ")" : Kind.ToString();
    }
}
