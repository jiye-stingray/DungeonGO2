using System;
using System.Collections.Generic;
using System.Linq;
using DungeonGO2.Run;

namespace DungeonGO2.CardScreen
{
    /// <summary>카드 화면의 연출 시간(명세 11). 값은 CardScreenSettings 에셋에서 온다.</summary>
    public sealed class CardTimings
    {
        /// <summary>카드가 차례로 올라오기 시작하는 간격.</summary>
        public float EnterStagger = 0.08f;
        /// <summary>카드 한 장이 자리 잡는 시간.</summary>
        public float EnterSeconds = 0.12f;
        /// <summary>제자리보다 몇 px 아래에서 올라오나.</summary>
        public int EnterRisePx = 8;
        /// <summary>올라오는 데 몇 번 움직이나. 한 번에 EnterRisePx / EnterSteps px 씩.</summary>
        public int EnterSteps = 4;
        /// <summary>마지막 카드가 자리 잡은 뒤 입력을 받지 않는 시간.</summary>
        public float InputBlockSeconds = 0.3f;
        /// <summary>진화 반짝임이 바뀌는 간격.</summary>
        public float SparkSeconds = 0.25f;
        /// <summary>고른 능동 스킬의 번쩍임이 칸까지 가는 시간.</summary>
        public float FlashTravelSeconds = 0.25f;
        /// <summary>새 스킬 칸·패시브 칸의 흰 테두리가 남는 시간.</summary>
        public float SlotLitSeconds = 0.1f;
        /// <summary>고른 뒤(교체, 건너뛰기 포함) 다음 전투로 넘어가기까지.</summary>
        public float AdvanceSeconds = 0.6f;
        /// <summary>건너뛰기를 한 번 누른 뒤 다시 눌러야 하는 시간.</summary>
        public float SkipArmSeconds = 2f;

        /// <summary>마지막 카드가 자리 잡는 때(화면이 뜬 때부터).</summary>
        public float Settled(int cards) => Math.Max(0, cards - 1) * EnterStagger + EnterSeconds;
    }

    public enum CardStage { Offer, Replace, Picked }

    /// <summary>
    /// 한 번의 3택 화면. 입력은 시간 하나(초)와 탭뿐이고, 고른 것은 모두 <see cref="ICardRun"/> 으로 낸다.
    /// 런이 교체 중이면(이어하기) 들고 있던 카드의 교체 화면에서 시작한다.
    /// 카드 규칙(레벨, 칸, 교체 여부)은 그 창구(<see cref="ICardRun.Preview"/>, <see cref="ICardRun.CanReplace"/>)에서 받는다. 시험 런과 모험이 같이 쓴다.
    /// 그리는 쪽은 이 흐름의 값만 읽는다. 엔진을 참조하지 않아 시간을 손으로 넣어 시험한다.
    /// </summary>
    public sealed class CardFlow
    {
        private readonly ICardRun _run;
        private readonly CardTimings _t;
        private readonly float _shownAt;
        private float _now;
        private float? _skipArmedAt;
        private int _frame;

        public CardFlow(RunSession run, AugmentTexts texts, CardTimings timings, float now) : this(new RunCardRun(run), texts, timings, now) { }

        public CardFlow(ICardRun run, AugmentTexts texts, CardTimings timings, float now)
        {
            _run = run ?? throw new ArgumentNullException(nameof(run));
            if (texts == null) throw new ArgumentNullException(nameof(texts));
            _t = timings ?? throw new ArgumentNullException(nameof(timings));
            if (!run.ShowingOffer && !run.ShowingReplace) throw new InvalidOperationException("the run is not showing an offer");
            _shownAt = _now = now;
            PlaceLabel = run.PlaceLabel;
            PlaceValue = run.PlaceValue;
            Elite = run.Elite;
            Cards = Enumerable.Range(0, run.OfferCount).Select(i => CardFace.Of(run.Preview(i), texts)).ToList();
            Before = Loadout.Of(run);
            Stage = CardStage.Offer;
            if (run.ShowingReplace)
            {
                Stage = CardStage.Replace;
                Picked = run.PendingPick ?? throw new InvalidOperationException("the run is replacing without a pending pick");
            }
        }

