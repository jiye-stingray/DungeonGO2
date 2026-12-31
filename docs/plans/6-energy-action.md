# 02 에너지 & 행동 선택 (GH-6)

목표: 플레이어와 보스가 일반 공격으로 모은 에너지로 스킬을 골라 쓰고, 에너지 변화와 고른 행동이 터미널 로그에 보인다. 행동을 입력해 같은 전투를 다시 돌릴 수 있다.
기획서: 노션 `DungeonGO2 / 기획서` 02 에너지 & 행동 선택 (2026-09-25 판), 핵심 시스템의 "확정된 전제". 저장소가 공개라 원문은 옮기지 않고 `02 규칙 4-1` 처럼 번호로 가리킨다. 앞 단계: [3-battle-core.md](3-battle-core.md)

## 무엇이 달라지나

게임 화면은 바뀌지 않는다. 터미널에서 전투를 돌리면 에너지와 고른 스킬이 보인다.

```
$ ~/.dotnet/dotnet run --project Tools/BattleCli -- --seed 918273
unit 0 Ally Player player slot=0 hp=1000 atk=100 spd=10 energy=2/3 gainPerTurn=0 gainPerBasicAttack=1 skills=0:skill_smash,1:skill_fireball,2:skill_cleave
...
3 ActionChosen actor=0 action=Skill skill=1:skill_fireball targets=1 energy=2->0 by=AutoBattle
...
16 ActionChosen actor=0 action=BasicAttack targets=1 energy=0->0 by=AutoBattle
17 Damaged actor=0 target=1 amount=99 hp=50
18 EnergyChanged actor=0 target=0 amount=1 energy=1
```

- `--actions basic,skill_cleave` 를 주면 플레이어의 첫 턴부터 차례로 그 행동을 쓰고, 다 쓰면 나머지는 자동전투가 이어 간다. 같은 시드와 같은 행동이면 로그가 글자까지 같다.
- 보스가 에너지를 모아 스킬을 쓰는 판(`Assets/Data/Battle/boss-battle.json`)이 하나 더 있다.

## 정한 것

### 미결 사항과 빈 곳 (팀 결정)

| # | 정한 것 | 이유 |
|---|---|---|
| D1 | 엘리트는 스킬이 하나라도 있으면 에너지를 가지고 보스처럼 고른다. 없으면 일반 몬스터처럼 일반 공격만 한다. 보스는 스킬이 없어도 에너지를 가진다 (1-3, 미결 2) | 1-3 이 엘리트를 "스킬 유무에 따라"로 열어 두었다. 핵심 시스템에는 "스킬 있는 보스만"이라고 되어 있지만 더 자세한 02 를 따른다 |
| D2 | 일반 몬스터에 스킬이나 에너지 설정을 넣으면 전투를 만들 때 거절한다. 플레이어·보스·스킬 있는 엘리트에 에너지 설정이 없거나, 스킬 없는 엘리트에 있으면 그것도 거절한다 | 1-3 과 어긋난 데이터가 조용히 무시되면 찾기 어렵다 |
| D3 | 에너지가 없는 유닛(일반 몬스터, 스킬 없는 엘리트)의 행동은 `chosenBy` 를 비운다 | 데이터 정의는 세 값만 두지만, 7-1 에 "선택 단계가 없다"고 되어 있어 어느 값도 맞지 않는다. 에너지가 있으면 스킬이 없어도 `Manual` 이나 `AutoBattle` 이다 |
| D4 | 입력한 행동이 비용 부족이면 받지 않고(`false`) 계속 기다린다. 자동으로 일반 공격으로 바꾸지 않는다 | 3-3. 버튼이 어두워진 스킬을 누른 것과 같다 |
| D5 | `EnergyChanged` 이벤트를 더한다. 충전과 획득·소모 효과에만 남기고, 실제로 바뀐 양이 0 이면 남기지 않는다. 스킬 코스트는 `ActionChosen` 의 `energyBefore`·`energyAfter` 로만 남긴다 | 02 에 충전을 알릴 이벤트가 없다. 코스트까지 남기면 같은 변화가 두 번 기록된다 |
| D6 | `Sequential` 은 "쓸 수 있는 스킬 중 목록 순서가 가장 빠른 것"이다 (6-4) | 뜻이 적혀 있지 않다. 지난 선택을 기억하지 않아도 되는 쪽을 골랐다 |
| D7 | 전체 타겟 우선(6-3)은 후보에 전체 타겟 스킬이 있을 때 후보를 그것만으로 좁히는 것이다. "적"은 고르는 유닛의 반대 진영이다 | 이어지는 6-4 를 그대로 쓸 수 있고, 보스에게도 같은 규칙이 통한다 |
| D8 | 일반 공격 충전은 판정이 끝난 뒤, 살아 있고 전투가 끝나지 않았을 때만 한다. 대상이 도중에 죽어 때리지 못해도 충전한다 | 2-3 의 "시도한 사실이 조건"과 1-6 의 "죽은 유닛"을 함께 지킨다 |
| D9 | 상한과 충전량을 바꾸는 효과(5-1)는 만들지 않는다. 값은 전투를 만들 때 정해지고 그대로다 | 07 버프로 다루고 지속 턴이 있다고 적혀 있다. 지금은 바꿀 것이 없다 |

