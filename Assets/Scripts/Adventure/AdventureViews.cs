using DungeonGO2.Run;

namespace DungeonGO2.Adventure
{
    /// <summary>선택 하나를 내면 HP·최대 HP·코인이 어떻게 되는지. 고르기와 같은 규칙으로 구한다(규칙 8-4).</summary>
    public sealed class AdventurePreview
    {
        internal AdventurePreview(int hpBefore, int hpAfter, int maxHpBefore, int maxHpAfter, int coinsBefore, int coinsAfter)
        {
            HpBefore = hpBefore;
            HpAfter = hpAfter;
            MaxHpBefore = maxHpBefore;
            MaxHpAfter = maxHpAfter;
            CoinsBefore = coinsBefore;
            CoinsAfter = coinsAfter;
        }

        public int HpBefore { get; }
        public int HpAfter { get; }
        public int MaxHpBefore { get; }
        public int MaxHpAfter { get; }
        public int CoinsBefore { get; }
        public int CoinsAfter { get; }
    }

    /// <summary>쉼터에서 단련할 수 없는 이유(규칙 8-2).</summary>
    public enum TrainBlock
    {
        None,
        /// <summary>스탯 카드는 레벨이 없다.</summary>
        StatCard,
        /// <summary>이미 진화했다.</summary>
        Evolved
    }

    /// <summary>쉼터의 단련 목록 한 줄. 런에서 얻은 카드마다 하나다. 캐릭터·무기 스킬은 없다.</summary>
    public sealed class TrainOption
    {
        internal TrainOption(OwnedAugment augment, TrainBlock block)
        {
            Augment = augment;
            Block = block;
        }

        public OwnedAugment Augment { get; }
        public int Order => Augment.Order;
        public int Level => Augment.Level;
        public TrainBlock Block { get; }
        public bool Available => Block == TrainBlock.None;
    }

    /// <summary>카드 하나를 단련하면 레벨이 어떻게 되는지(규칙 8-4).</summary>
    public sealed class TrainPreview
    {
        internal TrainPreview(int order, int levelBefore, int levelAfter, bool evolves)
        {
            Order = order;
            LevelBefore = levelBefore;
            LevelAfter = levelAfter;
            Evolves = evolves;
        }

        public int Order { get; }
        public int LevelBefore { get; }
        public int LevelAfter { get; }
        public bool Evolves { get; }
    }

    /// <summary>이벤트에서 고른 선택지와 굴린 갈래. 결과 차례에 보여 준다. View 의 숫자는 넘어갈 때 얹을 값이다.</summary>
    public sealed class EventOutcome
    {
        internal EventOutcome(int optionIndex, int branchIndex, EventBranchView view, string encounterId)
        {
            OptionIndex = optionIndex;
            BranchIndex = branchIndex;
            View = view;
            EncounterId = encounterId;
        }

        public int OptionIndex { get; }
        public int BranchIndex { get; }
        public EventBranchView View { get; }
        public bool Fights => View.Fights;
        /// <summary>결과가 전투면 그 구성. 아니면 null 이다.</summary>
        public string EncounterId { get; }
    }
}
