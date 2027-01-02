using System;

namespace DungeonGO2.Battle
{
    /// <summary>상태가 하는 일. Shield 는 시한 쉴드의 만료만 세고, Special 은 이름만 있고 아직 쓸 수 없다.</summary>
    public enum StatusCategory { Dot, Control, StatMod, Shield, Special }

    /// <summary>같은 상태가 다시 걸릴 때. Refresh 는 남은 턴, 부여한 스킬과 유닛, 공격력을 새 부여의 것으로 바꾸고, Stack 은 거기에 스택도 더하고, Ignore 는 무시한다.</summary>
    public enum RefreshMode { Refresh, Stack, Ignore }

    /// <summary>행동을 막는 방식. Skip 은 언제나 턴을 거른다. 뒤의 둘은 이름만 있고 아직 쓸 수 없다.</summary>
    public enum ControlType { Skip, FailChance, Freeze }

    /// <summary>스탯 하나를 얼마나 바꾸는가. 음수면 줄인다.</summary>
    public sealed class StatChange
    {
        public StatChange(StatType stat, ModifierKind kind, StatNumber value)
        {
            Stat = stat;
            Kind = kind;
            Value = value;
            if (value.Tenths == 0) throw new ArgumentException("value of statModifier cannot be 0");
            Stacked(1, 0);
        }

        public StatType Stat { get; }
        public ModifierKind Kind { get; }
        public StatNumber Value { get; }

        internal bool IsSame(StatChange other) => Stat == other.Stat && Kind == other.Kind && Value.Tenths == other.Value.Tenths;

        /// <summary>상태 하나가 스택만큼 붙이는 보정. 출처 번호는 상태 번호다.</summary>
        internal StatModifier Stacked(int stacks, int statusInstanceId)
        {
            return new StatModifier(Stat, Kind, StatNumber.FromTenths(Value.Tenths * stacks), new StatSource(StatSourceKind.Buff, statusInstanceId));
        }
    }

    /// <summary>한 번에 붙이는 상태와 그 양. 만든 뒤 바뀌지 않는다.</summary>
    public sealed class StatusGrant
    {
        internal StatusGrant(StatusDef status, int stacks, int? durationTurns, int shieldAmount = 0)
        {
            Status = status;
            Stacks = stacks;
            DurationTurns = durationTurns;
            ShieldAmount = shieldAmount;
        }

        public StatusDef Status { get; }
        public int Stacks { get; }
        /// <summary>null 이면 전투가 끝날 때까지다.</summary>
        public int? DurationTurns { get; }
        /// <summary>시한 쉴드가 실제로 더한 양. 다른 상태는 0 이다.</summary>
        internal int ShieldAmount { get; }
    }

    /// <summary>유닛에 붙어 여러 턴 가는 효과의 정의. 만든 뒤 바뀌지 않는다.</summary>
    public sealed class StatusDef
    {
        private const string ShieldId = "status_shield";
        private const string StatModId = "status_stat_mod";

        /// <summary>지속 턴이 있는 쉴드에 붙는 상태.</summary>
        internal static readonly StatusDef TimedShield = new StatusDef(ShieldId, StatusCategory.Shield, false, null, 1);

        /// <summary>
        /// tickCoefPercent 는 Dot, controlType 은 Control, statModifier 는 StatMod 에만 있고 꼭 있어야 한다. tickStepPercent 는 Dot 에만 줄 수 있다.
        /// 주지 않은 값의 기본값은 여기서 정한다.
        /// </summary>
        public StatusDef(string id, StatusCategory category, bool isDebuff, RefreshMode refreshMode, int? maxStacks = null, int? defaultDurationTurns = null,
            StatNumber? tickCoefPercent = null, ControlType? controlType = null, StatChange statModifier = null, bool? dispellable = null,
            string name = null, string iconKey = null, StatNumber? tickStepPercent = null)
        {
            SkillDef.CheckId("id", id);
            if (id == ShieldId || id == StatModId) throw new ArgumentException("id is reserved: " + id);
            if (category != StatusCategory.Dot && category != StatusCategory.Control && category != StatusCategory.StatMod)
            {
                throw new ArgumentException("category cannot be " + category);
            }

            if (!Enum.IsDefined(typeof(RefreshMode), refreshMode)) throw new ArgumentException("refreshMode is unknown");
            if (category == StatusCategory.Control && refreshMode != RefreshMode.Ignore) throw new ArgumentException("refreshMode of Control must be Ignore");
            MaxStacks = maxStacks ?? 1;
            if (MaxStacks < 1) throw new ArgumentException("maxStacks must be 1 or more");
            if (refreshMode != RefreshMode.Stack && MaxStacks != 1) throw new ArgumentException("maxStacks of " + refreshMode + " must be 1");
            CheckDuration("defaultDurationTurns", defaultDurationTurns);

            CheckOnly(category, StatusCategory.Dot, "tickCoefPercent", tickCoefPercent.HasValue);
            if (tickStepPercent.HasValue && category != StatusCategory.Dot) throw new ArgumentException("tickStepPercent is only for Dot");
            if (tickStepPercent?.Tenths < 0) throw new ArgumentException("tickStepPercent must be 0 or more");
            if (tickStepPercent.HasValue && refreshMode != RefreshMode.Stack) throw new ArgumentException("tickStepPercent is only for Stack");
            CheckOnly(category, StatusCategory.Control, "controlType", controlType.HasValue);
            CheckOnly(category, StatusCategory.StatMod, "statModifier", statModifier != null);
            if (tickCoefPercent.HasValue)
            {
                DamageRequest.CheckCoef(tickCoefPercent.Value);
                long most;
                try { most = TickTenths(tickCoefPercent.Value, tickStepPercent ?? default, MaxStacks); }
                catch (OverflowException) { most = long.MaxValue; }
                DamageRequest.CheckCoef(StatNumber.FromTenths(Math.Min(StatNumber.MaxTenths, most)));
            }

            if (controlType.HasValue && controlType != Battle.ControlType.Skip) throw new ArgumentException("controlType " + controlType + " is not supported yet");
            CheckStacked(statModifier, MaxStacks);

            Id = id;
            Category = category;
            IsDebuff = isDebuff;
            RefreshMode = refreshMode;
            DefaultDurationTurns = defaultDurationTurns;
            TickCoefPercent = tickCoefPercent;
            TickStepPercent = tickStepPercent ?? default;
            ControlType = controlType;
            StatModifier = statModifier;
            Dispellable = dispellable ?? true;
            Name = name;
            IconKey = iconKey;
        }

