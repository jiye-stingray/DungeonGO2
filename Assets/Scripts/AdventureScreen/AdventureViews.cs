using System.Collections.Generic;
using DungeonGO2.Battle.View.Screen;
using UnityEngine;

namespace DungeonGO2.AdventureScreen
{
    // 모험 화면이 읽는 값. 규칙(모험 세션)이 알려 준 값을 그대로 옮겨 담고, 화면은 이것만 보고 그린다.
    // 숫자를 다시 계산하지 않는다. 고르기 전의 결과 숫자, 고를 수 없는 이유, 문마다의 적·특성·유물이 모두 여기에 들어 있다.

    /// <summary>칩 한 조각의 색. 기본 #d3bfa9, 숫자·얻는 것 #facb3e, 잃는 것·경고 #ee8e2e, 갈래 사이 "/" #775c55.</summary>
    public enum PieceTone { Plain, Gold, Warning, Dim }

    /// <summary>어두운 칩의 글자 한 조각.</summary>
    public readonly struct ChipPiece
    {
        public ChipPiece(string text, PieceTone tone)
        {
            Text = text;
            Tone = tone;
        }

        public string Text { get; }
        public PieceTone Tone { get; }

        public static ChipPiece Plain(string text) => new ChipPiece(text, PieceTone.Plain);
        public static ChipPiece Gold(string text) => new ChipPiece(text, PieceTone.Gold);
        public static ChipPiece Warning(string text) => new ChipPiece(text, PieceTone.Warning);
        public static ChipPiece Dim(string text) => new ChipPiece(text, PieceTone.Dim);

        public override string ToString() => Text;
    }

    /// <summary>화면 하나의 값. 종류마다 아래 클래스 하나다.</summary>
    public abstract class AdventureView
    {
    }

    /// <summary>갈림길·이벤트·쉼터·보물 위의 런 막대(0, 0, 180, 48).</summary>
    public sealed class RunBarView
    {
        /// <summary>스테이지 번호(1부터).</summary>
        public int Stage = 1;
        /// <summary>스테이지 안의 방 번호(1부터). 갈림길에서는 고를 방이다.</summary>
        public int Room = 1;
        public int RoomCount = 5;
        /// <summary>스테이지의 마지막 방이 보스 방이다(아니면 엘리트 방).</summary>
        public bool BossStage;
        public int Coins;
        public int Hp;
        public int MaxHp;
        /// <summary>얻은 순서. 9개까지 든다.</summary>
        public IReadOnlyList<RelicBadge> Relics = new RelicBadge[0];
        /// <summary>이 모험의 도전 단계. 0(보통)이면 막대에 적지 않는다.</summary>
        public int Challenge;
    }

    // ---------------------------------------------------------------- 갈림길

    public enum DoorKind { Battle, Elite, Event, Treasure, Rest, Boss }

    /// <summary>문 앞에 서는 적 한 마리. 그림은 몬스터 id 로 전투 화면과 같은 것을 찾는다.</summary>
    public sealed class FoeView
    {
        public string MonsterId;
        /// <summary>특성을 붙이지 않은 이름("오크 전사").</summary>
        public string Name;
    }

    public sealed class DoorView
    {
        public DoorKind Kind;
        /// <summary>판의 차례(슬롯 순). 엘리트 판은 맨 앞이 엘리트다. 전투가 아닌 문은 비어 있다.</summary>
        public IReadOnlyList<FoeView> Foes = new FoeView[0];
        /// <summary>엘리트의 특성 이름("재빠른"). 아니면 null.</summary>
        public string Trait;
        /// <summary>엘리트를 이기면 고를 유물 중 첫째(문 위 칸에 보인다). 남은 유물이 없으면 null 이고 코인을 준다.</summary>
        public RelicBadge Relic;
    }

    public enum PathState { Done, Now, Todo }

    /// <summary>"이번 스테이지의 길" 의 방 하나.</summary>
    public sealed class PathStep
    {
        /// <summary>그 방의 종류. 아직 모르는 방은 null.</summary>
        public DoorKind? Kind;
        public PathState State;
    }