### 기획서끼리 다른 곳

- 핵심 시스템의 "조작"에는 "턴마다 에너지가 충전"된다고 되어 있고, 같은 페이지의 "에너지 수치"와 02 규칙 2-2 는 턴 시작 충전이 없다고 한다. 더 자세한 뒤쪽을 따른다(`gainPerTurn` 기본 0).
- 알려 둘 것: 기본 규칙(6-4 HighestCost)은 지금 낼 수 있는 것 중 가장 비싼 스킬을 바로 쓴다. 코스트 1 스킬이 있으면 에너지가 3 까지 모이지 않아 코스트 3 스킬은 자동전투에서 한 번도 나오지 않는다. 규칙대로 두고 `docs/decisions.md` 의 "다음 기획서로 넘긴 질문"에 적는다.

### 구현에서 정한 것

- 02 는 이제 진짜 규칙이라 `IBattleRules` 에서 빼 `BattleSimulation` 과 `AutoBattlePolicy` 에 둔다. 12 가 채울 "보스 행동 패턴"만 자리로 남긴다.
- `Energy` 는 밖에서 바꿀 수 없다. `ChangeEnergy` 한 곳과 스킬 코스트 차감만 바꾼다(01 의 `ApplyDamage` 와 같은 약속).
- `skillInstanceId` 는 유닛 번호 순, 유닛 안에서는 스킬 목록 순으로 0 부터.
- 수치는 정수만 쓴다. 회복 기준(6-2)은 `CurrentHp * 100 <= Hp * healThresholdPercent` 를 long 으로 비교한다.

## 넣지 않는 것

- 화면(에너지 게이지, 스킬 버튼, 보스 게이지).
- 03 타겟팅: 포커스, 재지정, 다른 타겟 타입. 04: 에너지 스탯 합산. 05: 명중·크리·방어. 06: 효과 목록, 회복, 패시브, 슬롯, 레벨. 07: 버프와 상한·충전량 변경. 12: 행동 패턴 테이블의 형식.
- 스킬 코스트를 바꾸는 효과(4-3). 고르는 순간의 `Cost` 를 읽는 자리가 한 곳이라 생기면 거기에 더한다.

### 임시 규칙

01 의 임시 규칙 중 "에너지 충전"과 "행동 선택"은 없어진다. 나머지는 01 계획서의 표 그대로다. 새로 생기는 임시 규칙은 아래이고, 넷째 줄을 빼면 `TemporaryBattleRules.cs` 에 있다.

| 자리 | 임시 규칙 | 바꿀 기획서 |
|---|---|---|
| 스킬 타겟 | `SingleEnemy` 는 일반 공격과 같은 대상, `AllEnemies` 는 살아 있는 반대 진영 전부(슬롯 순), `Self` 는 자신 | 03 |
| 스킬 피해 | `max(1, Atk × coefPercent × (100 + r) / 10000)`. 일반 공격은 `coefPercent` 100 으로 같은 식. 대상마다 난수 하나 | 05 |
| 회복 스킬 | 고를 수 있고 에너지도 쓰지만 HP 는 바뀌지 않는다. 예시 데이터에는 넣지 않는다 | 06 |
| 스킬 정의 | `SkillDef` 는 `Id`, `Cost`, `TargetType`, `Effect`(Damage / Heal 하나), `CoefPercent` 뿐이다 | 06 |
| 보스 행동 패턴 | 패턴이 없다고 답한다. 그래서 보스는 자동전투 AI 로 고른다(7-3) | 12 |

## 구조

