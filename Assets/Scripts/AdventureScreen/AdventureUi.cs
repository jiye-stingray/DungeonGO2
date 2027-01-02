using System;
using UnityEngine;

namespace DungeonGO2.AdventureScreen
{
    /// <summary>화면이 규칙에 넘기는 고르기. Index 는 문·선택지·유물·단련 줄의 순서이고, 새로 시작은 고른 도전 단계다.</summary>
    public enum PickKind { Door, Option, Continue, RestHeal, Train, TakeCoins, TakeHeal, Relic, SkipRelic, ContinueRun, NewRun, Home }

    public readonly struct AdventurePick : IEquatable<AdventurePick>
    {
        public AdventurePick(PickKind kind, int index = -1)
        {
            Kind = kind;
            Index = index;
        }

        public PickKind Kind { get; }
        public int Index { get; }

        public bool Equals(AdventurePick other) => Kind == other.Kind && Index == other.Index;
        public override bool Equals(object obj) => obj is AdventurePick other && Equals(other);
        public override int GetHashCode() => ((int)Kind * 397) ^ Index;
        public override string ToString() => Index >= 0 ? $"{Kind}({Index})" : Kind.ToString();
    }

    /// <summary>모험 화면에서 누를 수 있는 것.</summary>
    public enum AdventureButton
    {
        None,
        /// <summary>갈림길의 문(Index 문 순서).</summary>
        Door,
        /// <summary>이벤트 선택지.</summary>
        Option,
        /// <summary>이벤트 결과의 계속·싸운다.</summary>
        Continue,
        /// <summary>쉼터·보물의 첫째 큰 선택지(쉬기, 코인).</summary>
        First,
        /// <summary>쉼터·보물의 둘째 큰 선택지(단련, 회복).</summary>
        Second,
        /// <summary>단련할 카드 줄.</summary>
        TrainRow,
        TrainPrev,
        TrainNext,
        /// <summary>단련 목록의 뒤로.</summary>
        Back,
        /// <summary>유물 고르기의 유물 카드.</summary>
        RelicCard,
        /// <summary>유물 고르기의 건너뛰기.</summary>
        Skip,
        /// <summary>런 막대의 유물 칸(누르면 설명 창).</summary>
        BarRelic,
        /// <summary>결과 창의 얻은 카드 칸.</summary>
        ResultCard,
        /// <summary>결과 창의 얻은 유물 칸.</summary>
        ResultRelic,
        /// <summary>결과 창의 처음으로.</summary>
        Home,
        /// <summary>시작 화면의 이어하기.</summary>
        ContinueRun,
        /// <summary>시작 화면의 새로 시작.</summary>
        NewRun,
        /// <summary>포기 확인 창의 취소.</summary>
        ConfirmCancel,
        /// <summary>포기 확인 창의 포기하고 시작.</summary>
        ConfirmGiveUp,
        /// <summary>시작 화면의 저장 알림 띠.</summary>
        Notice,
        /// <summary>시작 화면의 도전 단계 고르는 자리(누르면 단계 창이 열린다).</summary>
        ChallengePicker,
        /// <summary>단계 창의 한 줄(Index 단계).</summary>
        ChallengeRow,
        /// <summary>단계 창의 정하기.</summary>
        ChallengeDone
    }

    public readonly struct AdventureTarget
    {
        public AdventureTarget(RectInt rect, AdventureButton button, int index = -1)
        {
            Rect = rect;
            Button = button;
            Index = index;
        }

        public RectInt Rect { get; }
        public AdventureButton Button { get; }
        public int Index { get; }

        public bool Same(AdventureTarget other) => Button == other.Button && Index == other.Index;
    }

