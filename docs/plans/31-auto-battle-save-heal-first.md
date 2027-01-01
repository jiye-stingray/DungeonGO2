# GH-31 자동전투: 에너지 모았다 쓰기와 회복 먼저

## 목표

지예 님 결정(2027-01-01, BattleLab 비교를 보고 고름)대로 플레이어 자동전투를 바꾼다.

1. 에너지는 "모았다 쓰기"다. 가장 비싼 스킬을 쓸 만큼 모은 뒤 쓴다.
2. HP 가 절반 이하면 회복 스킬을 먼저 쓴다. 쓸 수 있으면 회복부터다.

뜻은 지예 님이 본 숫자와 맞춘다. 기준은 BattleLab 의 `save` 방식이다.

## 범위

- 규칙: `Assets/Scripts/Battle/AutoBattlePolicy.cs`, `BattleEnums.cs`. 전투 본체(`BattleSimulation`)는 고치지 않는다.
- 데이터: `Assets/Data/Battle/battle-config.json` 의 `autoBattlePolicy` 에 `energyUse`, `healFirst` 두 칸을 더한다. 읽기 둘(`BattleDataReader`, `Tools/BattleCli/BattleFiles.cs`)이 같이 읽는다.
- 몬스터의 행동은 바꾸지 않는다. 패턴 없는 보스·엘리트는 지금처럼 바로 쓰고 회복을 앞세우지 않는다.
- BattleLab 에 예전 방식 `immediate` 를 남긴다. 규칙은 `AutoBattlePolicy` 하나이고, 방식은 정책의 두 칸만 바꾼다. `save` 방식의 모으는 목표도 `AutoBattlePolicy.SavingGoal` 을 같이 쓴다.
- 밸런스 수치는 바꾸지 않는다.
- 재생·화면 코드는 고치지 않는다. 기준 로그가 바뀌어 재생 테스트의 행동 목록만 같이 맞춘다.

## 정한 뜻 (AI 결정, 지예 님 확인 전)

| 경우 | 동작 |
|---|---|
| 모으는 목표 | 지금 에너지 상한 안에 드는 능동 스킬 중 가장 높은 코스트. 패시브와 펫 스킬은 세지 않는다 |
| 상한보다 비싼 스킬 | 목표에서 뺀다. 상한 안의 스킬이 없으면 모으지 않는다(일반 공격) |
| 목표에 닿은 턴 | 규칙 6-1~6-5 그대로 고른다. 적이 많으면 전체 공격이 먼저이고, 그다음 코스트 순, 같은 코스트는 목록 순서 |
| 목표 스킬을 쓸 수 없을 때(봉인 등) | 그 턴의 후보에서 고르므로 다른 스킬이나 일반 공격이 나간다. 멈추지 않는다. 봉인은 아직 규칙에 없고, 생기면 `CanUse` 가 막아 같은 길을 탄다 |
| 행동 불가 | 선택 단계 자체가 없다(02 규칙 3-4). 바뀌지 않는다 |
| 대상 없음 | 적이 모두 죽으면 전투가 끝나 선택이 없다 |
| 회복 먼저 | HP 가 `healThresholdPercent`(50) 이하이고 쓸 수 있는 회복 스킬이 있으면, 모으는 중이어도 회복을 쓴다. 회복이 여럿이면 `skillPriority` 로 고른다 |
| 회복을 쓸 수 없을 때 | 모으기와 규칙 6 으로 넘어간다 |
| 회복이 가장 비싼 스킬일 때 | HP 가 높아도 그 코스트까지 모은다(save 와 같은 목표). 지금 판에는 이런 판이 없다 |

## 완료조건

- AC-1 자동전투가 가장 비싼 스킬 코스트까지 일반 공격으로 모은 뒤 쓴다. 회복 스킬이 없는 여섯 판에서 BattleLab `auto` 와 `save` 가 판마다 같은 결과다.
- AC-2 HP 50% 이하이고 회복을 쓸 수 있으면 회복이 먼저 나간다. 모으는 중에도 그렇다.
- AC-3 몬스터의 행동은 그대로다. 패턴 없는 보스가 바로 쓰고 회복을 앞세우지 않는다.
- AC-4 BattleLab `immediate` 가 바꾸기 전 코드의 `auto` 와 판마다 같다. `save` 도 바꾸기 전과 같다.
- AC-5 전투 JSON 일곱 판을 `immediate`, `auto`, `save` 로 5,000판씩 같은 시드로 돌린 표(승률, 라운드, 남은 HP, 회복 사용 횟수). 나빠지는 판을 적는다.
- AC-6 바뀐 기준 로그와 테스트는 원인이 정책 하나뿐임을 확인하고 맞춘다. 예전 입력을 예전 정책(`Immediate`, `healFirst` false)으로 돌리면 일곱 기준 로그 모두 예전과 글자까지 같다. 입력을 끝까지 늘린 스킬·상태 판은 지금 입력을 예전 정책으로 돌리면 고른 주체(`by=`)와 대상 규칙(`rule=`) 표시만 예전과 다르다.
- AC-7 `Tools/check.sh`, `Tools/battlelab-check.sh`, 유니티 EditMode·PlayMode, CI 가 통과한다.

## 검사 기록

| 검사 | 결과 |
|---|---|
| `Tools/check.sh` | 통과, BattleTests 1,085개 |
| `Tools/battlelab-check.sh` | 통과, BattleLabTests 45개 |
| 유니티 EditMode (커밋 5eb04b6, 6000.3.16f1 batchmode) | 1,108개 통과 |
| 유니티 PlayMode (커밋 5eb04b6) | 2개 통과 |
| 바꾸기 전 코드와 판마다 대조 | `immediate`·`save` 가 바꾸기 전 `auto`·`save` 와 35,000판씩 같다. 회복 없는 여섯 판에서 `auto` 와 `save` 가 30,000판 같다 |
| 기준 로그 일곱 개의 원인 확인 | 위 AC-6 의 세 대조가 일곱 판 모두 같다 |
| CI (PR #33, 커밋 8ed9361) | Battle .NET Tests 통과(1분 54초), Unity Tests 통과(8분 26초). [실행 53063449789](https://github.com/jiye-stingray/DungeonGO2/actions/runs/53063449789) |
