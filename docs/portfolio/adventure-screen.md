# 모험 화면 — 만든 기록 (1단계: 손으로 채운 값으로 그린 화면)

- 무엇: 15방 모험의 화면을 만들었다. 갈림길(문 그림), 이벤트, 쉼터, 보물, 유물 고르기, 결과, 시작 화면(저장 문제 알림 띠 포함), 그리고 전투 화면 위쪽 벽의 유물 줄이다. 이번 단계에서는 규칙 대신 손으로 채운 값으로 화면을 그리고 시안과 맞췄다. 실제 모험 규칙에 잇는 일은 규칙 두 갈래(모험 진행, 몬스터·유물)가 머지된 뒤 2단계에서 한다.
- 언제: 2027-01-02
- 일감: [GH-56](https://github.com/jiye-stingray/DungeonGO2/issues/56) · 결정: [decisions.md](../decisions.md) · 아트 기준: [style.md](../art/style.md) · 기획서 11, 11-1, 12-1

## 왜 이렇게 설계했나

- **화면은 규칙을 다시 계산하지 않는다.** 화면은 `AdventureViews.cs` 의 보기 값(`CrossroadView`, `EventView`, `CampView`, `RelicPickView`, `AdventureResultView`, `StartView`)만 읽는다. 고르기 전 결과 숫자(예: `HP 640 → 790 / 1000`), 고를 수 없는 이유, 문마다의 적·특성·유물은 모두 보기 값에 들어 있다. 2단계에서 규칙의 창구(`AdventureSession.Preview` 등)가 이 값을 채운다.
- **눌림 규칙은 한 곳에 있다.** `AdventureUi` 는 탭과 시간만 받는다. 화면이 바뀐 뒤 0.3초 동안 누른 것은 떼어도 고르지 않는다(카드 화면과 같은 규칙). 훈련 목록과 "새로 시작" 확인 창이 열릴 때도 다시 막는다. 도움말(유물 설명)이 열려 있을 때 누르면 닫기만 하고, 건너뛰기는 두 번 눌러야 한다. 유니티 없이 EditMode 시험으로 돈다.
- **글이 칸에 드는지 시험이 잰다.** 문 명패는 #54 브랜치의 실제 조우 10가지와 특성 넷을 모두 넣어 폭을 잰다. 슬라임 다섯 마리 줄이 옆 문을 침범해 몬스터 간격을 명패 폭에 맞춰 줄였다. 유물 이름·설명, 선택지 칩, 시작·결과 문구도 잰다.
- **전투 화면 유물 줄은 전투 화면 HUD 의 일부다.** 유물은 전투 규칙에 들어가지 않으므로(BattleSetup 에 유물 없음) 화면이 모험의 유물 목록을 따로 받는다. 전투 중 유물 패시브가 발동하면 그 칸이 0.3초 빛난다. 유물 패시브는 아래 패시브 줄에서 뺐다.
- **어둡게 해도 팩 색 안이다.** 확인 창 뒤, 고르지 않은 유물 카드는 `PixelPainter.Tint` 로 카드 화면과 같은 어둡게 하는 셰이더를 씌운다.

## 확인한 것과 증거

PlayMode 시험 `AdventureScreenPlayTests.Capture_the_design_states` 가 손으로 채운 값 30가지 상태를 1080×1920, 540×960, 1170×2532 에서 찍는다. 시작 씬에는 아직 잇지 않았다.

| 장면 | 그림 (180×320 을 3배) |
|---|---|
| 갈림길 문 셋 | ![갈림길](images/adventure-screen/cross_a_3.png) |
| 보스 갈림길 | ![보스](images/adventure-screen/cross_boss.png) |
| 이벤트(수상한 상자) | ![이벤트](images/adventure-screen/event_box.png) |
| 이벤트 결과 | ![이벤트 결과](images/adventure-screen/event_box_result.png) |
| 쉼터 | ![쉼터](images/adventure-screen/rest_main.png) |
| 쉼터 단련 목록 | ![단련](images/adventure-screen/rest_train.png) |
| 보물 | ![보물](images/adventure-screen/treasure.png) |
| 유물 고르기 | ![유물 둘](images/adventure-screen/relic_two.png) |
| 유물을 고른 직후 | ![고른 직후](images/adventure-screen/relic_picked.png) |
| 결과(승리) | ![승리](images/adventure-screen/result_win.png) |
| 결과(패배) | ![패배](images/adventure-screen/result_lose.png) |
| 시작 화면, 저장 알림 띠 | ![시작](images/adventure-screen/start_prev.png) |
| "새로 시작" 확인 창 | ![확인](images/adventure-screen/start_confirm.png) |
| 전투 화면 유물 줄 | ![유물 줄](images/adventure-screen/battle_strip.png) |
| 유물 줄 도움말 | ![도움말](images/adventure-screen/battle_open.png) |

시안 | 유니티 | 다른 픽셀(빨강): ![갈림길 비교](images/adventure-screen/compare-cross_a_3.png) ![시작 비교](images/adventure-screen/compare-start_prev.png) ![전투 비교](images/adventure-screen/compare-battle_open.png)

팩 원본 조각, 새로 찍은 그림, 유니티 캡처를 같은 3배로: ![타일셋 비교](images/adventure-screen/tileset-compare.png)

시안과 다른 점은 아래가 전부다.

- 바닥 금 무늬의 자리: 유니티는 전투 화면과 같은 바닥 배치(칸 좌표 해시)를, 시안은 무작위 시드를 쓴다. 시작 화면 차이 픽셀의 대부분이다.
- 가운데·오른쪽 맞춤 글이 1px 오른쪽: 시안은 글 폭을 PIL 글꼴 상자(잉크 + 1~2px)로 재고, 유니티는 잉크 폭으로 잰다. 칩도 조각마다 1px 좁다. 전투·카드 화면과 같은 규칙이라 그대로 둔다.
- 유물을 고른 직후: 시안은 고르지 않은 카드의 사각형 전체(모서리 바닥 포함)를 어둡게 하고, 유니티는 카드 모양만 어둡게 한다.
- 전투 화면의 펫: 시안은 예전 펫 그림(고양이)을, 유니티는 #52 의 실제 펫 셋을 그린다. 아래 패시브 줄 아이콘도 그래서 다르다.

## 2단계: 실제 모험으로 잇기

- 무엇: 게임의 첫 씬(`Assets/Scenes/AdventureGame.unity`)에서 시작 화면 → 갈림길과 방들 → 결과 → 시작 화면이 실제 모험 규칙(`AdventureSession`)으로 돈다. 전투는 전투 화면, 카드 3택과 칸 교체는 카드 화면을 그대로 쓴다. 시험 런 씬(RunScreen)은 시험용으로 남았다.
- 언제: 2027-01-02

### 어떻게 이었나

- **`AdventureGame` 이 차례를 나눈다.** 모험의 차례(`AdventurePhase`)를 보고 전투면 `RunBattleHost`, 3택이면 `CardFlow`, 나머지는 `AdventureScreen` 에 맡긴다. 화면이 고른 것(`AdventurePick`)은 모험의 선택(`AdventureChoice`)으로 바꿔 `Submit` 한다. 단련 줄은 그 줄 카드의 얻은 순서로 바꾼다.
- **보기 값은 `AdventureViewBuilder` 가 채운다.** 숫자는 모두 세션의 창구(`Preview`, `EventOptions`, `PreviewTrain`, `PreviewParty`, `PreviewRelics`)가 준 것이고, 빌더는 글자와 그림만 고른다.
- **카드 화면은 창구 하나(`ICardRun`)로 시험 런과 모험을 함께 받는다.** 시험 런은 `RunCardRun`, 모험은 `AdventureCardRun` 이다. 위 막대 윗줄은 "전투 2/5" 대신 "스테이지 1-5" 가 된다.
- **차례가 바뀔 때마다 저장한다.** 고른 뒤, 판의 승패가 난 때(결과 창을 닫기 전), 3택·칸 교체·고른 뒤의 카드 화면 단계마다, 배속·자동전투를 바꾼 뒤다. 저장이 실패하면 게임을 막지 않고 화면 아래에 띠를 4초 띄운다(전투·카드 화면 위에도).
- **저장이 처음이면 시작 구성(기사와 펫 셋)을 가진 것으로 만든다.** 새 모험은 고른 캐릭터와 장착한 펫으로 시작하고, 무기는 시작 구성 파일의 것이다.

### 확인한 것과 증거

- `AdventureGamePlayTests` 는 실제 프레임에서 사람이 누르는 자리를 눌러 15방을 이기고(모든 몬스터가 약한 시험용 데이터), 보스만 센 데이터로 마지막 방에서 진다. 두 모험 모두 같은 시드와 같은 선택을 규칙에만 넣은 모험과 저장 바이트가 같다. 차례마다 앱을 껐다 켜서 이어하기를 눌러도 같은 차례의 같은 바이트에서 잇는다. 화면 종류마다 입력을 막는 동안 누른 것은 떼어도 고르지 않는다.
- `AdventureGameScenePlayTests` 는 첫 씬을 그대로 읽어 사람 순서로 한 모험을 한다. 판은 전투 화면에서 자동전투·3배속으로 하고, 화면 종류마다 1080×1920, 540×960, 1170×2532 에서 누를 자리가 보이는 캔버스 안에 있는지 본다.

| 순서 | 장면 | 그림 (180×320 을 3배) |
|---|---|---|
| 1 | 시작 화면 | ![시작](images/adventure-screen/walk_01_start.png) |
| 2 | 첫 전투(자동·3배속) | ![전투](images/adventure-screen/walk_02_battle.png) |
| 3 | 카드 3택 "스테이지 1-1" | ![3택](images/adventure-screen/walk_03_cards.png) |
| 4 | 갈림길 | ![갈림길](images/adventure-screen/walk_04_crossroad.png) |
| 5 | 쉼터 | ![쉼터](images/adventure-screen/walk_05_rest.png) |
| 6 | 단련 목록 | ![단련](images/adventure-screen/walk_06_train.png) |
| 7 | 이벤트(오래된 샘) | ![이벤트](images/adventure-screen/walk_07_event.png) |
| 8 | 이벤트 결과 | ![결과](images/adventure-screen/walk_08_event_result.png) |
| 9 | 엘리트 전투 | ![엘리트](images/adventure-screen/walk_09_elite_battle.png) |
| 10 | 유물 고르기 | ![유물](images/adventure-screen/walk_10_relic.png) |
| 11 | 엘리트 3택 | ![엘리트 3택](images/adventure-screen/walk_11_cards_elite.png) |
| 12 | 보물 | ![보물](images/adventure-screen/walk_12_treasure.png) |
| 13 | 보스 전투(위 벽에 유물 줄) | ![보스](images/adventure-screen/walk_13_boss_battle.png) |
| 14 | 결과(승리) | ![승리](images/adventure-screen/walk_14_result.png) |

## 3단계: 캡처를 보고 고친 것

- 무엇: 지예 님이 2단계 캡처를 보고 짚은 글자 겹침 둘과, 이어하기에서 판이나 고른 카드를 잃는 둘을 고쳤다.
- 언제: 2027-01-02

### 고친 것

- **카드 3택·유물 고르기의 위 막대를 두 줄로 나눴다.** 윗줄은 작은 글씨로 "스테이지 1-5"(값은 흰색), 아랫줄은 제목이다. 예전에는 왼쪽 "스테이지" 글자(30px)가 가운데 제목과 겹쳤다. 가장 긴 3택 제목도 건너뛰기 버튼 2px 앞에서 끝난다. 시험 런의 "전투 4/5" 도 같은 배치다.
- **단련 목록 제목 밑에 런 막대와 같은 판을 깔았다.** 제목이 벽 윗면의 밝은 띠 위에 있어 읽기 어려웠다.
- **판의 승패가 나는 순간 모험에 넣고 저장한다.** 전투 화면이 승패를 알리면(`RunBattleHost.Decided`) 결과 창을 닫기 전에 `FinishBattle` 과 저장을 한다. 결과 창에서 앱을 끄고 이어하면 이긴 판은 카드 3택부터, 진 판은 패배 결과 창부터다. 싸우는 도중에 끄면 그 판을 처음부터 하는 것은 그대로다.
- **카드 화면이 교체 단계에서 시작할 수 있다.** 모험이 교체 중이면(`PendingPick`) 고른 카드를 든 교체 화면이 바로 뜨고, 취소하면 같은 3택으로 돌아간다. 카드 화면은 단계가 바뀔 때마다 저장한다. 저장 형식은 그대로다(예전부터 교체 단계를 담았다).

### 다시 생기지 않게 한 것

- 그리는 도구(`PixelPainter`)가 한 프레임에 찍은 글자 상자와 칠한 면을 기록한다. 시험(`TextLayoutCheck`)은 모든 모험 화면의 견본·눌러서 만든 상태와, 15방을 지나는 동안 뜬 모든 화면·카드 3택·교체 화면에서 글자끼리 1px 이상 떨어졌는지, 글자가 누를 자리에 걸치지 않는지, 벽 윗면 줄 위의 글자 밑에 바탕이 있는지 본다. 위에 그린 창이 가린 글자는 보지 않는다.

| 화면 | 그림 (180×320 을 3배) |
|---|---|
| 카드 3택 | ![3택](images/adventure-screen/walk_03_cards.png) |
| 엘리트 3택 | ![엘리트 3택](images/adventure-screen/walk_11_cards_elite.png) |
| 유물 고르기 | ![유물](images/adventure-screen/walk_10_relic.png) |
| 단련 목록 | ![단련](images/adventure-screen/walk_06_train.png) |
| 칸 교체(시험 런) | ![교체](images/adventure-screen/step3_replace.png) |

## 남은 것

- 진 모험의 결과 창은 시험으로 확인했지만 씬에서 찍지 않았다. 1단계의 손으로 채운 그림(`result_lose.png`)이 같은 모양이다.
- 포기(새로 시작의 "포기하고 시작")는 모험을 패배로 끝낸다. 기획서의 "간 만큼 보상" 은 보상 규칙이 없어 아직 주지 않고, 확인 창 글에서도 뺐다.
- 이슈 #64 의 나머지 다섯 가지(시험 런 저장 읽기, 패배 문구의 적 이름, 이벤트 칩 비율 합, 카드 입력 판정 중복, 씬 캡처의 좌표 변환)는 아직이다.