    /// <summary>연출 시간(초). 시안 11절의 임시값이다.</summary>
    [Serializable]
    public sealed class AdventureTimings
    {
        /// <summary>화면이 바뀐 뒤 모든 탭을 무시하는 시간.</summary>
        public float InputBlockSeconds = 0.3f;
        /// <summary>고른 문짝이 열린 뒤 다음 방으로 갈 때까지.</summary>
        public float DoorOpenSeconds = 0.25f;
        /// <summary>유물을 고른 직후의 화면이 카드 3택으로 넘어갈 때까지.</summary>
        public float RelicPickedSeconds = 0.6f;
        /// <summary>아래 판에 새로 생긴 유물 칸의 흰 테두리.</summary>
        public float NewRelicLitSeconds = 0.1f;
        /// <summary>건너뛰기를 한 번 누른 뒤 두 번째 누름을 기다리는 시간.</summary>
        public float SkipArmSeconds = 2f;
    }

    /// <summary>설명 창이 가리키는 칸.</summary>
    public enum TooltipSource { None, BarRelic, ResultCard, ResultRelic }

    /// <summary>
    /// 한 화면 안에서만 사는 상태와 누르기 규칙. 규칙 쪽 상태는 바꾸지 않고, 고른 것(<see cref="AdventurePick"/>)을 내놓기만 한다.
    /// <list type="bullet">
    /// <item>화면이 바뀐 뒤(단련 목록·확인 창을 열고 닫을 때 포함) <see cref="AdventureTimings.InputBlockSeconds"/> 동안 누른 것은 기억하지 않아, 그 뒤에 떼어도 고르지 않는다.</item>
    /// <item>한 번 누르면 바로 고른다. 누른 칸의 테두리를 한 프레임 밝힌 뒤 고른 것을 내놓는다. 문은 문짝이 열린 뒤, 유물은 "획득!" 을 보인 뒤다.</item>
    /// <item>예외: 유물 건너뛰기는 2초 안에 두 번, 진행 중인 모험이 있을 때 새로 시작은 확인 창을 거친다.</item>
    /// <item>시작 화면의 도전 단계 창은 열고 닫을 때 입력을 다시 막는다. 창 안에서 열린 단계의 줄을 누르면 고른 단계만 바뀌고, 잠긴 줄은 눌리지 않는다.</item>
    /// <item>설명 창이 열린 동안의 탭은 창을 닫기만 한다(다른 유물 칸이면 그 창으로 바꾼다). 저장 알림 띠는 누르거나 다른 버튼을 누르면 닫힌다.</item>
    /// </list>
    /// </summary>
    public sealed class AdventureUi
    {
        private readonly AdventureTimings _t;
        private AdventurePick? _pending;
        private float _pendingAt;
        private bool _drawnSincePending;

        public AdventureUi(AdventureTimings timings)
        {
            _t = timings ?? new AdventureTimings();
        }

        public AdventureTimings Timings => _t;
        public AdventureView View { get; private set; }
        /// <summary>지금 화면(또는 단련 목록·확인 창)이 뜬 때.</summary>
        public float ShownAt { get; private set; }

        /// <summary>쉼터에서 단련할 카드 목록을 연 상태.</summary>
        public bool TrainOpen { get; private set; }
        /// <summary>단련 목록의 한 쪽에 드는 줄 수.</summary>
        public const int TrainRowsPerPage = 5;
        /// <summary>단련 목록에서 보고 있는 쪽(0부터).</summary>
        public int TrainPage { get; private set; }
        public int TrainPages => View is CampView camp ? Math.Max(1, (camp.TrainRows.Count + TrainRowsPerPage - 1) / TrainRowsPerPage) : 1;
        /// <summary>시작 화면의 포기 확인 창.</summary>
        public bool ConfirmOpen { get; private set; }
        /// <summary>시작 화면의 도전 단계 창이 열려 있다.</summary>
        public bool ChallengeListOpen { get; private set; }
        /// <summary>시작 화면에서 고른 도전 단계. 새로 시작이 이 단계로 시작한다. 화면이 뜰 때마다 0(보통)이다.</summary>
        public int Challenge { get; private set; }
        /// <summary>시작 화면의 저장 알림 띠를 닫았다.</summary>
        public bool NoticeClosed { get; private set; }
        public TooltipSource Tooltip { get; private set; }
        /// <summary>설명 창을 연 칸의 순서.</summary>
        public int TooltipIndex { get; private set; } = -1;
        /// <summary>건너뛰기를 한 번 누른 때. 누르지 않았으면 null.</summary>
        public float? SkipArmedAt { get; private set; }
        /// <summary>고른 유물. "획득!" 을 보이는 동안이다.</summary>
        public int? PickedRelic { get; private set; }
        public float PickedAt { get; private set; }
        /// <summary>고른 문. 문짝이 열린 동안이다.</summary>
        public int? OpenedDoor { get; private set; }
        /// <summary>고른 칸. 그 테두리를 밝힌다.</summary>
        public AdventureTarget? Chosen { get; private set; }
        /// <summary>내놓을 고르기가 남아 있다(그동안 누름을 받지 않는다).</summary>
        public bool Busy => _pending.HasValue;