    public sealed class CrossroadView : AdventureView
    {
        public RunBarView Bar = new RunBarView();
        /// <summary>1~3개.</summary>
        public IReadOnlyList<DoorView> Doors = new DoorView[0];
        /// <summary>이번 스테이지의 방 다섯.</summary>
        public IReadOnlyList<PathStep> Path = new PathStep[0];
    }

    // ---------------------------------------------------------------- 이벤트

    /// <summary>장면에 놓는 팩 조각.</summary>
    public enum SceneArt { Mimic, BloodAltar, Spring, Smith, Campfire, OpenChest }

    /// <summary>선택지 한 칸. 고를 수 없으면 Reason 에 이유가 들고 누를 자리가 없다.</summary>
    public sealed class ChoiceView
    {
        public string Label;
        public IReadOnlyList<ChipPiece> Chips = new ChipPiece[0];
        public bool Enabled = true;
        /// <summary>고를 수 없는 이유("HP 가 모자라다 · HP -200 (20%)").</summary>
        public string Reason;
    }

    /// <summary>굴린 뒤의 결과 칸.</summary>
    public sealed class EventResultView
    {
        /// <summary>"상자를 열었다"</summary>
        public string Headline;
        /// <summary>"코인 +50"</summary>
        public string Change;
        public IReadOnlyList<ChipPiece> Chips = new ChipPiece[0];
        /// <summary>결과가 전투면 버튼이 "싸운다" 다.</summary>
        public bool Fights;
    }

    public sealed class EventView : AdventureView
    {
        public RunBarView Bar = new RunBarView();
        public SceneArt Scene;
        public string Title;
        public string Body;
        /// <summary>2~3개. 결과가 나온 뒤에는 보이지 않는다.</summary>
        public IReadOnlyList<ChoiceView> Options = new ChoiceView[0];
        /// <summary>굴린 뒤면 결과, 아니면 null.</summary>
        public EventResultView Result;
    }

    // ---------------------------------------------------------------- 쉼터·보물

    public enum BigIcon { Potion, Train, Coins }

    /// <summary>쉼터·보물의 큰 선택지 160×50.</summary>
    public sealed class BigChoiceView
    {
        public BigIcon Icon;
        public string Name;
        public string Description;
        public IReadOnlyList<ChipPiece> Chips = new ChipPiece[0];
        public bool Enabled = true;
        public string Reason;
    }

    /// <summary>단련할 카드 한 줄.</summary>
    public sealed class TrainRowView
    {
        public Sprite Icon;
        public string Name;
        /// <summary>이름 줄 오른쪽의 레벨 변화("Lv1 → Lv2", "Lv2 → 진화"). 고를 수 없는 줄은 비운다.</summary>
        public string Level;
        /// <summary>바뀌는 효과("피해 80% → 104%", "철벽 치기").</summary>
        public IReadOnlyList<ChipPiece> Chips = new ChipPiece[0];
        public bool Enabled = true;
        /// <summary>고를 수 없는 이유("이미 진화했다").</summary>
        public string Reason;
    }

    /// <summary>쉼터(쉬기 / 단련)나 보물(코인 / 회복)의 첫 화면. 쉼터는 단련할 카드 목록도 든다.</summary>
    public sealed class CampView : AdventureView
    {
        public RunBarView Bar = new RunBarView();
        /// <summary>Campfire 면 쉼터, OpenChest 면 보물이다.</summary>
        public SceneArt Scene = SceneArt.Campfire;
        public string Title;
        public string Body;
        public BigChoiceView First = new BigChoiceView();
        public BigChoiceView Second = new BigChoiceView();
        /// <summary>쉼터의 단련할 카드(능동 칸 순, 패시브 얻은 순, 그다음 고를 수 없는 것). 보물은 비어 있다.</summary>
        public IReadOnlyList<TrainRowView> TrainRows = new TrainRowView[0];

        public bool IsRest => Scene == SceneArt.Campfire;
    }

    // ---------------------------------------------------------------- 유물 고르기

    public sealed class RelicOfferView
    {
        public RelicBadge Relic;
        /// <summary>고르면 바로 바뀌는 숫자(유리 검 "최대 HP 1000 → 850"). 없으면 비어 있다.</summary>
        public IReadOnlyList<ChipPiece> Chips = new ChipPiece[0];
    }

