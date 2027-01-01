using System;
using System.Collections.Generic;
using System.Linq;
using DungeonGO2.Battle;

namespace DungeonGO2.Adventure
{
    /// <summary>이벤트 결과의 종류(기획서 11 규칙 5-2).</summary>
    public enum EventEffectKind
    {
        /// <summary>최대 HP 의 Value% 만큼 HP 가 바뀐다. 양수는 회복(최대 HP 까지), 음수는 잃는다.</summary>
        HpPercent,
        /// <summary>코인이 Value 만큼 바뀐다.</summary>
        Coins,
        /// <summary>런 스탯 보정 하나를 얻는다. 출처는 Run 이다.</summary>
        Modifier,
        /// <summary>그 depth 의 일반 전투를 한다.</summary>
        Battle
    }

    /// <summary>이벤트 결과 하나.</summary>
    public sealed class EventEffect
    {
        private EventEffect(EventEffectKind kind, int value, StatChange change)
        {
            Kind = kind;
            Value = value;
            Change = change;
        }

        public static EventEffect HpPercent(int percent) =>
            percent != 0 && percent >= -100 && percent <= 100 ? new EventEffect(EventEffectKind.HpPercent, percent, null) : throw new ArgumentException("HpPercent must be between -100 and 100 and not 0");

        public static EventEffect Coins(int amount) => amount != 0 ? new EventEffect(EventEffectKind.Coins, amount, null) : throw new ArgumentException("Coins must not be 0");

        public static EventEffect Modifier(StatChange change) => new EventEffect(EventEffectKind.Modifier, 0, change ?? throw new ArgumentException("change is null"));

        public static EventEffect Battle() => new EventEffect(EventEffectKind.Battle, 0, null);

        public EventEffectKind Kind { get; }
        /// <summary>HpPercent 의 %, Coins 의 양. 나머지는 0 이다.</summary>
        public int Value { get; }
        /// <summary>Modifier 의 보정. 나머지는 null 이다.</summary>
        public StatChange Change { get; }

        /// <summary>잃는 것인가: HP 감소, 코인 감소, 전투(규칙 5-4).</summary>
        public bool IsLoss => Kind == EventEffectKind.Battle || ((Kind == EventEffectKind.HpPercent || Kind == EventEffectKind.Coins) && Value < 0);
    }

    /// <summary>선택지 안의 갈래 하나. 확률(%)로 정해지고, 결과 목록을 차례로 얹는다.</summary>
    public sealed class EventBranch
    {
        public EventBranch(int chance, IEnumerable<EventEffect> effects)
        {
            if (chance < 1 || chance > 100) throw new ArgumentException("chance must be between 1 and 100");
            Chance = chance;
            Effects = Array.AsReadOnly((effects ?? throw new ArgumentException("effects is null")).ToArray());
            if (Effects.Contains(null)) throw new ArgumentException("effects has a null value");
            if (Effects.Count(effect => effect.Kind == EventEffectKind.Battle) > 1) throw new ArgumentException("a branch has at most one battle");
        }

        public int Chance { get; }
        public IReadOnlyList<EventEffect> Effects { get; }
        public bool Fights => Effects.Any(effect => effect.Kind == EventEffectKind.Battle);
        /// <summary>이 갈래가 주는 런 보정. 모험이 끝날 때까지 남는다.</summary>
        public IReadOnlyList<StatChange> Modifiers => Effects.Where(effect => effect.Kind == EventEffectKind.Modifier).Select(effect => effect.Change).ToArray();
    }

    /// <summary>
    /// 선택지 하나(규칙 5-1). 갈래 확률의 합은 100 이다.
    /// 코인을 잃는 선택지의 문구에는 비용 자리표 <see cref="CostToken"/> 를 두고, 그 자리에 <see cref="Cost"/> 를 넣는다. 비용은 갈래의 코인에서만 온다.
    /// </summary>
    public sealed class EventOption
    {
        public const string CostToken = "{cost}";

        public EventOption(string text, IEnumerable<EventBranch> branches)
        {
            if (string.IsNullOrEmpty(text)) throw new ArgumentException("option text is empty");
            Branches = Array.AsReadOnly((branches ?? throw new ArgumentException("branches is null")).ToArray());
            if (Branches.Count == 0 || Branches.Contains(null)) throw new ArgumentException("branches is empty or has a null value");
            if (Branches.Sum(branch => branch.Chance) != 100) throw new ArgumentException("option " + text + ": branch chances must add up to 100");
            Cost = Math.Max(0, -Branches.Min(branch => branch.Effects.Where(effect => effect.Kind == EventEffectKind.Coins).Sum(effect => (long)effect.Value)));
            if ((Cost > 0) != text.Contains(CostToken)) throw new ArgumentException("option " + text + ": the text must show " + CostToken + " exactly when the option costs coins");
            Text = text.Replace(CostToken, Cost.ToString(System.Globalization.CultureInfo.InvariantCulture));
        }