```mermaid
flowchart LR
    CLI["Tools/BattleCli<br>JSON·행동 목록 읽기"] --> SIM
    TEST["Assets/Tests/EditMode/Battle"] --> SIM
    subgraph RULES["Assets/Scripts/Battle (DungeonGO2.Battle, 엔진 비참조)"]
        SIM["BattleSimulation<br>에너지 충전·차감, 행동 확정"] --> UNIT["BattleUnit<br>Energy, EnergyConfig, Skills"]
        SIM --> POL["AutoBattlePolicy<br>6-1 ~ 6-5 로 스킬 고르기"]
        SIM --> IR["IBattleRules<br>CanAct, TryGetPattern, SelectTargets, ResolveAction"]
        POL --> UNIT
        TMP["TemporaryBattleRules"] -. 구현 .-> IR
        UNIT --> SK["SkillInstance · SkillDef"]
    end
```

| 새로 / 바뀜 | 하는 일 |
|---|---|
| 새 `EnergyConfig` | `MaxEnergy`, `InitialEnergy`, `GainPerTurn`, `GainPerBasicAttack`. 만든 뒤 바뀌지 않는다. 생성자가 음수와 `InitialEnergy > MaxEnergy` 를 거절한다 |
| 새 `SkillDef`, `SkillInstance` (`BattleSkill.cs`) | 정의(바뀌지 않음, 생성자가 값을 거른다)와 전투 안의 스킬 하나(`InstanceId`, `OwnerUnitId`, `Def`) |
| 새 `AutoBattlePolicy` | `SkillPriority`, `HealThresholdPercent`, `PreferAoeWhenEnemies`. `Choose(유닛, 살아 있는 적 수)` 가 스킬 또는 null(일반 공격)을 준다 |
| `UnitSetup` | `int? Energy` 대신 `EnergyConfig EnergyConfig` 와 `List<SkillDef> Skills`(기본 빈 목록) |
| `BattleSetup` | `AutoBattlePolicy`(없으면 거절) |
| `BattleUnit` | `Energy` 는 밖에서 읽기만. `EnergyConfig`(에너지가 없으면 null), `Skills`, `CanUse(skill)`(자기 스킬이고 코스트가 충분한가) |
| `BattleSimulation` | `SubmitAction(ActionType, int? skillInstanceId = null)`, `ChangeEnergy(대상, 증감, 행위자, 발동 주체)`, 아래 턴 흐름 |
| `IBattleRules` | `GainEnergy`·`ChooseAction` 을 빼고 `bool TryGetPattern(battle, unit, out SkillInstance skill)` 을 더한다. `SelectTargets`·`ResolveAction` 은 `ActionType` 대신 `SkillInstance skill`(일반 공격이면 null)을 받는다 |
| `BattleEvent` | `ActionChosenPayload` 에 `SkillInstanceId?`, `EnergyBefore?`, `EnergyAfter?`, `ChosenBy?`. 새 `EnergyChangedPayload`(`Amount` 실제로 바뀐 양, `Energy` 바뀐 뒤) |
| `BattleEnums` | `ActionType.Skill`, `EventType.EnergyChanged`, 새 `Chooser`, `SkillPriority`, `TargetType`(SingleEnemy, AllEnemies, Self), `EffectType`(Damage, Heal) |

턴 흐름에서 바뀌는 곳
1. 에너지 충전 단계: 에너지가 있고 `GainPerTurn` 이 0 보다 크면 `ChangeEnergy`. 행동 가능 판정보다 앞이라 행동 불가여도 일어난다.
2. 행동 선택: 넣어 둔 입력(`Manual`) → 에너지가 없으면 일반 공격(`chosenBy` 비움) → 플레이어가 아니고 `TryGetPattern` 이 true 면 그 스킬(`Pattern`. null 은 일반 공격, 코스트가 부족하면 일반 공격) → `AutoBattlePolicy.Choose`(`AutoBattle`).
3. 고른 직후, `SelectTargets` 를 부르기 전에 코스트를 뺀다. 돌려주는 길은 없다. `TryGetPattern` 과 `SelectTargets` 는 고르기만 한다. 그 안에서 `ApplyDamage`, `ChangeEnergy`, `SetAutoBattle`, `SetSpeed` 를 부르면 `InvalidOperationException` 이다. `SelectTargets` 에서 전투가 끝나면 이미 뺀 코스트가 어느 이벤트에도 남지 않고, `TryGetPattern` 에서 그 유닛이 죽으면 죽은 유닛이 행동하기 때문이다.
4. `ResolveAction` 이 끝나고 일반 공격이면 AfterAction 을 부르기 직전에 `GainPerBasicAttack` 만큼 `ChangeEnergy`.