        /// <summary>새 화면을 띄운다. 한 화면 안의 상태를 모두 지우고 입력 막기를 시작한다.</summary>
        public void Show(AdventureView view, float now)
        {
            View = view ?? throw new ArgumentNullException(nameof(view));
            ShownAt = now;
            TrainOpen = false;
            TrainPage = 0;
            ConfirmOpen = false;
            ChallengeListOpen = false;
            Challenge = 0;
            NoticeClosed = false;
            CloseTooltip();
            SkipArmedAt = null;
            PickedRelic = null;
            OpenedDoor = null;
            Chosen = null;
            _pending = null;
        }

        /// <summary>지금 누름을 받는가.</summary>
        public bool AcceptsInput(float now) => View != null && !_pending.HasValue && now >= ShownAt + _t.InputBlockSeconds;

        public bool SkipArmed(float now) => SkipArmedAt.HasValue && now - SkipArmedAt.Value <= _t.SkipArmSeconds;

        /// <summary>새로 생긴 유물 칸의 흰 테두리가 켜져 있다.</summary>
        public bool NewRelicLit(float now) => PickedRelic.HasValue && now - PickedAt < _t.NewRelicLitSeconds;

        /// <summary>화면을 한 번 그렸다. 고른 칸의 테두리가 한 프레임 보인 뒤에 고른 것을 내놓는다.</summary>
        public void MarkDrawn() => _drawnSincePending = _pending.HasValue;

        /// <summary>때가 된 고르기를 내놓는다. 없으면 null.</summary>
        public AdventurePick? Update(float now)
        {
            if (SkipArmedAt.HasValue && !SkipArmed(now)) SkipArmedAt = null;
            if (!_pending.HasValue || !_drawnSincePending || now < _pendingAt) return null;
            var pick = _pending.Value;
            _pending = null;
            _drawnSincePending = false;
            return pick;
        }

