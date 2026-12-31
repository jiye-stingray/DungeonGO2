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
| `TargetsResolved` | 상대 진영이 대상에 있으면 `Lunge`. 자기·아군에게 거는 것은 돌진하지 않는다 | 혼자. 그 고름을 쓰는 첫 피격 바로 앞에 낸다(앞의 피격은 닫힌다). 피격의 고름은 같은 발동에서 때린 유닛이 고른 것 중 그 효과가 따로 고른 것이고, 없으면 그 발동의 스킬 전체 대상이다(`Origin` 의 효과 번호가 없는 고름). 효과가 따로 고른 것에 상대가 없으면(같은 편 공격자에게 반격) 돌진하지 않는다. 남이 고른 것으로는 돌진하지 않는다. 구독 콜백의 고름으로는 돌진하지 않는다(P22). 한 고름에는 한 번만 돌진하고, 피격이 따르지 않는 고름은 돌진하지 않는다 |
| `ShieldBroken` + `Damaged` | `ShieldBreak` + `Hit`. 각 동작은 자기 이벤트의 번호를 지닌다 | 이벤트의 `Origin` 이 같은 발동, 같은 효과, 같은 히트인 피격은 한 묶음(전체 공격의 한 히트는 함께 맞는다). 히트·효과·발동이 바뀌면 다음 묶음이다. 히트마다 다시 고르는 무작위·최저 HP 도 히트 번호로 나뉜다. 발동 도중 다른 발동(반격 등)의 피격이 끼면 거기서 나뉜다. 피해 효과의 히트가 아닌 피격(히트 번호가 없는 것: 지속 피해, 구독 콜백이 준 피해)은 하나씩 혼자다 |
| `Miss` | `Miss` | 피격과 같다 |
| `StatusTicked` | `Hit` (지속 피해의 값) | 상태 하나의 틱이 혼자인 피격 묶음이다. 쉴드를 깨면 `ShieldBreak` 와 함께 |
| `UnitDied` | `Death` | 바로 앞 피격 묶음 다음의 묶음 |
| `StatChanged` 중 HP 나 최대 HP 가 바뀐 것 | `HpSet` (보이는 동작 없음. 바뀐 HP 와 최대 HP 를 지닌다) | 혼자. 피격을 모으는 중에 나오면(맞은 적의 패시브) 그 히트의 피격과 사망 뒤로 미룬다. 그 히트가 아직 맞히지 않은 유닛의 것이면 그 유닛의 피격 바로 앞에 같은 묶음으로 든다 |
| `Healed` | `Heal` (실제로 회복한 양을 초록 숫자로) | 혼자. 피격을 모으는 중에 나오면(맞은 적의 패시브) 그 히트의 피격과 사망 뒤로 미룬다. 그 히트가 아직 맞히지 않은 유닛의 것이면 그 유닛의 피격 바로 앞에 같은 묶음으로 든다 |
| `ShieldChanged` | 얻었으면 `ShieldGain` (쉴드 깨짐 조각이 거꾸로 모이는 이펙트와 얻은 양의 청록 숫자. 상한에 막혀 더해진 것이 없으면 보이지 않는다). 시한 쉴드가 끝나 줄었으면 `ShieldLoss` (쉴드 깨짐 이펙트, 숫자 없음, 시간은 쉴드 깨짐과 같다) | 혼자. 피격을 모으는 중에 나오면(맞은 적의 패시브) 그 히트의 피격과 사망 뒤로 미룬다. 그 히트가 아직 맞히지 않은 유닛의 것이면 그 유닛의 피격 바로 앞에 같은 묶음으로 든다 |
| `BattleEnded` | `BattleEnd` | 혼자 |
| `ActionChosen`, `EnergyChanged`, `FocusChanged`, `PassiveTriggered`, `StatusApplied`, `StatusExpired`, `StatusRemoved`, `ActionSkipped`, HP 와 최대 HP 가 그대로인 `StatChanged` | 없음. 에너지, 포커스, 상태 아이콘, 행동을 거른 표시는 HUD 의 일이고, 발동과 상태는 그것이 바꾼 HP·쉴드의 이벤트가 보인다 | |
| 그 밖의 모든 이벤트 | 건너뛰고 `PlaybackScript.Skipped` 에 번호와 이름을 남긴다. 화면은 경고 로그를 한 번 쓴다 | |