`ChangeEnergy` 의 약속: 트리거와 규칙 안에서만 부른다(밖이면 `InvalidOperationException`). 이 전투의 유닛이 아니면 `ArgumentException`. 에너지가 없는 유닛, 죽은 유닛, 끝난 전투에는 아무 일도 하지 않는다. 0 과 `MaxEnergy` 사이로 자른다.

데이터 파일

| 파일 | 바뀌는 값 |
|---|---|
| `battle-config.json` | `autoBattlePolicy`: `skillPriority` HighestCost, `healThresholdPercent` 50, `preferAoeWhenEnemies` 3 |
| `sample-battle.json` | 플레이어에 `energy`(3, 2, 0, 1)와 `skills`: `skill_smash`(코스트 1, SingleEnemy, 130), `skill_fireball`(2, SingleEnemy, 150), `skill_cleave`(3, AllEnemies, 100) |
| 새 `boss-battle.json` | 위와 같은 플레이어. 적은 보스 `mon_slime_king`(Hp 600, Atk 50, Spd 9, 슬롯 0, `energy` 3·0·0·1, `skill_king_slam` 코스트 2 SingleEnemy 200)와 기존 슬라임 둘(슬롯 1, 2) |

`energy` 와 `skills` 는 JSON 에서 빼도 된다(일반 몬스터). 저장 형식은 없다.

## 카드

| 카드 | 하는 일 | 선행 | 화면 변화 |
|---|---|---|---|
| C1 테스트 공백 | 01 대조에서 남은 한 곳(지워도 테스트가 통과하는 정렬 줄)을 없앤다 | 없음 | 없음 |
| C2 에너지와 스킬 행동 | 에너지 보유·충전·차감·조작, 스킬 입력, 이벤트와 로그 글, CLI 의 `energy`·`skills` 읽기. 자동전투는 아직 일반 공격만 | C1 | 로그에 에너지 |
| C3 자동 선택과 몬스터 | `AutoBattlePolicy`, 패턴 자리, 보스·엘리트·일반의 선택 | C2 | 로그에 스킬 |
| C4 행동 입력으로 다시 돌리기 | CLI `--actions`, 보스 판, 기준 로그 둘 | C3 | `--actions` |