    public sealed class RelicPickView : AdventureView
    {
        /// <summary>위 막대 왼쪽의 방("2-5").</summary>
        public string Where;
        /// <summary>1~2개.</summary>
        public IReadOnlyList<RelicOfferView> Offers = new RelicOfferView[0];
        /// <summary>이미 가진 유물(얻은 순서).</summary>
        public IReadOnlyList<RelicBadge> Owned = new RelicBadge[0];
    }

    // ---------------------------------------------------------------- 결과

    /// <summary>결과 창의 얻은 카드 한 칸.</summary>
    public sealed class ResultCardView
    {
        public Sprite Icon;
        /// <summary>칸 아래 글자("Lv2", "진화", "2개").</summary>
        public string Label;
        public bool Evolved;
        public string Name;
        public string Description;
    }

    public sealed class AdventureResultView : AdventureView
    {
        public bool Won;
        /// <summary>제목 아래 한 줄("슬라임 킹을 쓰러뜨렸다").</summary>
        public string Line;
        /// <summary>들어간 방 수(쓰러진 방 포함). 이기면 전체 방 수다.</summary>
        public int RoomsGone;
        public int RoomsPerStage = 5;
        public int Stages = 3;
        /// <summary>14장까지.</summary>
        public IReadOnlyList<ResultCardView> Cards = new ResultCardView[0];
        public IReadOnlyList<RelicBadge> Relics = new RelicBadge[0];
        /// <summary>이 모험의 도전 단계. 0(보통)이면 적지 않는다.</summary>
        public int Challenge;
        /// <summary>이 승리로 새로 열린 단계의 알림("도전 2단계가 열렸다!"). 없으면 null.</summary>
        public string Opened;

        public int TotalRooms => RoomsPerStage * Stages;
    }

    // ---------------------------------------------------------------- 시작

    /// <summary>저장을 읽을 때 생긴 일. 11-1 의 알림 셋.</summary>
    public enum SaveNotice { None, RestoredPrevious, StartedOver, RunDiscarded }

    /// <summary>도전 단계를 고르는 창의 한 줄(단계 하나).</summary>
    public sealed class ChallengeRowView
    {
        public int Level;
        /// <summary>"보통", "1단계".</summary>
        public string Name;
        /// <summary>이 단계가 더하는 조건("적 Atk +10%"). 보통은 "조건 없음" 이다.</summary>
        public string Added;
        /// <summary>고를 수 있다. 아니면 잠긴 줄이다.</summary>
        public bool Open;
    }

    public sealed class StartView : AdventureView
    {
        /// <summary>도전 단계 0(보통)부터 가장 높은 단계까지. 비어 있으면 고르는 자리를 그리지 않는다.</summary>
        public IReadOnlyList<ChallengeRowView> Challenges = new ChallengeRowView[0];
        /// <summary>고를 수 있는 가장 높은 단계. 0 이면 챕터를 깬 적이 없어 고르는 자리가 잠겨 있다.</summary>
        public int OpenUpTo;
        /// <summary>잠긴 고르는 자리의 글("챕터를 깨면 도전 단계가 열린다").</summary>
        public string LockedText;
        /// <summary>이어할 모험의 도전 단계. 이어할 모험이 없거나 보통이면 0 이다.</summary>
        public int RunChallenge;

        public bool ChallengeLocked => OpenUpTo == 0;

        /// <summary>이어할 모험의 요약("스테이지 2 · 방 3 · HP 640/1000"). 이어할 모험이 없으면 null.</summary>
        public string Summary;
        /// <summary>포기 확인 창의 "간 만큼(스테이지 2 · 방 3)" 에 드는 자리.</summary>
        public string Place;
        public SaveNotice Notice;
        /// <summary>고른 캐릭터의 대기 첫 프레임.</summary>
        public Sprite Character;
        /// <summary>장착한 펫의 대기 첫 프레임.</summary>
        public IReadOnlyList<Sprite> Pets = new Sprite[0];

        public bool HasRun => Summary != null;
    }
}