묶음의 길이는 안에서 가장 긴 동작의 시간이다. 돌진만 예외로, 상대에 닿는 때(`lungeImpactMs`)에 다음 묶음(피격)이 시작하고 돌진은 돌아오는 동안 이어진다. 시간은 `BattlePlaybackSettings` 에셋 하나에 1배속 밀리초로 두고, 재생을 시작할 때 한 번 읽어 그 판 동안 쓴다.

재생이 끝나거나 건너뛰면 모델을 전투가 끝난 값(`PlaybackScript.Final`)으로 맞춘다. 재생이 아직 모르는 이벤트가 HP 를 바꿔도 마지막 HP 와 생존은 전투 결과와 같다.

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
| P15 | 회복은 실제로 오른 양(`applied`)을 초록 `#97da3f` 숫자로 띄운다. 넘쳐서 0 이면 숫자를 띄우지 않는다 | 넘친 양은 화면에서 의미가 없다. 초록은 아트 기준 색상표의 밝은 초록이다 |
| P16 | 쉴드를 얻으면 쉴드 깨짐 이펙트를 거꾸로 재생하고, 얻은 양을 흡수와 같은 청록 숫자로 띄운다. 유닛은 움직이지 않는다 | 새 그림 없이 "깨짐"과 짝이 되는 "생김"을 보인다. 청록은 이미 "쉴드"의 색이다 |
| P17 | `PassiveTriggered` 는 보이는 동작이 없다 | 발동의 결과(피해, 회복, 쉴드)가 각자 보인다. 발동 표시(스킬 이름 등)는 HUD·이펙트 시안과 함께 정한다 |
| P18 | 판 JSON 읽기는 `DungeonGO2.Battle.Data` 어셈블리의 `BattleDataReader` 하나다. 파일 경로가 아니라 내용(바이트)을 받는다. 테스트의 `BattleDataFile` 은 파일을 찾아 넘기는 창구로 남는다 | 테스트는 파일, 데모는 TextAsset 에서 같은 읽기를 쓴다. 06 의 테스트 파일 세 곳을 고치지 않아 07 과 겹치는 곳이 적다 |
| P19 | 데모는 `damage-battle.json` 을 시드 918273 자동전투로 재생한다. 스페이스는 배속, S 는 건너뛰기, R 은 다시 보기 | 치명타·빗나감·쉴드 생김과 깨짐·사망이 한 판에 다 나온다. 키는 Input System 이고 버튼(HUD)은 만들지 않는다 |
| P20 | 피격 묶음과 돌진은 규칙이 이벤트에 싣는 `Origin`(발동 번호, 효과 번호, 히트 번호, 이슈 #28)으로 정한다. 대상 종류, 고른 대상, 슬롯 순서로 짐작하지 않는다 | 짐작은 새 스킬 조합마다 틀렸다. 규칙이 아는 사실을 로그에 남기면 재생은 읽기만 한다 |
| P21 | 피해 숫자와 MISS 는 글자로 본다. "글자" 절(픽셀 글꼴, 정수배, 외곽선)을 따르고 칸은 글자 크기(숫자 5×7, 큰 숫자 7×9, MISS 20×7)로 둔다. "팩에 없는 것을 만들 때" 의 16 배수 캔버스는 타일·물체 그림의 규칙으로 본다 | 글자를 16 칸에 넣으면 빈 칸이 생기고 띄울 때 위치 계산만 늘어난다. style.md 에 글자 칸 규칙을 더하자고 보고서에 적는다 |
| P22 | 구독 콜백(`Origin.Kind == Trigger`)의 피격은 돌진 없이 제자리에서 보인다. 콜백의 고름은 돌진에 쓰지 않는다 | 콜백의 피해에는 어느 고름의 것인지가 로그에 없다(히트 번호도 없다). 한 콜백이 상대를 여러 번 고르면 어느 쪽으로 돌진할지 알 수 없다. 지금 전투를 돌리는 코드(규칙, 데모, CLI, BattleLab)에는 구독 콜백이 없어 테스트에서만 생긴다. 실제 기능이 콜백으로 때리게 되면 규칙이 고름 번호를 싣는다(이슈 #30) |

## 데모 씬과 JSON

데모(`BattleDemo`)는 `Assets/Data/Battle` 의 판 JSON 하나와 `skills.json`, `battle-config.json` 을 TextAsset 으로 받아 `BattleDataReader` 로 읽고, 자동전투로 끝까지 돌린 뒤 재생한다.

읽기는 06(#17)이 테스트 전용으로 만든 `BattleDataFile` 의 본체를 별도 런타임 어셈블리 `DungeonGO2.Battle.Data`(엔진 참조 없음)로 옮긴 것이다. 코디네이터 결정에 따라 읽기를 세 벌(CLI, 테스트, 데모)로 늘리지 않았다. CLI 의 읽기(System.Text.Json, 모르는 값 거절)는 그대로 따로 있고, 둘을 합치는 일은 이슈로 남긴다.

`DataContractJsonSerializer` 계열의 `JsonReaderWriterFactory` 는 JSON 을 XML 로 읽을 뿐 리플렉션으로 형을 만들지 않는다. 스트리핑 High 의 Mac 플레이어에서 실행해 보고, iOS 로 IL2CPP 변환까지 해 본다(결과는 보고서).

## 넣지 않는 것

HUD(HP·에너지 게이지, 라운드, 버튼, 스킬 슬롯), 화면 배치, 한글 글꼴, 소리, 수동 전투의 입력, 새 외부 에셋·패키지, 전투 규칙의 변경.

## 완료조건

| # | 조건 | 확인 |
|---|---|---|
| AC-1 | 이벤트가 표의 순서와 묶음대로 동작이 된다. 유니티 화면 없이 확인한다 | `BattlePlaybackScriptTests` (유니티 EditMode, 저장소 밖 dotnet 에서도 같은 소스) |
| AC-2 | 모르는 이벤트가 와도 멈추지 않고 건너뛰어 기록하며, 묶음이 달라지지 않는다. 그 이벤트가 HP 를 바꿔도 끝 값이 전투 결과다 | `UnknownEvent_*` |
| AC-3 | 동작만 차례로 넣어도 일곱 판 모두 전투 결과의 HP·쉴드·생존이 된다 | `Cues_AloneReachTheBattleResult` |
| AC-4 | 어느 때 건너뛰어도 모델과 화면(보임)이 전투 결과다. 끝 알림은 한 번 | `Skip_*` |
| AC-5 | 배속은 전투 설정의 목록(1·2·3)만 받고 시간에 곱한다. 0 이하가 든 목록은 거절한다 | `Speed_IsOneOfTheOptionsAndScalesTime`, `BadInput_IsRejected` |
| AC-6 | 대기·달리기 애니메이션, 돌진, 피격 번쩍임, 사망 깜빡임, 숫자, 치명타 큰 숫자, MISS, 쉴드 깨짐이 화면에 나온다 | `BattlePlaybackViewTests` 와 캡처(공격, 치명타, 쉴드 깨짐, 빗나감, 사망, 끝), 짧은 영상 |
| AC-7 | 모든 그림이 원본 픽셀 격자 위에 있고 회전·비정수 배율이 없다. 캡처의 색이 모두 팩의 66색 안이고 반투명이 없다. 원본과 나란히 놓은 비교 그림이 한 팩처럼 보인다 | `Everything_StaysOnThePixelGrid`, 캡처 색 검사, 비교 그림, `ArtImportSettingsTests` |
| AC-8 | 데모 씬이 판 JSON 하나를 읽어 자동전투로 끝까지 재생하고, 끝난 화면이 전투 결과와 같다 | `BattlePlaybackDemoTests`(PlayMode), `Demo_PlaysTheBattleJsonOfTheTests` |
| AC-10 | 06 의 `Healed`·`ShieldChanged` 가 회복·쉴드 동작이 되고 값이 이벤트와 같다. `PassiveTriggered` 는 건너뛴 목록에 들지 않는다 | `HealsAndShields_CarryTheEventValues`, `Passives_ShowOnlyTheirEffects`, `Heal_ShowsAGreenNumber`, `ShieldGain_GathersTheShieldAndShowsTheAmount`, 캡처(쉴드 생김, 회복) |
| AC-11 | 07 의 지속 피해가 피격이 되고 시한 쉴드가 끝나 준 쉴드는 `ShieldLoss` 가 되며 값이 이벤트와 같다. 상태 이벤트는 건너뛴 목록에 들지 않는다 | `StatusTick_IsAHitOfItsOwn`, `TimedShieldEnd_IsAShieldLoss`, `HitGroups_AreOneHitOfOneActivation` |
| AC-9 | 전투 규칙 어셈블리를 바꾸지 않았다. 06 의 파일은 읽기를 옮기는 데 필요한 것(`BattleDataFile.cs`, `Tools/BattleTests` 프로젝트)만 고쳤다. 새 패키지·외부 에셋이 없다 | `git diff --stat origin/dev` |