        /// <summary>효과가 직접 만드는 상태. 데이터 파일에는 없다.</summary>
        private StatusDef(string id, StatusCategory category, bool isDebuff, StatChange statModifier, int maxStacks)
        {
            Id = id;
            Category = category;
            IsDebuff = isDebuff;
            RefreshMode = maxStacks == 1 ? RefreshMode.Refresh : RefreshMode.Stack;
            MaxStacks = maxStacks;
            StatModifier = statModifier;
            Dispellable = true;
            IsBuiltIn = true;
        }

        public string Id { get; }
        public string Name { get; }
        public StatusCategory Category { get; }
        public bool IsDebuff { get; }
        public RefreshMode RefreshMode { get; }
        /// <summary>Stack 이 아니면 1 이다.</summary>
        public int MaxStacks { get; }
        /// <summary>null 이면 전투가 끝날 때까지다. 부여하는 효과가 지속을 적으면 그 값을 쓴다.</summary>
        public int? DefaultDurationTurns { get; }
        /// <summary>스택 하나가 턴 시작마다 주는 피해. 부여할 때의 공격력에 곱하는 퍼센트다.</summary>
        public StatNumber? TickCoefPercent { get; }
        /// <summary>스택이 하나 늘 때마다 스택 하나의 틱 계수에 더하는 퍼센트포인트. 0 이면 스택마다 TickCoefPercent 그대로다.</summary>
        public StatNumber TickStepPercent { get; }

        /// <summary>
        /// stacks 스택이 한 턴에 주는 틱 계수의 합: (TickCoefPercent + TickStepPercent × (stacks - 1)) × stacks.
        /// 0.1% 단위로 곱하고 더하기만 해서 끝수가 생기지 않는다. 피해의 버림은 05 의 마지막 단계 한 번뿐이다.
        /// </summary>
        public StatNumber TickCoef(int stacks)
        {
            if (!TickCoefPercent.HasValue) throw new InvalidOperationException(Id + " is not a Dot");
            if (stacks < 1 || stacks > MaxStacks) throw new ArgumentException("stacks of " + Id + " must be between 1 and " + MaxStacks);
            return StatNumber.FromTenths(TickTenths(TickCoefPercent.Value, TickStepPercent, stacks));
        }

        /// <summary>넘치면 OverflowException 이다. 정의를 만들 때 최대 스택으로 한 번 확인하므로, 그 뒤 TickCoef 에서는 넘치지 않는다.</summary>
        private static long TickTenths(StatNumber coef, StatNumber step, int stacks) => checked((coef.Tenths + step.Tenths * (stacks - 1L)) * stacks);
        public ControlType? ControlType { get; }
        /// <summary>스택 하나의 보정.</summary>
        public StatChange StatModifier { get; }
        public bool Dispellable { get; }
        public string IconKey { get; }
        /// <summary>쉴드와 StatMod 효과가 직접 만드는 상태다. ApplyStatus 로는 붙일 수 없다.</summary>
        internal bool IsBuiltIn { get; }

        /// <summary>스킬의 StatMod 효과가 붙이는 상태. 줄이는 보정이 디버프이고, 받는 피해만 늘리는 쪽이 디버프다.</summary>
        internal static StatusDef ForStatMod(StatChange change, int maxStacks)
        {
            if (maxStacks < 1) throw new ArgumentException("maxStacks must be 1 or more");
            CheckStacked(change, maxStacks);
            return new StatusDef(StatModId, StatusCategory.StatMod, change.Value.Tenths < 0 != (change.Stat == StatType.DmgTaken), change, maxStacks);
        }

        /// <summary>다시 걸린 같은 보정인가. 효과가 직접 붙이는 보정은 스탯, 종류, 값, 상한이 같으면 같다.</summary>
        internal bool IsSameStatMod(StatusDef other)
        {
            return Id == other.Id && MaxStacks == other.MaxStacks && StatModifier.IsSame(other.StatModifier);
        }

        internal static void CheckDuration(string field, int? durationTurns)
        {
            if (durationTurns < 1) throw new ArgumentException(field + " must be 1 or more");
        }

        private static void CheckOnly(StatusCategory category, StatusCategory owner, string field, bool given)
        {
            if (given != (category == owner)) throw new ArgumentException(field + " is " + (given ? "not allowed" : "required") + " for " + category);
        }

        private static void CheckStacked(StatChange change, int maxStacks)
        {
            if (change != null && Math.Abs(change.Value.Tenths) > StatNumber.MaxTenths / maxStacks)
            {
                throw new ArgumentException("value of statModifier times maxStacks is too large");
            }
        }
    }
}