        /// <summary>보여 줄 문구. 비용 자리표는 비용으로 바뀌어 있다.</summary>
        public string Text { get; }
        /// <summary>고르려면 있어야 하는 코인: 갈래 가운데 가장 많이 잃는 코인. 잃지 않으면 0 이다.</summary>
        public long Cost { get; }
        public IReadOnlyList<EventBranch> Branches { get; }
        /// <summary>어느 갈래에도 잃는 것이 없다(규칙 5-4).</summary>
        public bool IsSafe => Branches.All(branch => branch.Effects.All(effect => !effect.IsLoss));
    }

    /// <summary>이벤트 하나(기획서 11 EventDef). 글 하나와 선택지 2 ~ 3개다(규칙 5-1).</summary>
    public sealed class EventDef
    {
        public const int MinOptions = 2;
        public const int MaxOptions = 3;

        public EventDef(string id, string title, string body, IEnumerable<EventOption> options)
        {
            if (string.IsNullOrEmpty(id)) throw new ArgumentException("event id is empty");
            string Fail(string message) => "event " + id + ": " + message;
            if (string.IsNullOrEmpty(title)) throw new ArgumentException(Fail("title is empty"));
            if (string.IsNullOrEmpty(body)) throw new ArgumentException(Fail("body is empty"));
            var all = (options ?? throw new ArgumentException(Fail("options is null"))).ToArray();
            if (all.Length < MinOptions || all.Length > MaxOptions || all.Contains(null)) throw new ArgumentException(Fail("needs " + MinOptions + " to " + MaxOptions + " options"));
            if (!all.Any(option => option.IsSafe)) throw new ArgumentException(Fail("needs an option that loses nothing"));
            Id = id;
            Title = title;
            Body = body;
            Options = Array.AsReadOnly(all);
        }

        public string Id { get; }
        public string Title { get; }
        public string Body { get; }
        public IReadOnlyList<EventOption> Options { get; }
    }

    /// <summary>선택지를 고를 수 없는 이유.</summary>
    public enum EventBlock
    {
        None,
        /// <summary>어느 갈래에서 HP 가 0 이하가 된다(규칙 5-3).</summary>
        NotEnoughHp,
        /// <summary>어느 갈래에서 코인이 0 아래가 된다(시안 명세, AI 결정).</summary>
        NotEnoughCoins
    }

    /// <summary>갈래 하나를 지금 고르면 숫자가 어떻게 되는지. 전투는 아직 치르지 않은 값이다.</summary>
    public sealed class EventBranchView
    {
        internal EventBranchView(EventBranch branch, AdventurePreview change)
        {
            Branch = branch;
            Change = change;
        }

        public EventBranch Branch { get; }
        public int Chance => Branch.Chance;
        /// <summary>이 갈래가 나오면 HP·최대 HP·코인이 어떻게 되는지.</summary>
        public AdventurePreview Change { get; }
        public int HpBefore => Change.HpBefore;
        public int HpAfter => Change.HpAfter;
        public int MaxHpBefore => Change.MaxHpBefore;
        public int MaxHpAfter => Change.MaxHpAfter;
        public int CoinsBefore => Change.CoinsBefore;
        public int CoinsAfter => Change.CoinsAfter;
        public bool Fights => Branch.Fights;
        public IReadOnlyList<StatChange> Modifiers => Branch.Modifiers;
    }

    /// <summary>선택지 하나를 지금 고를 수 있는지와 갈래마다의 결과 숫자(규칙 5-1, 5-3).</summary>
    public sealed class EventOptionView
    {
        internal EventOptionView(int index, EventOption option, EventBlock block, IEnumerable<EventBranchView> branches)
        {
            Index = index;
            Option = option;
            Block = block;
            Branches = Array.AsReadOnly(branches.ToArray());
        }

        public int Index { get; }
        public EventOption Option { get; }
        public EventBlock Block { get; }
        public bool Available => Block == EventBlock.None;
        public IReadOnlyList<EventBranchView> Branches { get; }
    }
}
