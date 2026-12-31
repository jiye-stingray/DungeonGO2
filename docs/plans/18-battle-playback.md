# 전투 재생 (GH-18)

목표: 전투 규칙이 남긴 이벤트 로그를 유니티 화면에서 순서대로 재생한다. 전투 규칙(`DungeonGO2.Battle`)은 UnityEngine 을 모르는 채로 두고, 재생 층은 이벤트를 읽기만 한다.
기획서: 노션 `DungeonGO2 / 기획서` 01 전투 코어 규칙 8(규칙과 연출 분리, 이벤트 로그). 화면 배치와 HUD 는 시안이 정해진 뒤의 일이다. 아트 기준: [docs/art/style.md](../art/style.md)

## 무엇이 달라지나

데모 씬 `Assets/Scenes/BattlePlaybackDemo.unity` 를 열고 플레이하면 예시 전투 한 판이 자동전투로 재생된다. 기사가 적에게 짧게 돌진하고, 맞은 쪽이 번쩍이며 숫자가 떠오르고, 쉴드가 깨지고, 죽은 유닛은 깜빡이다 사라진다. 배속(1·2·3)과 건너뛰기가 된다. HUD, 버튼, 스킬 슬롯은 없다.

## 구조

```mermaid
flowchart LR
    subgraph RULES["DungeonGO2.Battle (엔진 비참조, 이번에 바꾸지 않는다)"]
        SIM["BattleSimulation"] --> EV["BattleState.Events"]
    end
    subgraph PB["DungeonGO2.Battle.Playback (엔진 비참조)"]
        REC["BattleRecorder<br>첫 진행 전에 유닛을 찍고 끝까지 돌린다"] --> SCR["PlaybackScript<br>이벤트 → 동작 묶음, 모르는 이벤트 기록"]
        SCR --> CUR["PlaybackCursor<br>시각, 배속, 건너뛰기"] --> MOD["PlaybackModel<br>보이는 HP·쉴드·생존"]
    end
    subgraph VIEW["DungeonGO2.Battle.View (유니티)"]
        DIR["BattlePlaybackDirector"] --> UV["UnitView"]
        DIR --> FS["FloatingSprites<br>숫자, 이펙트"]
        SET["BattlePlaybackSettings<br>시간, 움직임 px"] --> DIR
        ART["BattlePlaybackArt<br>유닛 그림, 숫자, 이펙트"] --> DIR
        LAY["BattleStageLayout<br>임시 배치"] --> DIR
    end
    EV --> REC
    CUR --> DIR
```

- 재생 층은 규칙의 공개 읽기 API(`BattleState`, `BattleEvent`, `DamageResult`)만 쓴다. 규칙을 부르는 곳은 `BattleRecorder` 하나이고, 화면은 규칙을 부르지 않는다.
- 화면의 모습은 재생 위치 하나에서 정해진다. `UnitView.Render` 와 `FloatingSprites` 는 상태를 쌓지 않고 "지금 동작과 그 진행도"만 받는다. 그래서 배속을 바꾸거나 건너뛰어도 어긋나지 않고, 테스트가 시간을 직접 넣어 같은 장면을 다시 만든다.
- 진행은 `Update` 의 시간이 아니라 `Tick(초)` 이다. 데모는 `Update` 에서 부르고, 테스트와 캡처는 직접 부른다.

## 이벤트 → 동작

| 이벤트 | 동작 | 묶음 |
|---|---|---|
| `RoundStarted` | `RoundStart` (잠깐 멈춤) | 혼자 |
| `TurnStarted` | `TurnStart` (그 유닛이 2px 뛴다) | 혼자 |
| `TargetsResolved` | 상대 진영이 대상에 있으면 `Lunge`. 자기·아군에게 거는 것은 돌진하지 않는다 | 혼자 |
| `ShieldBroken` + `Damaged` | `ShieldBreak` + `Hit`. 각 동작은 자기 이벤트의 번호를 지닌다 | 같은 공격의 피격은 한 묶음(전체 공격은 함께 맞는다). 같은 유닛을 또 맞히거나 때린 유닛이 바뀌면(반격, 지속 피해) 다음 묶음 |
| `Miss` | `Miss` | 피격과 같다 |
| `UnitDied` | `Death` | 바로 앞 피격 묶음 다음의 묶음 |
| `StatChanged` 중 HP 가 바뀐 것 | `HpSet` (보이는 동작 없음) | 혼자 |
| `BattleEnded` | `BattleEnd` | 혼자 |
| `ActionChosen`, `EnergyChanged`, `FocusChanged`, HP 가 그대로인 `StatChanged` | 없음. 에너지와 포커스는 HUD 의 일이다 | |
| 그 밖의 모든 이벤트 | 건너뛰고 `PlaybackScript.Skipped` 에 번호와 이름을 남긴다. 화면은 경고 로그를 한 번 쓴다 | |

