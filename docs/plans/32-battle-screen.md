# 전투 화면: HUD·행동 버튼·스킬 슬롯과 직접 조작 (GH-32)

목표: 지예 님이 유니티에서 전투 한 판을 직접 한다. 시안 A(좌우 대치)대로 HUD, 행동 버튼, 스킬 슬롯을 그리고, 전투 재생(GH-18)에 잇는다.
기획서: 노션 `DungeonGO2 / 기획서` 01 전투 코어(라운드·턴 표시, 배속, 자동전투, 승패 창, 7-1 건너뛰기, 7-4 배속·자동 유지), 02 에너지(칸, 모자라면 못 냄), 03 타겟팅(마커, 탭, "전체"), 05 데미지(숫자 색), 06 스킬(1+4 칸, 잠금, 패시브 아이콘·발동 빛, 펫), 07 상태이상(머리 위 칩, 행동 불가). 아트 기준: [docs/art/style.md](../art/style.md)

## 무엇이 달라지나

`Assets/Scenes/BattleScreen.unity` 를 열고 플레이하면 판 고르기가 뜬다. 판을 누르면 전투가 시작되고, 내 턴마다 적을 탭해 마커를 옮기고 공격이나 스킬을 누른다. 낸 행동이 재생된 뒤 다음 입력을 기다린다. 자동전투는 언제든 켜고 끌 수 있다. 끝나면 승리·패배 창이 뜬다.

키보드: Space 배속, S 건너뛰기, A 자동, Q 공격, 1~4 스킬.

## 구조

```mermaid
flowchart LR
    subgraph RULES["DungeonGO2.Battle (바꾸지 않는다)"]
        SIM["BattleSimulation<br>Step, SubmitAction, SetFocus, SetAutoBattle"]
    end
    subgraph PB["DungeonGO2.Battle.Playback (엔진 비참조)"]
        LIVE["LiveBattle<br>Next = Step 한 번 → BattlePart"] --> PART["BattlePart<br>토막 재생 묶음, 이벤트, 끝 HUD 값"]
        TRK["HudTracker<br>재생이 보여 준 이벤트까지만 HUD 값"]
    end
    subgraph VIEW["DungeonGO2.Battle.View (유니티)"]
        SCR["BattleScreen<br>입력, 흐름, 화면 맞춤"] --> HUD["BattleHudPainter<br>HudScene → 도트 그리기"]
        SCR --> DIR["BattlePlaybackDirector<br>PlayPart, GroupStarted"]
        DIR --> NUM["ScreenNumbers<br>Galmuri 숫자"]
    end
    SIM --> LIVE
    PART --> DIR
    DIR -- "GroupStarted(seq)" --> TRK
    TRK --> SCR
```

- 규칙을 부르는 곳은 `LiveBattle` 하나다. 자동전투는 규칙의 자동전투를 켤 뿐 화면이 행동을 고르지 않는다.
- `Next()` 는 규칙을 한 턴(`Step`) 나아가게 하고, 그동안 나온 이벤트로 토막 재생 묶음(`PlaybackScript.BuildPart`)을 만든다. 재생 감독은 토막을 이어서 재생한다.
- HUD(라운드, 턴 순서, 에너지, 상태 칩, 마커)는 `HudTracker` 가 재생이 시작한 묶음의 이벤트 번호까지만 반영한다. 토막이 끝나면 토막 끝 값으로 맞춘다. 건너뛰면 바로 끝 값이 된다.
- HUD 는 180×320 원본 격자에 스프라이트로 찍는다. 글자는 Galmuri 를 미리 구운 아틀라스에서 한 글자씩 찍는다. TextMeshPro 와 Canvas 를 쓰지 않아 전장과 HUD 가 한 배율, 한 격자다.

## 정한 것 (AI 결정, 지예 님 확인 전)