        public ICardRun Run => _run;
        public CardTimings Timings => _t;
        public IReadOnlyList<CardFace> Cards { get; }
        /// <summary>위 막대 윗줄의 작은 글자("전투", "스테이지")와 그 옆 값(방금 이긴 판 "2/5", 모험의 방 "2-3").</summary>
        public string PlaceLabel { get; }
        public string PlaceValue { get; }
        /// <summary>엘리트나 보스가 있던 판이라 희귀 이상을 보장한 3택이다.</summary>
        public bool Elite { get; }
        public CardStage Stage { get; private set; }
        /// <summary>고르기 전의 칸과 패시브.</summary>
        public Loadout Before { get; }
        /// <summary>고른 뒤의 칸과 패시브. 고르기 전에는 null 이다.</summary>
        public Loadout After { get; private set; }
        /// <summary>고른 3택 자리. 건너뛰었거나 고르기 전이면 null 이다.</summary>
        public int? Picked { get; private set; }
        /// <summary>교체 화면에서 버리려고 고른 칸.</summary>
        public int? ChosenSlot { get; private set; }
        /// <summary>교체로 버린 칸. 그 칸의 아이콘이 한 프레임 돌 색이 된다.</summary>
        public int? ReplacedSlot { get; private set; }
        public bool Skipped { get; private set; }
        public float PickedAt { get; private set; }
        private int _pickedFrame;

        public float Elapsed => _now - _shownAt;
        public bool SkipArmed => _skipArmedAt.HasValue;
        /// <summary>다음 전투로 넘어갈 때가 됐다.</summary>
        public bool Done => Stage == CardStage.Picked && _now - PickedAt >= _t.AdvanceSeconds;
        /// <summary>카드와 건너뛰기를 누를 수 있다. 카드가 다 자리 잡고 입력 막기가 끝난 뒤다(명세 11-4).</summary>
        public bool InputOpen => Stage == CardStage.Offer && Elapsed >= _t.Settled(Cards.Count) + _t.InputBlockSeconds;

        /// <summary>지금 누름을 받는지. 3택은 입력 막기가 끝난 뒤, 교체 화면은 언제나, 고른 뒤에는 받지 않는다.</summary>
        public bool AcceptsInput => Stage == CardStage.Offer ? InputOpen : Stage == CardStage.Replace;

        public string Title
        {
            get
            {
                if (Stage == CardStage.Replace) return "칸 교체 · 버릴 스킬 고르기";
                if (Stage == CardStage.Picked && Picked.HasValue) return Cards[Picked.Value].PickedTitle;
                return Elite ? "엘리트 승리!" : "승리! 카드를 고르세요";
            }
        }

        /// <summary>진화 반짝임의 프레임(0, 1).</summary>
        public int SparkPhase => (int)Math.Floor(Elapsed / _t.SparkSeconds) % 2;

        /// <summary>한 프레임 나아간다.</summary>
        public void Update(float now)
        {
            if (now < _now) throw new ArgumentException("time went back");
            _now = now;
            _frame++;
            if (_skipArmedAt.HasValue && now - _skipArmedAt.Value >= _t.SkipArmSeconds) _skipArmedAt = null;
        }

        /// <summary>카드가 제자리보다 몇 px 아래 있나. 아직 나오지 않았으면 null 이다.</summary>
        public int? CardDrop(int index)
        {
            var since = Elapsed - index * _t.EnterStagger;
            if (since < 0) return null;
            var step = Math.Min(_t.EnterSteps, (int)Math.Floor(since / _t.EnterSeconds * _t.EnterSteps));
            return _t.EnterRisePx - _t.EnterRisePx * step / _t.EnterSteps;
        }

        /// <summary>교체로 버린 칸의 돌 색은 교체한 그 프레임에만 보인다.</summary>
        public bool StoneFrame => ReplacedSlot.HasValue && _frame == _pickedFrame;