묶음의 길이는 안에서 가장 긴 동작의 시간이다. 돌진만 예외로, 상대에 닿는 때(`lungeImpactMs`)에 다음 묶음(피격)이 시작하고 돌진은 돌아오는 동안 이어진다. 시간은 `BattlePlaybackSettings` 에셋 하나에 1배속 밀리초로 두고, 재생을 시작할 때 한 번 읽어 그 판 동안 쓴다.

재생이 끝나거나 건너뛰면 모델을 전투가 끝난 값(`PlaybackScript.Final`)으로 맞춘다. 06 이 더하는 `Healed`·`ShieldChanged` 처럼 재생이 아직 모르는 이벤트가 HP 를 바꿔도 마지막 HP 와 생존은 전투 결과와 같다.

## 정한 것 (AI 결정, 지예 님 확인 전)

| # | 정한 것 | 이유 |
|---|---|---|
| P1 | 전투를 먼저 끝까지 돌리고, 끝난 이벤트 목록을 재생한다 | 건너뛰기가 곧 결과다. 규칙과 화면이 시간으로 엮이지 않는다. 수동 전투(입력 대기)를 재생할 때는 이벤트를 이어 붙이는 쪽으로 넓힌다. 묶음을 만드는 쪽이 이벤트를 하나씩 받으므로 구조는 그대로다 |
| P2 | 숫자는 HP 로 간 피해다. 쉴드가 막은 양은 청록으로 그 위에 띄운다. 쉴드가 다 막으면 청록 하나만 뜬다 | 체력이 얼마나 줄었는지와 쉴드가 무엇을 했는지를 함께 본다 |
| P3 | 숫자 색: 적이 맞으면 `#fdf7ed`, 플레이어가 맞으면 `#da4e38`, 치명타는 5×7 큰 글자 `#facb3e`, 쉴드 흡수 `#72d6ce`, MISS `#d3bfa9`. 모두 `#222222` 1px 외곽선 | 아트 기준의 글자색과 강조색이다. 크게 보일 것은 확대하지 않고 큰 글자를 새로 찍었다 |
| P4 | 공격 프레임이 팩에 없어 돌진은 달리기 프레임으로, 죽음 프레임이 없어 사망은 번쩍이며 깜빡이다 사라진다 | 아트 기준 "사라지는 연출은 깜빡임"을 따른다 |
| P5 | 피격 번쩍임은 그림을 `#fdf7ed` 한 색으로 칠한 재질로 바꿔 낀다. 플레이어 캐릭터는 팩의 맞음 프레임도 쓴다 | 아트 기준 "번쩍임은 #fdf7ed 한 색" 이다. 재질 둘을 바꿔 끼우면 스프라이트 묶음 그리기(SRP Batcher)를 깨지 않는다 |
| P6 | 셰이더는 빛을 받지 않는다. 그림의 색이 그대로 나가 색상표를 벗어나지 않는다 | 2D 라이트로 색상표 밖의 색을 만들지 않는다는 기준이다 |
| P7 | 기준 화면은 180×320 이고 위치는 원본 1px 단위다. 카메라는 URP Pixel Perfect Camera(PPU 16, Upscale Render Texture) | 기기마다 정수배로 키운다 |
| P8 | 임시 그림 짝: `player` 기사, `mon_slime_king` big_zombie, `mon_slime_01` swampy, `mon_slime_guard` muddy, 그 밖의 적 goblin. `BattlePlaybackArt` 에 데이터로 둔다 | 슬라임 그림이 팩에 없다. 캐릭터·몬스터 데이터가 생기면 그쪽으로 옮긴다 |
| P9 | 유닛 자리는 `BattleStageLayout` 의 픽셀 좌표다(임시). HP 게이지와 라운드 표시는 없다 | 화면 배치와 HUD 는 시안이 정해진 뒤의 일이다 |
| P10 | 배속은 전투 설정의 `speedOptions`(1·2·3)에서 고르고 시간에만 곱한다. 처음 배속은 전투에 적힌 값 | 01 의 배속 옵션을 그대로 쓴다 |
| P11 | 숫자·이펙트 그림은 `Tools/Art/playback_sprites.py` 가 격자에 찍어 만든다 | 다시 만들 수 있고, 색과 외곽선 규칙이 코드에 남는다 |
| P12 | 피격은 돌진이 상대에 닿는 때(100ms) 시작한다 | 돌진이 다 돌아온 뒤에 맞으면 때린 것과 맞은 것이 따로 논다 |
| P13 | 적은 슬롯 번호 순서대로 배치의 자리에 선다. 자리보다 많으면 마지막 자리 옆으로 비켜 선다 | 슬롯 번호는 0 이상이면 무엇이든 되어 번호를 좌표로 쓰면 화면 밖에 선다 |
| P14 | 재생이 내놓는 목록은 복사한 읽기 전용이다 | 규칙 어셈블리의 읽기 전용 목록과 같은 약속이다. 그 형은 internal 이라 같은 10줄짜리 형을 재생 어셈블리에 두었다 |