카드는 모두 `BattleSimulation.cs` 나 기준 로그에 닿으므로 차례로 한다. 01 계획서의 "모든 카드에 해당하는 것"(`.meta` 를 직접 만들기, C# 9, `record`·`init`·`Assert.Multiple` 금지)이 그대로 적용된다.

기준 로그의 기대값은 구현 출력으로 만들지 않는다. 규칙만 보고 따로 짠 계산기의 출력을 코디네이터가 준다. 구현 출력이 다르면 어느 쪽이 틀렸는지 먼저 가린다.

01 의 테스트 중 바뀌는 것은 아래뿐이고, 기대하는 전투 동작은 그대로다.
- 규칙 자리가 없어져 호출 기록의 `GainEnergy n`, `ChooseAction n` 을 뺀다. 충전은 `EnergyChanged` 이벤트로, 자동 선택은 `ActionChosen` 의 `chosenBy` 로 본다.
- `BattleTestKit` 의 기본 플레이어는 `EnergyConfig(0, 0, 0, 0)` 과 스킬 없음이라 01 의 이벤트 목록과 HP(282, 372)가 그대로다. 에너지가 있는 적이 필요한 테스트는 종류를 Boss 로 바꾼다.
- `ResolveAction` 을 직접 부르는 두 테스트(`DamageToDeadUnit_ChangesNothing`, `DamageAfterEnd_ChangesNothing`)는 `ActionType.BasicAttack` 자리에 null 을 준다.
- C3 에서 정책이 필수가 되므로 `BattleSetup` 을 직접 만드는 `AutoBattle_IsOffByDefault` 에 정책을 넣는다.
- `BattleTestKit.Sample` 은 01 의 값 그대로 두고, 기준 로그 테스트는 예시 데이터와 같은 판을 따로 만든다.
- 기준 로그 `seed-918273.txt` 는 예시 데이터가 바뀌므로 새 기대값으로 바꾼다. C2 의 기대 로그는 01 의 기준 로그에 에너지 표시와 `EnergyChanged` 줄만 더한 것과 같다.

### C1 테스트 공백
- 고침: `BattleSimulation.cs`
- `State.UnitList` 는 만들 때 플레이어, 적 슬롯 순이고 LINQ 정렬은 같은 값의 순서를 지킨다. 그래서 `StartRound` 의 `.ThenBy(Side)`·`.ThenBy(SlotIndex)` 는 둘 다 지워도 동작이 같고, 어떤 테스트도 잡을 수 없다. 두 줄을 지우고 순서가 어디서 오는지 주석 한 줄을 둔다. 잘못된 호출 뒤 상태를 보지 않던 공백은 01 의 PR 에서 이미 메웠다.
- 완료조건: AC-1.

### C2 에너지와 스킬 행동
- 새로: `EnergyConfig.cs`, `BattleSkill.cs`, `Assets/Tests/EditMode/Battle/BattleEnergyTests.cs`, `BattleSkillActionTests.cs`
- 고침: `Assets/Scripts/Battle/` 의 `BattleEnums`, `BattleSetup`, `BattleUnit`, `BattleEvent`, `IBattleRules`, `TemporaryBattleRules`, `BattleSimulation`, `BattleLogText`; `Assets/Tests/EditMode/Battle/` 의 `BattleTestKit` 과 위에 적은 01 테스트, `Golden/seed-918273.txt`; `Assets/Data/Battle/sample-battle.json`; `Tools/BattleCli/BattleFiles.cs`, `Tools/check.sh`
- 이 카드에서 에너지가 있는 유닛의 자동 선택은 언제나 일반 공격(`AutoBattle`)이다. `TryGetPattern` 은 C3 에서 더한다.
- 완료조건: AC-3, AC-4, AC-5, AC-6, AC-7, AC-10, AC-11(스킬·에너지 부분). `Tools/check.sh` 통과.

### C3 자동 선택과 몬스터
- 새로: `AutoBattlePolicy.cs`, `Assets/Tests/EditMode/Battle/BattleAutoChoiceTests.cs`
- 고침: `BattleSetup`, `BattleSimulation`, `IBattleRules`, `TemporaryBattleRules`, `BattleTestKit`, `BattleGoldenLogTests`, `Golden/seed-918273.txt`, `battle-config.json`, `Tools/BattleCli/BattleFiles.cs`, `Tools/check.sh`
- 완료조건: AC-8, AC-9, AC-11(정책 부분). `Tools/check.sh` 통과.

### C4 행동 입력으로 다시 돌리기
- 새로: `Assets/Data/Battle/boss-battle.json`, `Golden/seed-918273-boss-actions.txt`
- 고침: `Tools/BattleCli/Program.cs`, `Tools/check.sh`, `BattleGoldenLogTests.cs`, `BattleReplayTests.cs`
- `--actions <행동,행동,...>`: `basic` 또는 스킬 id. 주지 않으면 처음부터 자동전투다. 주면 수동으로 시작해 플레이어 턴마다 하나씩 `SubmitAction` 하고, 다 쓰면 자동전투를 켠다. 규칙은 CLI 에 두지 않는다. 받아들일지는 `SubmitAction` 이 정한다.
- 잘못된 행동은 전투를 돌리다 알게 되므로 로그는 끝까지 돈 뒤에만 쓴다.
- 완료조건: AC-2, AC-11(CLI 부분), AC-12. `Tools/check.sh` 통과.

## 검증

숫자는 규칙을 파이썬으로 따로 짜서 얻었다. `E(상한, 시작, 턴, 공격)` 은 `EnergyConfig` 다.

- **AC-1 01 완료조건 대조의 테스트 공백이 남지 않는다.**
  - 큐가 SPD 만 거꾸로 봄(오름차순), 만들 때의 슬롯 정렬을 지움, 큐에서 플레이어를 맨 뒤로 보냄, 음수 피해가 HP 를 깎고 예외를 던지게 함 → 각각 테스트가 하나 이상 실패한다(실패 출력을 증거로 남기고 되돌린다).
- **AC-2 CLI 로그에 에너지 변화와 고른 행동이 보이고, 행동을 입력해 같은 전투를 다시 돌릴 수 있다.**
  - `--seed 918273` → 종료 코드 0, 첫 행동 `action=Skill skill=1:skill_fireball targets=1 energy=2->0 by=AutoBattle`, 마지막 줄 `Win` 9라운드, 플레이어 HP 402. 기준 로그와 글자까지 같다.
  - `--seed 918273 --battle Assets/Data/Battle/boss-battle.json --actions basic,skill_cleave,basic,basic,basic,skill_cleave` 두 번 → 두 출력이 같고 기준 로그 `seed-918273-boss-actions.txt` 와 글자까지 같다. `Win` 8라운드, 플레이어 HP 182. `actor=0` 인 ActionChosen 의 앞 여섯 개는 `by=Manual`, 나머지 두 개는 `by=AutoBattle`.
  - 같은 판을 `--actions` 없이 돌림 → `Win` 11라운드, HP 71. 그 로그에서 플레이어가 고른 행동을 순서대로 `--actions` 에 넣음 → `by=` 뒤를 뺀 로그가 같다.
  - (규칙 테스트) 스킬·일반 공격·자동을 섞은 입력을 새 전투에 다시 넣음 → 같은 글.
- **AC-3 에너지는 정해진 유닛만 가지고 정해진 값으로 시작한다. (1-1 ~ 1-3, 2-1)**
  - 스킬 없는 플레이어 E(3,2,0,1), 스킬 없는 보스 E(3,1,0,1), 스킬 있는 엘리트 E(3,0,0,1), 스킬 없는 엘리트, 일반 몬스터 → BattleStart 콜백에서 읽은 `Energy` 가 2, 1, 0, null, null.
  - 같은 `BattleSetup` 으로 전투를 끝까지 돌린 뒤 새로 만듦 → 다시 시작값이다(이월 없음).
- **AC-4 충전. (2-2 ~ 2-4)**
  - 플레이어 E(3,2,0,1), 자동(일반 공격만) → 첫 턴 `EnergyChanged amount=1 energy=3`, 둘째 턴은 상한이라 이벤트 없음. 턴 시작에는 충전이 없고, 라운드가 바뀌어도 값이 이어진다.
  - E(3,0,2,0) → `CanAct` 가 불릴 때 이미 2, 다음 턴 3(넘친 1은 버림), 이벤트의 `amount` 는 2 와 1. `CanAct` 가 false 여도 충전된다.
  - AfterAction 콜백이 본 에너지는 충전된 값, 판정 중(`ResolveAction`)에 본 값은 충전 전 값.
  - 판정이 피해를 하나도 주지 않음(빗나감 대역), 대상이 BeforeAction 에서 죽음 → 둘 다 충전된다. 마지막 적을 일반 공격으로 죽임 → `UnitDied`, `EnergyChanged`, `BattleEnded` 순서.
  - 행위자인 보스가 자기 판정 중 반사로 죽음, 플레이어가 자기 행동 중 죽어 패배 → 충전 없음.
  - 스킬을 쓴 턴에는 `GainPerBasicAttack` 충전이 없다.
- **AC-5 행동 종류와 1턴 1행동. (3-1 ~ 3-4)**
  - 수동, E(3,2,0,1), 코스트 1·2·3 스킬 → 대기 중 코스트 3 입력은 `false` 이고 계속 대기(이벤트와 에너지 그대로), 이어서 코스트 2 입력은 `true`. 그다음 첫 `Step()` 에서 플레이어의 ActionChosen 과 판정이 한 번씩 나고, 두 번째 `Step()` 의 TurnStarted 는 unit 1 이다.
  - 에너지 3 에서 코스트 1 스킬 두 개를 `Step()` 전에 연달아 입력 → 둘째는 `false`, 첫 스킬만 한 번 판정되고 에너지는 2 다. 남은 에너지로 더 행동하지 않고 턴이 끝나며, 다음 자기 턴에 같은 스킬을 다시 쓸 수 있다(→ 1).
  - `(Skill, null)`, `(Skill, 없는 번호)`, `(Skill, 보스의 스킬 번호)`, `(BasicAttack, 스킬 번호)`, 대기 중이 아닐 때의 스킬 입력 → 모두 `false`, 상태 그대로.
  - 에너지 0 에서 일반 공격 입력 → `true`. 에너지 0 인 행동 불가 유닛은 일반 공격도 하지 않고 ActionChosen 이 없다.
- **AC-6 차감 시점과 환불 없음. (4-1, 4-2)**
  - 에너지 2 에서 코스트 2 → `SelectTargets` 와 BeforeAction 콜백이 읽은 에너지가 모두 0, `ActionChosen` 은 `energyBefore` 2, `energyAfter` 0.
  - 대상이 BeforeAction 에서 죽어 때리지 못함, 판정이 피해를 주지 않음 → 에너지 0 그대로.
  - `SelectTargets` 안에서 `ApplyDamage`, `ChangeEnergy`, `SetAutoBattle`, `SetSpeed` → `InvalidOperationException`, HP·에너지·이벤트 그대로.
- **AC-7 에너지 조작. (5-1 의 획득·소모, 5-2, 5-3)**
  - TurnStart 콜백에서 상한 3, 현재 2 인 유닛에 +5 → 3, 이벤트 `amount=1`. 이어 -9 → 0, `amount=-3`. 이어 -1, 0 → 이벤트 없음. `int.MaxValue`, `int.MinValue` 도 넘치지 않는다.
  - 에너지 없는 유닛, 죽은 유닛, BattleEnd 콜백 안 → 아무 일도 없다.
  - 발동 주체를 Companion 0 으로 줌 → 이벤트의 `sourceRef` 가 Companion 0.
  - `Step()` 밖 → `InvalidOperationException`, 다른 전투의 유닛 → `ArgumentException`, 상태 그대로.
- **AC-8 자동 선택. (6-1 ~ 6-5)** 스킬은 목록 순서대로 적는다. 괄호는 코스트. 상대 수는 따로 적지 않으면 1.

| 에너지 | 스킬 | 정책과 상황 | 고르는 것 |
|---|---|---|---|
| 2 | a(1), b(2), c(3) | HighestCost | b |
| 3 | a(1), b(2), c(2) | HighestCost, 동점 | b |
| 2 | a(2), b(1), c(1) | LowestCost, 동점 | b |
| 2 | c(3), b(2), a(1) | Sequential | b |
| 0 | a(1) | 기본 | 일반 공격 |
| 3 | a(1), 회복(2) | HP 51/100, 기준 50 | a |
| 3 | a(1), 회복(2) | HP 505/1000, 25000000/30000000, 기준 50 | a |
| 3 | a(1), 회복(2) | HP 50/100, 기준 50 | 회복 |
| 1 | 회복(1) | HP 51/100, 기준 50 | 일반 공격 |
| 3 | 전체(1), b(3) | 적 3, 기준 3 | 전체 |
| 3 | 전체(1), b(3) | 적 4 중 2 생존, 기준 3 | b |
| 2 | 전체(3), b(1) | 적 3, 기준 3 | b |

  - 자동으로 고른 행동은 `chosenBy=AutoBattle`, 입력한 행동은 `Manual`. 대기 중에 자동을 켬 → 그 턴부터 위 규칙으로 고른다.
- **AC-9 몬스터의 선택. (7-1 ~ 7-3)**
  - 일반 몬스터, 스킬 없는 엘리트 → 언제나 일반 공격, `chosenBy`·`energyBefore`·`energyAfter` 가 비어 있다.
  - 패턴이 없는 보스 E(3,0,0,1), 코스트 2 스킬 하나 → 일반, 일반, 스킬, 일반, 일반, 스킬(`AutoBattle`). 스킬 있는 엘리트도 같다.
  - 패턴이 코스트 3 스킬을 가리킴 → 에너지 3 이면 그 스킬, 2 면 일반 공격(충전됨), 둘 다 `Pattern`. 패턴이 일반 공격을 가리킴 → 쓸 수 있는 스킬이 있어도 일반 공격, `Pattern`. 패턴이 그 유닛의 것이 아닌 스킬을 줌 → `ArgumentException`.
  - `TryGetPattern` 안에서 `ApplyDamage`, `ChangeEnergy` → `InvalidOperationException`, HP·에너지·이벤트 그대로.
  - 플레이어의 자동전투에는 패턴을 묻지 않는다.
- **AC-10 이벤트와 로그. (데이터 정의의 ActionChoice)**
  - 스킬 턴·일반 공격 턴·일반 몬스터 턴이 섞인 짧은 판의 이벤트 전체를 손으로 적은 목록과 비교한다. 로그 글만으로 각 유닛의 마지막 에너지를 계산하면 `BattleState` 와 같다.
- **AC-11 잘못된 값은 전투를 만들 때 이름을 대고 거절한다.** 모두 `ArgumentException` 이고 메시지에 이름이 있다.
  - `maxEnergy`·`initialEnergy`·`gainPerTurn`·`gainPerBasicAttack` 음수, 시작이 상한보다 큼(`initialEnergy`).
  - 플레이어·보스·스킬 있는 엘리트에 에너지 설정 없음, 일반 몬스터·스킬 없는 엘리트에 에너지 설정 있음(`energy`), 일반 몬스터에 스킬 있음, 스킬 목록이나 항목이 null(`skills`).
  - 스킬 id 가 비었거나 공백·제어 문자가 있음(`id`. 로그 한 줄을 지킨다), 코스트 0 이하(`cost`), `coefPercent` 가 1~10000 밖, 없는 `targetType`·`effect`·`unitType` 이름(쉼표로 이은 것 포함), 피해인데 Self 이거나 회복인데 Self 가 아님(`targetType`).
  - 정책 없음(`autoBattlePolicy`), 없는 `skillPriority`, `healThresholdPercent` 가 0~100 밖, `preferAoeWhenEnemies` 0 이하.
  - CLI 에 위의 값이 든 JSON → 종료 코드 1, 표준 출력 없음, 표준 오류 한 줄에 위의 이름.
  - CLI 에 같은 인자를 두 번 줌 → 위와 같고 오류에 그 인자. 앞의 값을 조용히 버리지 않는다.
  - `--actions` 에 모르는 행동, 빈 칸, 비용이 모자란 스킬 → 위와 같고 오류에 `--actions` 와 몇 번째 행동인지. 전투가 끝나고 행동이 남음 → `--actions` 와 남은 수. 플레이어의 스킬 id 가 겹치거나 `basic` 이거나 쉼표가 있어 글로 가리킬 수 없음 → `--actions` 와 그 id.
- **AC-12 빌드와 테스트.** `Tools/check.sh`, PR 의 `Battle .NET Tests` 와 `Unity Tests` 통과. .NET 과 유니티의 전투 테스트 이름과 결과가 같다. 규칙 어셈블리의 엔진 비참조 검사가 새 파일까지 본다.

일어나지 않는 것: 돈 부족과 옛 저장 데이터는 재화와 세이브가 없어 해당 없다. 연타는 AC-5 와 01 의 `DoubleSubmit_UsesOnlyTheFirst` 가 본다.

### 02 규칙과 완료조건 대응

| 규칙 | 덮는 곳 |
|---|---|
| 1-1, 1-2, 1-3 | AC-3, AC-11 |
| 1-4 | 하지 않음. 펫은 01 부터 유닛이 아니고(01 AC-12) 펫 스킬은 06 |
| 2-1 ~ 2-4 | AC-3, AC-4. "빗나가도"는 판정 자리의 대역으로 본다(명중은 05) |
| 2-5 | 설정을 값으로 받는 데까지. 스탯 합산은 04 |
| 3-1 ~ 3-4 | AC-5. 행동 불가를 만드는 상태는 07 |
| 4-1, 4-2 | AC-6 |
| 4-3 | 하지 않음. 코스트를 바꾸는 효과가 없다 |
| 5-1 | 획득·소모는 AC-7. 상한·충전량 변경은 07(D9) |
| 5-2, 5-3 | AC-7 |
| 6-1 ~ 6-5 | AC-8 |
| 6-6 | 01 의 임시 타겟 규칙. 03 이 바꾼다 |
| 7-1 ~ 7-3 | AC-9. 패턴 테이블의 형식은 12 |
| 8-1, 8-2, 8-3 | AC-5, AC-8 과 01 의 `Manual_WaitsAndResumesTheSameTurn`. 시간을 재는 코드가 없어 백그라운드도 같은 대기다 |

## 계획 검토에서 반영하지 않은 것

Codex 검토(gpt-6.3-astra, 1회)의 지적은 아래를 빼고 모두 반영했다.

- 앱 백그라운드 전환·복귀를 실제로 해 보는 검증: 전투를 띄우는 화면과 앱이 아직 없다. 규칙 쪽은 시간과 앱 상태를 읽지 않고 대기 상태가 그대로 있다는 것까지 본다. 화면을 만들 때 실제로 확인한다.
- 게이지, 버튼의 코스트 숫자와 비활성 표시, 보스 게이지: 화면이라 범위 밖이다. 화면은 `Energy`, `EnergyConfig`, `Skills`, `CanUse` 를 읽으면 된다.
- 능동 스킬 4개 제한: 슬롯은 06 규칙 3 이다. 지금 막으면 슬롯 규칙의 절반만 생긴다.
- 펫 배틀 스킬의 주기 발동(06), 상한·충전량 변경(07), 코스트 변경(4-3)이 완료조건에 없다는 지적: "넣지 않는 것"과 대응표대로 그 기획서의 몫이다.

## 구조 판정에서 반영하지 않은 것

- 플레이어와 정책 값이 JSON 과 `BattleTestKit` 에 각각 있다: 유니티에는 JSON 을 읽는 코드가 없어 01 부터 기준 로그로 맞춰 본다. 두 JSON 의 플레이어가 같은지는 `Tools/check.sh` 가 비교한다. 로그에 드러나지 않는 정책 값(회복 기준)의 차이는 잡지 못한다. 데이터를 ScriptableObject 로 옮길 때 한 곳으로 모은다.
- 대기·선택 중·행동 중을 상태 하나로 합치기: 01 부터 있던 구조다. 제출된 행동이 두 필드에 겹치던 것만 줄였다.