        /// <summary>고른 능동 스킬의 번쩍임이 칸까지 간 비율(0~1). 능동 스킬 카드를 칸에 넣은 것이 아니면 null 이다.</summary>
        public float? FlashProgress
        {
            get
            {
                if (!Picked.HasValue || ReplacedSlot.HasValue || !Cards[Picked.Value].IsActive) return null;
                return Math.Min(1f, (_now - PickedAt) / _t.FlashTravelSeconds);
            }
        }

        /// <summary>새로 들어간 스킬 칸이나 패시브 칸의 흰 테두리가 켜져 있다.</summary>
        public bool SlotLit
        {
            get
            {
                if (!Picked.HasValue || ReplacedSlot.HasValue) return false;
                var arrived = Cards[Picked.Value].IsActive ? PickedAt + _t.FlashTravelSeconds : PickedAt;
                return _now >= arrived && _now < arrived + _t.SlotLitSeconds;
            }
        }

        /// <summary>흰 테두리가 켜진 시간 가운데 지난 비율(0~1). 꺼져 있으면 0 이다.</summary>
        public float SlotLitFraction
        {
            get
            {
                if (!SlotLit) return 0f;
                var arrived = Cards[Picked.Value].IsActive ? PickedAt + _t.FlashTravelSeconds : PickedAt;
                return (_now - arrived) / _t.SlotLitSeconds;
            }
        }

        /// <summary>아래 판에 보일 칸과 패시브. 능동 스킬은 번쩍임이 칸에 닿은 뒤에 바뀐다.</summary>
        public Loadout Shown => After != null && (FlashProgress == null || FlashProgress >= 1f) ? After : Before;

        /// <summary>카드를 누른다. 한 번 누르면 바로 고른다(명세 11-6). 건너뛰기를 한 번 누른 상태였으면 풀고 고른다(8-2).</summary>
        public bool TapCard(int index)
        {
            if (!InputOpen || index < 0 || index >= Cards.Count) return false;
            _skipArmedAt = null;
            if (!_run.Pick(index)) return false;
            if (_run.ShowingReplace)
            {
                Stage = CardStage.Replace;
                ChosenSlot = null;
                Picked = index;
                return true;
            }

            Finish(index, null);
            return true;
        }

        /// <summary>건너뛰기. 처음 누르면 "한 번 더"가 되고, 그 시간 안에 다시 누르면 카드 없이 넘어간다(규칙 7-1, 명세 11-8).</summary>
        public bool TapSkip()
        {
            if (!InputOpen) return false;
            if (!_skipArmedAt.HasValue)
            {
                _skipArmedAt = _now;
                return true;
            }

            if (!_run.Skip()) return false;
            _skipArmedAt = null;
            Skipped = true;
            Finish(null, null);
            return true;
        }

        /// <summary>교체 화면의 칸 줄을 누른다. 잠긴 칸은 런의 선택에 없어 반응이 없다. 고른 칸을 다시 누르면 풀린다.</summary>
        public bool TapSlot(int slot)
        {
            if (Stage != CardStage.Replace || !_run.CanReplace(slot)) return false;
            ChosenSlot = ChosenSlot == slot ? (int?)null : slot;
            return true;
        }

        /// <summary>교체 화면의 "교체". 버릴 칸을 고르기 전에는 반응이 없다.</summary>
        public bool TapReplace()
        {
            if (Stage != CardStage.Replace || !ChosenSlot.HasValue) return false;
            var slot = ChosenSlot.Value;
            if (!_run.Replace(slot)) return false;
            Finish(Picked, slot);
            return true;
        }

        /// <summary>교체 화면의 "취소". 카드는 그대로 3택으로 돌아가고 입력 막기는 다시 하지 않는다(규칙 6-4, 명세 11-7-3).</summary>
        public bool TapCancel()
        {
            if (Stage != CardStage.Replace || !_run.Cancel()) return false;
            Stage = CardStage.Offer;
            Picked = null;
            ChosenSlot = null;
            return true;
        }

        private void Finish(int? picked, int? replacedSlot)
        {
            Picked = picked;
            ReplacedSlot = replacedSlot;
            Stage = CardStage.Picked;
            PickedAt = _now;
            _pickedFrame = _frame;
            After = Loadout.Of(_run);
        }
    }
}