## 데모 씬과 JSON

데모는 `Assets/Data/Battle` 의 판 JSON 하나를 읽어 자동전투로 돌리고 재생한다. 유니티에는 전투 JSON 읽기가 아직 없다(CLI 의 읽기는 System.Text.Json 이라 유니티에서 못 쓴다). 06(#17)이 테스트 전용 읽기 `BattleDataFile` 을 만들고 있어, 06 이 머지된 뒤 그것을 별도 런타임 어셈블리로 옮겨 테스트와 데모가 함께 쓴다(코디네이터 결정, 읽기를 세 벌로 늘리지 않는다). 그때까지 화면 확인은 테스트가 코드로 만든 판(`BattleTestKit.DamageBattle`)으로 한다.

## 넣지 않는 것

HUD(HP·에너지 게이지, 라운드, 버튼, 스킬 슬롯), 화면 배치, 한글 글꼴, 소리, 수동 전투의 입력, 새 외부 에셋·패키지, 전투 규칙의 변경.

## 완료조건

| # | 조건 | 확인 |
|---|---|---|
| AC-1 | 이벤트가 표의 순서와 묶음대로 동작이 된다. 유니티 화면 없이 확인한다 | `BattlePlaybackScriptTests` (유니티 EditMode, 저장소 밖 dotnet 에서도 같은 소스) |
| AC-2 | 모르는 이벤트가 와도 멈추지 않고 건너뛰어 기록하며, 묶음이 달라지지 않는다. 그 이벤트가 HP 를 바꿔도 끝 값이 전투 결과다 | `UnknownEvent_*` |
| AC-3 | 동작만 차례로 넣어도 다섯 판 모두 전투 결과의 HP·쉴드·생존이 된다 | `Cues_AloneReachTheBattleResult` |
| AC-4 | 어느 때 건너뛰어도 모델과 화면(보임)이 전투 결과다. 끝 알림은 한 번 | `Skip_*` |
| AC-5 | 배속은 전투 설정의 목록(1·2·3)만 받고 시간에 곱한다. 0 이하가 든 목록은 거절한다 | `Speed_IsOneOfTheOptionsAndScalesTime`, `BadInput_IsRejected` |
| AC-6 | 대기·달리기 애니메이션, 돌진, 피격 번쩍임, 사망 깜빡임, 숫자, 치명타 큰 숫자, MISS, 쉴드 깨짐이 화면에 나온다 | `BattlePlaybackViewTests` 와 캡처(공격, 치명타, 쉴드 깨짐, 빗나감, 사망, 끝), 짧은 영상 |
| AC-7 | 모든 그림이 원본 픽셀 격자 위에 있고 회전·비정수 배율이 없다. 캡처의 색이 모두 팩의 66색 안이고 반투명이 없다. 원본과 나란히 놓은 비교 그림이 한 팩처럼 보인다 | `Everything_StaysOnThePixelGrid`, 캡처 색 검사, 비교 그림, `ArtImportSettingsTests` |
| AC-8 | 데모 씬이 판 JSON 하나를 읽어 자동전투로 끝까지 재생하고, 끝난 화면이 전투 결과와 같다 | PlayMode 테스트(06 머지 뒤) |
| AC-9 | 전투 규칙 어셈블리와 06 이 고치는 파일을 바꾸지 않았다. 새 패키지·외부 에셋이 없다 | `git diff --stat origin/dev` |