| # | 결정 | 이유 |
|---|---|---|
| S1 | 건너뛰기는 재생 중 전장(버튼과 유닛이 아닌 곳)을 누르거나 S 키다. 직접 조작 중이면 지금 토막을, 자동전투 중이면 입력이 필요하거나 전투가 끝날 때까지 건너뛴다 | 기획서와 시안에 건너뛰기 버튼 자리가 없다. 윗줄에 버튼을 더하면 턴 순서 초상화가 줄어든다 |
| S2 | 보스와 함께 선 적 3·4마리의 자리를 새로 정했다(`ScreenLayout.BossCompanions`) | 시안에는 보스+2 까지만 있다. 테스트가 1~5마리, 보스 처음·끝에서 겹침과 전장 밖을 잰다 |
| S3 | 기기 화면이 남으면 위아래는 바닥 타일, 양옆은 `#222222` 다. 안전 영역은 카메라를 정수 px 만큼 옮기고, 그래도 안 되면 배율을 하나 줄인다 | 디자이너 안. 한 화면 한 배율(style.md) |
| S4 | 데미지 숫자는 Galmuri 다. 플레이어가 맞은 숫자도 흰색이다(전 재생 화면은 빨강) | 시안의 05 색 규칙(흰색·노랑 치명타·회색 MISS·파랑 흡수) |
| S5 | 승리 창의 "계속"과 패배 창의 "나가기"는 판 고르기로 간다. 보상 +120 은 임시 값이고 펫(부엉이) 그림도 임시다 | 던전 진행·보상은 이번 범위 밖 |
| S6 | 판이 시작되기 전 첫 순간(첫 라운드 이벤트가 재생되기 전)은 라운드 칸이 0 이다 | 재생이 보여 준 것만 HUD 에 낸다 |
| S7 | PR 을 하나로 냈다 | HUD 표시와 직접 조작이 한 화면 제어(`BattleScreen`)를 같이 쓴다. 나누면 첫 PR 에만 쓰고 버릴 임시 제어가 생긴다 |
| S8 | 데미지 숫자와 이펙트는 맞은 유닛 머리 위에서 떠올라 잠깐 옆 유닛 그림 위를 지날 수 있다. 돌진하는 유닛도 잠깐 상대 곁으로 간다. 숫자는 유닛보다 앞에 그린다 | 시안 A 와 재생(GH-18)이 같다. 겹침 검사는 제자리에 늘 떠 있는 것(그림의 모든 프레임, HP·쉴드·에너지 줄, 상태 칩)에 한다 |
| S9 | 시안에 아이콘이 없는 스킬은 팩의 물약·해골·폭탄 그림을 임시 아이콘으로 쓴다(함성 노랑 물약, 독침 초록 물약, 방패 치기 파랑 물약, 화살 폭탄, 처형 해골) | 한 판의 스킬 칸이 서로 구분된다. 새 그림은 아이콘을 그릴 때 바꾼다 |
| S10 | 적을 누르면 마커만 옮긴다. 재생 중이어도 건너뛰지 않는다. 결과 창과 판 고르기가 떠 있으면 뒤의 버튼은 눌리지 않는다 | S1 의 건너뛰기 자리(빈 전장)와 겹치지 않게 한다 |

## 넣지 않는 것

- 상태 칩을 눌러 보는 설명(07 툴팁), 던전 진행, 보상 지급, 저장, 메뉴.
- 규칙·밸런스 수치 변경.

## 완료조건

- 버튼으로 한 판을 끝낸다. 중간에 자동전투를 켜고 끄면 이어진다: PlayMode `Buttons_PlayABattleToTheEndLikeTheRulesAlone`(4판).
- 같은 시드와 입력이면 화면의 결과가 규칙만 돌린 결과와 같다: 위 테스트, EditMode `LiveBattleTests`(7판 × 시드 4).
- 배속과 건너뛰기가 결과를 바꾸지 않는다: `SpeedAndSkip_DoNotChangeTheBattle`, `EverySpeedAndSkip_EndEachPartOnTheSameValues`.
- 적 1~5마리와 보스 판에서 유닛 그림(대기·달리기·맞음 프레임)과 머리 위 줄(HP, 쉴드, 보스 에너지·HP 숫자, 상태 칩 3개)이 서로 겹치거나 전장 밖으로 잘리지 않는다: `ScreenLayoutTests`. 떠오르는 숫자는 S8.
- 1080×1920, 720×1280, 1170×2532(노치), 1536×2048 에서 정수배로 또렷하고 안전 영역 안이다: `EveryResolution_DrawsTheCanvasAtOneIntegerZoomInTheSafeArea`(기기 화면을 배율 칸마다 잘라 원본 화면과 픽셀이 같은지 잰다).