        /// <summary>손을 떼어 한 자리를 눌렀다. 누름을 받지 않는 동안이면 아무것도 하지 않는다.</summary>
        public void Activate(AdventureTarget target, float now)
        {
            if (!AcceptsInput(now)) return;
            if (Tooltip != TooltipSource.None)
            {
                var source = SourceOf(target.Button);
                if (source != TooltipSource.None && (source != Tooltip || target.Index != TooltipIndex)) OpenTooltip(source, target.Index);
                else CloseTooltip();
                return;
            }

            if (target.Button != AdventureButton.Notice) NoticeClosed = true;
            if (target.Button != AdventureButton.Skip) SkipArmedAt = null;

            switch (target.Button)
            {
                case AdventureButton.BarRelic:
                case AdventureButton.ResultCard:
                case AdventureButton.ResultRelic:
                    OpenTooltip(SourceOf(target.Button), target.Index);
                    return;
                case AdventureButton.Notice:
                    NoticeClosed = true;
                    return;
                case AdventureButton.Door:
                    OpenedDoor = target.Index;
                    Pick(target, new AdventurePick(PickKind.Door, target.Index), now + _t.DoorOpenSeconds);
                    return;
                case AdventureButton.Option:
                    Pick(target, new AdventurePick(PickKind.Option, target.Index), now);
                    return;
                case AdventureButton.Continue:
                    Pick(target, new AdventurePick(PickKind.Continue), now);
                    return;
                case AdventureButton.First:
                    Pick(target, new AdventurePick(View is CampView { IsRest: false } ? PickKind.TakeCoins : PickKind.RestHeal), now);
                    return;
                case AdventureButton.Second:
                    if (View is CampView { IsRest: true })
                    {
                        TrainOpen = true;
                        TrainPage = 0;
                        ShownAt = now;
                    }
                    else Pick(target, new AdventurePick(PickKind.TakeHeal), now);
                    return;
                case AdventureButton.TrainRow:
                    Pick(target, new AdventurePick(PickKind.Train, target.Index), now);
                    return;
                case AdventureButton.Back:
                    TrainOpen = false;
                    ShownAt = now;
                    return;
                case AdventureButton.TrainPrev:
                case AdventureButton.TrainNext:
                    TrainPage = Math.Max(0, Math.Min(TrainPages - 1, TrainPage + (target.Button == AdventureButton.TrainNext ? 1 : -1)));
                    ShownAt = now;
                    return;
                case AdventureButton.RelicCard:
                    PickedRelic = target.Index;
                    PickedAt = now;
                    Pick(target, new AdventurePick(PickKind.Relic, target.Index), now + _t.RelicPickedSeconds);
                    return;
                case AdventureButton.Skip:
                    if (SkipArmed(now)) Pick(target, new AdventurePick(PickKind.SkipRelic), now);
                    else SkipArmedAt = now;
                    return;
                case AdventureButton.Home:
                    Pick(target, new AdventurePick(PickKind.Home), now);
                    return;
                case AdventureButton.ContinueRun:
                    Pick(target, new AdventurePick(PickKind.ContinueRun), now);
                    return;
                case AdventureButton.NewRun:
                    if (View is StartView { HasRun: true })
                    {
                        ConfirmOpen = true;
                        ShownAt = now;
                    }
                    else Pick(target, new AdventurePick(PickKind.NewRun, Challenge), now);
                    return;
                case AdventureButton.ConfirmCancel:
                    ConfirmOpen = false;
                    ShownAt = now;
                    return;
                case AdventureButton.ConfirmGiveUp:
                    Pick(target, new AdventurePick(PickKind.NewRun, Challenge), now);
                    return;
                case AdventureButton.ChallengePicker:
                    if (View is StartView { ChallengeLocked: false })
                    {
                        ChallengeListOpen = true;
                        ShownAt = now;
                    }

                    return;
                case AdventureButton.ChallengeRow:
                    if (View is StartView start && target.Index >= 0 && target.Index <= start.OpenUpTo) Challenge = target.Index;
                    return;
                case AdventureButton.ChallengeDone:
                    ChallengeListOpen = false;
                    ShownAt = now;
                    return;
            }
        }

        private void Pick(AdventureTarget target, AdventurePick pick, float at)
        {
            Chosen = target;
            _pending = pick;
            _pendingAt = at;
            _drawnSincePending = false;
        }

        private void OpenTooltip(TooltipSource source, int index)
        {
            Tooltip = source;
            TooltipIndex = index;
        }

        private void CloseTooltip()
        {
            Tooltip = TooltipSource.None;
            TooltipIndex = -1;
        }

        private static TooltipSource SourceOf(AdventureButton button) =>
            button == AdventureButton.BarRelic ? TooltipSource.BarRelic
            : button == AdventureButton.ResultCard ? TooltipSource.ResultCard
            : button == AdventureButton.ResultRelic ? TooltipSource.ResultRelic
            : TooltipSource.None;
    }
}
