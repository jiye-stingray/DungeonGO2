# 01 전투 코어 (GH-3)

목표: 01 기획서의 규칙대로 전투 한 판이 시작부터 승패까지 터미널에서 돌아간다.
기획서: 노션 `DungeonGO2 / 기획서` 01 전투 코어 (2026-09-25 판). 저장소가 공개라 원문은 옮기지 않고 `01 규칙 5-4` 처럼 번호로 가리킨다.

## 무엇이 달라지나

게임 화면은 바뀌지 않는다. 터미널에서 시드를 주면 플레이어 1명과 슬라임 3마리가 끝까지 싸우고 로그가 나온다.

```
$ ~/.dotnet/dotnet run --project Tools/BattleCli -- --seed 918273
battle seed=918273 maxRounds=50
unit 0 Ally Player player slot=0 hp=1000 atk=100 spd=10
unit 1 Enemy Normal mon_slime_01 slot=0 hp=300 atk=40 spd=8
...
1 RoundStarted round=1 queue=0,1,2,3
2 TurnStarted actor=0
3 ActionChosen actor=0 action=BasicAttack targets=1
4 Damaged actor=0 target=1 amount=101 hp=199
...
98 BattleEnded result=Win reason=EnemiesDefeated round=10
```

- CLI 는 언제나 자동전투로 돈다. 고를 행동이 일반 공격 하나뿐이라 수동 입력은 테스트로만 확인하고, 터미널 입력은 02 에서 고를 것이 생기면 더한다.
- PR 마다 유니티 없이 도는 .NET 검사가 하나 더 생긴다.

## 정한 것

### 미결 사항과 승패 처리 (팀 결정)

| # | 정한 것 | 이유 |
|---|---|---|
| D1 | 라운드 상한을 넘기면 패배. 50 라운드의 RoundEnd 까지 처리하고 51 라운드를 시작하려 할 때 끝낸다 (3-8, 미결 1) | 규칙 문장이 이미 패배이고, 무승부는 재도전 흐름이 있어야 뜻이 생긴다 |
| D2 | 라운드 중 SPD 변동은 예외 없이 다음 라운드부터 (3-3, 미결 3) | 예외가 필요한 스킬이 아직 없고, 큐가 고정이면 행동 순서 바가 거짓말하지 않는다 |
| D3 | 소환은 없다 (미결 2) | 06 에서도 구현 보류인 효과다 |
| D4 | 이벤트 타입은 RoundStarted, TurnStarted, ActionChosen, Damaged, UnitDied, BattleEnded 여섯 개 (미결 4) | 01 만으로 실제로 나는 것만 둔다. 뒤 기획서가 자기 것을 더한다 |
| D5 | 앱 종료 복구는 하지 않는다. 시드와 입력만으로 같은 판이 다시 나오는 것은 테스트로 보인다 (미결 5) | 복구 방식을 고를 때 필요한 근거를 먼저 만든다 |
| D6 | 행동은 BeforeAction 부터 AfterAction 까지다. 그 안에서 마지막 적이 죽으면 AfterAction 뒤에 승리를 확정하고 TurnEnd 는 부르지 않는다. 그 사이 플레이어가 죽으면 패배 (5-4, 5-6) | "킬 시" 효과를 살리면서 동시 사망은 패배라는 규칙을 지킨다 |
| D7 | 행동 밖에서 마지막 적이 죽으면 바로 승리 | 기다려 줄 AfterAction 이 없다 |
| D8 | 행동하던 몬스터가 자기 행동 중 죽으면 AfterAction 까지 부르고 TurnEnd 는 부르지 않는다. 자기 TurnStart 에서 죽으면 그 턴의 남은 단계를 모두 건너뛴다 | 죽은 유닛은 턴을 받지 않는다(1-6). 07 규칙 5-3 과도 맞다 |
| D9 | BattleEnd 는 결과가 정해진 뒤 한 번만 부른다. 결과가 정해지면 BattleEnd 안을 포함해 HP 가 더 바뀌지 않는다 | 결과가 두 번 정해지는 길과, 이긴 뒤 플레이어가 죽는 상태(5-3 과 충돌)를 함께 없앤다 |
| D10 | 배속과 자동전투 값은 전투를 만들 때 밖에서 받는 데까지만 한다 (7-4) | 유지하는 일은 세이브의 몫이다 |

### 기획서에서 더 찾은 빈 곳 (제안)

| # | 빈 곳 | 제안과 이유 |
|---|---|---|
| G1 | 자동전투 중 로직이 끝까지 한 번에 돌면 7-3 의 "언제든 끄기"를 할 틈이 없다 | 시뮬레이션은 `Step()` 한 번에 유닛 턴 하나만 나아간다. 부르는 쪽이 연출 속도에 맞춰 당겨 쓰고, 끄면 다음 플레이어 턴부터 멈춘다 |
| G2 | 마지막 적의 UnitDied 처리 안에서 또 피해가 나면 승패 체크가 겹친다 (5-1, 5-2) | 패배는 HP 가 바뀔 때마다 즉시, 승리는 가장 바깥 HP 변경이 끝난 뒤 한 번 본다. 사망 폭발이 여러 번 나뉘어 들어와도 "동시 사망은 패배"가 유지된다 |
| G3 | 승리 때 같은 시점에 남은 트리거를 부르는지 5-3 과 5-4 의 문장이 다르다 | 승리도 남은 트리거를 건너뛴다(D6 의 AfterAction 만 예외). 5-4 의 "즉시"를 따른다 |
| G4 | BeforeAction 에서 행위자나 대상이 죽었을 때가 없다 | 행위자가 죽으면 판정을 건너뛰고 AfterAction 은 부른다(D8 과 같은 줄기). 대상만 죽으면 피해 없이 AfterAction 으로 간다. 재지정은 03 규칙 4-3 이 채운다 |
| G5 | BattleEnd 트리거와 결과 확정의 순서가 5-5 와 6 의 표에서 다르게 읽힌다 | `result` 를 먼저 정하고 → BattleEnd 트리거 → `BattleEnded` 이벤트. 로그의 마지막 줄이 언제나 결과가 되고, BattleEnd 콜백은 이미 정해진 `result` 를 읽을 수 있다. 규칙 6 의 표("승패 확정 직후")를 따른다 |
| G6 | "피격 시"(4-7)와 06 의 "HP 변동 직후"는 트리거 9종 표에 없다 | 이번에는 아홉 개만 둔다. 판정 자리(아래 `ResolveAction`)를 밖에서 바꿔 넣을 수 있어 05·06 이 그 안에서 평가할 수 있다 |
| G7 | `phase` 에 전투 시작·라운드 시작·종료 뒤 값이 없다 | 값을 늘리지 않는다. 첫 턴 앞은 TurnStart 로 두고, 끝났는지는 `result` 로 본다 |
| G8 | 몬스터 `unitId` 가 입력 순서인지 슬롯 순서인지 모호하다 (1-3) | `slotIndex` 오름차순으로 1부터. 슬롯에 빈 칸이 있어도 된다 |
| G9 | 04·05 는 float 스탯과 소수 배율을 쓰는데 이번 결정은 전투 계산에 부동소수점을 쓰지 않는 것이다 | 이번에는 부딪히지 않는다. 05 를 만들 때 정수 고정소수로 옮길지 정해야 한다 |

### 구현에서 정한 것

- 난수는 SplitMix64 를 직접 둔다. `System.Random` 은 런타임마다 구현이 다를 수 있다. 범위 값은 `min + Next() % (max - min + 1)` 로 뽑는다.
- 필드 이름은 01 데이터 정의를 따르되 C# 프로퍼티는 `CurrentHp` 처럼 쓰고, JSON 과 로그는 `camelCase` 로 쓴다.
- 자동전투의 기본값은 꺼짐이다(핵심 시스템 "수동 선택이 기본"). CLI 만 스스로 켠다.
- 행동을 넣은 뒤 다음 `Step()` 전에 자동전투를 켜면, 그 턴은 이미 넣은 행동을 쓰고 다음 플레이어 턴부터 자동이다.
- 저장소 루트에 `Tools/`(CLI 와 dotnet 검사)와 `docs/` 를 추적한다. 유니티 프로젝트 폴더만 추적한다는 CLAUDE.md 문장은 C1 에서 코디네이터가 고친다. 터미널 실행기는 유니티가 컴파일하면 안 되므로 `Assets/` 밖에 있어야 한다.
- 배속과 자동전투 토글은 이벤트로 남기지 않는다. 배속이 달라도 로그가 같아야 하기 때문이다(7-1).
- 전투를 만들 때의 잘못된 값은 예외, 전투 중의 잘못된 입력은 `false` 다. 앞의 것은 데이터 오류이고, 뒤의 것은 늦게 눌린 버튼이라 흔하다.

## 넣지 않는 것

- 02~07 의 규칙: 에너지 증감, 스킬, 포커스와 타겟 지정 입력, 스탯 합산, 명중·회피·크리·방어·쉴드 흡수, 회복, 상태이상.
- 화면, 이미지, 유니티 씬 연결, 세이브, AI 플레이어.
- 데이터 정의에서 뺀 필드. 그 타입을 정하는 기획서 때 더한다.

| 자리 | 뺀 것 | 더할 때 |
|---|---|---|
| BattleUnit | `skills`, `statusEffects` | 06, 07 |
| BattleState | `focus` | 03 |
| BattleCompanion | `skillInstanceIds` | 06 |
| StatBlock | Hp·Atk·Spd 를 뺀 14개 | 04, 05 |
| ActionChosen payload | 에너지, 스킬, `chosenBy` | 02 |
| BattleConfig | `tieBreak`. 값이 하나로 고정이라 읽을 곳이 없다 | 다른 동속 규칙이 생길 때 |

### 임시 규칙

`TemporaryBattleRules.cs` 한 파일에 모은다.

| 자리 | 임시 규칙 | 바꿀 기획서 |
|---|---|---|
| 에너지 충전 | 아무 일도 하지 않는다. `energy` 초기값은 입력값(null 가능) 그대로 | 02 규칙 2 |
| 행동 가능 판정 | 언제나 가능 | 07 규칙 6 |
| 행동 선택 | 자동 플레이어와 몬스터 모두 일반 공격 | 02 규칙 6·7 |
| 타겟 지정 | 플레이어는 살아 있는 적 중 `slotIndex` 가 가장 작은 유닛, 몬스터는 플레이어 | 03 규칙 2~6 |
| 판정·피격 | 피해 = `max(1, Atk × (100 + r) / 100)`, r 은 ±`temporaryDamageSpreadPercent` 의 정수 난수 하나, 곱셈은 long. 죽은 대상은 난수도 뽑지 않고 건너뛴다. 쉴드는 0 으로 시작하고 막지 않는다 | 05 전체 |

## 구조

```mermaid
flowchart LR
    CLI["Tools/BattleCli<br>인자·JSON 읽기, 출력"] --> SIM
    CLI --> LOG
    TEST["Assets/Tests/EditMode/Battle<br>유니티와 dotnet 이 같이 실행"] --> SIM
    TEST --> LOG
    subgraph RULES["Assets/Scripts/Battle (DungeonGO2.Battle, 엔진 비참조)"]
        LOG["BattleLogText"] --> STATE
        SIM["BattleSimulation"] --> STATE["BattleState·BattleUnit·BattleEvent"]
        SIM --> RNG["BattleRandom"]
        SIM --> IR["IBattleRules"]
        TMP["TemporaryBattleRules"] -. 구현 .-> IR
    end
```

| 클래스 | 하는 일 |
|---|---|
| `BattleSetup`, `BattleConfig` | 전투를 만드는 입력. 시드, 유닛, 동반자, 배속, 자동전투, 상한값. 잘못된 값은 여기서 거른다 |
| `BattleState`, `BattleUnit`, `BattleCompanion`, `BattleEvent` | 01 데이터 정의. 밖에서는 읽는다. `CurrentHp`·`IsAlive` 는 규칙 어셈블리 안에서만 바꾸고, `Stats`·`Energy` 는 뒤 기획서가 바꿀 수 있게 연다 |
| `BattleSimulation` | 라운드, 큐, 턴 단계, 트리거, 승패. 진행하는 함수는 `Step()` 하나 |
| `IBattleRules` | 뒤 기획서가 채울 다섯 자리. 이 기능의 유일한 인터페이스 |
| `TemporaryBattleRules` | 위 임시 규칙. 테스트는 `IBattleRules` 를 구현한 대역이 이것을 감싸 한 자리만 바꾼다 |
| `BattleRandom` | 시드 하나로 도는 정수 난수 |
| `BattleLogText` | 상태와 이벤트를 글로 바꾼다. 줄바꿈은 `\n`, 숫자는 InvariantCulture |

밖에서 쓰는 것
- `Step()` → `Advanced` / `WaitingForInput` / `Ended`. 유닛 턴 하나까지 나아간다. 첫 호출은 BattleStart 와 1라운드 시작을, 라운드가 넘어갈 때는 RoundEnd 와 RoundStart 를 앞에 붙여 처리한다. 대기 중이었으면 그 턴의 행동 선택부터 잇고 TurnStart 를 다시 부르지 않는다.
- `SubmitAction(ActionType)`, `SetAutoBattle(bool)`, `SetSpeed(int)` 는 값만 바꾸고 진행은 다음 `Step()` 이 한다.
- `Subscribe(TriggerType, 콜백)` 은 첫 `Step()` 전에만 되고, 같은 시점은 등록한 순서대로 부른다. 콜백은 시점, 유닛, 원인 유닛을 받는다.
- `ApplyDamage(대상, 양, 행위자, 발동 주체)` 가 피해로 HP 를 깎는 단 하나의 창구다(최대 HP 가 줄어 잘리는 것은 [04 계획서](13-stat-model.md)의 보정이 맡는다). 트리거와 규칙 안에서만 부를 수 있다. 밖에서 HP 를 바꿀 수 있으면 시드와 입력만으로 결과가 정해지지 않는다(8-1). Damaged 기록 → HP 0 이면 `isAlive=false`, UnitDied 기록과 트리거 → 승패 체크(G2) 순서다. 죽은 대상과 결과가 정해진 뒤의 호출은 무시하고, 음수는 예외다.
- 콜백이나 규칙 안에서 `Step()` 을 부르면 예외다. 콜백이나 규칙이 예외를 던진 전투는 중간 상태라 그 자리에서 멈춘다(바깥 콜백이 삼켜도 이벤트가 더 나지 않고, 그 `Step()` 과 뒤의 `Step()` 은 예외).
- `Roll(min, max)` 이 난수를 뽑는 단 하나의 길이다. `ApplyDamage` 처럼 트리거와 규칙 안에서만 되고, 난수 객체는 밖에 내주지 않는다.

`GainEnergy` 는 `Energy` 가 null 이 아닌 유닛에게만 부른다(4-2).

`IBattleRules` 의 다섯 자리는 `GainEnergy`, `CanAct`, `ChooseAction`, `SelectTargets`, `ResolveAction` 이다. 마지막 자리는 피해 숫자만이 아니라 "판정·피격" 단계 전체를 맡는다. 다단 히트(05), 효과(06), 일반 공격 뒤 에너지 충전(02 규칙 2-3)이 모두 이 단계 안이라서다.

저장 형식은 없다. 데이터 파일은 아래 둘이고 규칙 어셈블리는 읽지 않는다. `temporaryDamageSpreadPercent` 는 `BattleConfig` 가 아니라 `TemporaryBattleRules` 생성자로 넘긴다.

| 파일 | 값 |
|---|---|
| `Assets/Data/Battle/battle-config.json` | `maxEnemies` 5, `maxRounds` 50, `speedOptions` [1,2,3], `temporaryDamageSpreadPercent` 5 |
| `Assets/Data/Battle/sample-battle.json` | `battleId`, `speed` 1, 플레이어(Hp 1000, Atk 100, Spd 10), 슬라임 3마리(Hp 300, Atk 40, Spd 8, 슬롯 0~2) |

## 카드

| 카드 | 하는 일 | 고칠 파일 | 선행 카드 | 화면 변화 |
|---|---|---|---|---|
| C1 검사 바탕 | 규칙 어셈블리와 난수, dotnet 프로젝트, 스크립트, CI job, 엔진 비참조 검사 | 아래 | 없음 | 없음 |
| C2 전투 진행 | 자료형, 입력 검증, 라운드·턴·트리거·사망·승패, 임시 규칙 | 아래 | C1 | 없음 |
| C3 입력과 로그 글 | 수동 대기, 자동전투·배속, 로그 글, 다시 돌리기 | 아래 | C2 | 없음 |
| C4 CLI 와 기준 로그 | JSON 데이터, CLI, 저장된 기준 로그 비교 | 아래 | C3 | 터미널 출력 |

모든 카드에 해당하는 것
- 새 `Assets/` 파일과 폴더의 `.meta` 는 워커가 직접 만든다. guid 는 `uuidgen | tr -d - | tr A-Z a-z` 로 새로 뽑고, 파일은 기존 `SmokeTests.cs.meta`, 폴더는 `EditMode.meta`, asmdef 는 `DungeonGO2.Tests.EditMode.asmdef.meta` 의 모양을 따른다. 코디네이터가 유니티로 연 뒤 `.meta` 가 바뀌거나 새로 생기지 않는지 `git status` 로 확인한다.
- 문법은 C# 9 까지다. `record` 와 `init` 은 유니티에 `IsExternalInit` 이 없어 컴파일되지 않으니 쓰지 않는다. dotnet 은 net10.0 이라 이것을 잡지 못하고 유니티 컴파일이 잡는다. .NET Standard 2.1 에 없는 API 도 쓰지 않는다.
- 테스트는 유니티의 NUnit 이 3.5 기반이라 거기 있는 것만 쓴다. `Assert.Multiple` 은 쓰지 않는다. `UnityEngine` 을 쓰는 `SmokeTests.cs` 는 dotnet 에 링크하지 않는다.

### C1 검사 바탕
- 새로: `Assets/Scripts/Battle/DungeonGO2.Battle.asmdef`(noEngineReferences true), `Assets/Scripts/Battle/BattleRandom.cs`, `Assets/Tests/EditMode/Battle/BattleAssemblyTests.cs`, `Assets/Tests/EditMode/Battle/BattleRandomTests.cs`, `Tools/Battle.sln`, `Tools/Battle/DungeonGO2.Battle.csproj`(net10.0), `Tools/BattleTests/BattleTests.csproj`(net10.0), `Tools/check.sh`
- 고침: `Assets/Tests/EditMode/DungeonGO2.Tests.EditMode.asmdef`(references 에 `DungeonGO2.Battle`), `.gitignore`, `.github/workflows/ci.yml`
- csproj 는 `Compile Include="../../Assets/..."` 로 링크하고 LangVersion 9.0, ImplicitUsings 끔. 어셈블리 이름은 유니티와 같은 `DungeonGO2.Battle`.
- 허락받은 NuGet 패키지 Microsoft.NET.Test.Sdk 17.14.1, NUnit 3.14.0, NUnit3TestAdapter 4.6.0 은 `BattleTests.csproj` 에만 넣는다. 규칙 프로젝트를 netstandard2.1 이 아니라 net10.0 으로 두는 것은, netstandard2.1 이면 SDK 가 허락받지 않은 `NETStandard.Library.Ref` 를 nuget.org 에서 더 받기 때문이다.
- `.gitignore` 는 `/Tools/**/*.csproj`, `/Tools/**/*.sln` 을 예외로 열고 `/Tools/**/bin/`, `/Tools/**/obj/` 를 무시한다. 루트의 유니티 생성 csproj·sln 은 계속 무시한다.
- `Tools/check.sh` 는 `dotnet` 이 PATH 에 없으면 `~/.dotnet/dotnet` 을 쓰고 `Tools/Battle.sln` 을 빌드·테스트한다. ci.yml 의 새 job `Battle .NET Tests`(ubuntu, setup-dotnet 10.0.x)도 이 스크립트를 부른다. 파일 머리의 흐름 설명을 맞추고 `Unity Tests` job 은 그대로 둔다.
- `BattleAssemblyTests` 는 규칙 어셈블리의 참조 목록에 `UnityEngine`·`UnityEditor` 로 시작하는 것이 없는지, 규칙 소스에 `UnityEngine`·`UnityEditor`·`System.Random`·`new Random(`·`float`·`double` 이 없는지 본다(주석에 써도 걸린다). 소스 폴더는 현재 폴더에서 위로 올라가며 찾는다(유니티는 프로젝트 루트, dotnet 은 bin 에서 시작한다). 찾은 `.cs` 가 0개면 실패다.
- 완료조건: `Tools/check.sh` 종료 코드 0. AC-3 의 세 경우. 난수 시드 0 의 첫 세 값이 `E220A8397B1DCDAF`, `6E789E6AA1B965F4`, `06C45D188009454F`. `git status` 에 bin/obj 가 없다.

### C2 전투 진행
- 새로: `Assets/Scripts/Battle/` 의 `BattleEnums.cs`, `BattleUnit.cs`(StatBlock 포함), `BattleCompanion.cs`, `BattleConfig.cs`, `BattleSetup.cs`, `BattleState.cs`, `BattleEvent.cs`(SourceRef, payload 포함), `IBattleRules.cs`, `TemporaryBattleRules.cs`, `BattleSimulation.cs`, 그리고 `Assets/Tests/EditMode/Battle/` 의 `BattleTestKit.cs`(전투 만들기, 자리 바꿔 넣기, 트리거 기록), `BattleSetupTests.cs`, `BattleContractTests.cs`, `BattleOrderTests.cs`, `BattleTurnFlowTests.cs`, `BattleOutcomeTests.cs`
- 이 카드에서는 자동전투로만 돈다. 수동이면 `Step()` 이 `WaitingForInput` 을 주는 데까지 만든다.
- 완료조건: AC-5, AC-6, AC-7, AC-10a, AC-12 의 테스트 통과. `Tools/check.sh` 통과.

### C3 입력과 로그 글
- 새로: `Assets/Scripts/Battle/BattleLogText.cs`, `Assets/Tests/EditMode/Battle/BattleInputTests.cs`, `Assets/Tests/EditMode/Battle/BattleReplayTests.cs`
- 고침: `Assets/Scripts/Battle/BattleSimulation.cs`, `Assets/Tests/EditMode/Battle/BattleTestKit.cs`
- 완료조건: AC-2a, AC-8, AC-10b, AC-11 의 테스트 통과. `Tools/check.sh` 통과.

### C4 CLI 와 기준 로그
- 새로: `Assets/Data/Battle/battle-config.json`, `Assets/Data/Battle/sample-battle.json`, `Tools/BattleCli/BattleCli.csproj`(net10.0), `Tools/BattleCli/Program.cs`, `Tools/BattleCli/BattleFiles.cs`(JSON 읽기), `Assets/Tests/EditMode/Battle/BattleGoldenLogTests.cs`, `Assets/Tests/EditMode/Battle/Golden/seed-918273.txt`
- 고침: `Tools/Battle.sln`, `Tools/check.sh`, `.gitattributes`(`/Assets/Tests/**/*.txt text eol=lf`. 외부 에셋의 글 파일은 건드리지 않는다)
- 인자는 `--seed <int>`(필수), `--config <파일>`, `--battle <파일>`. 자동전투는 CLI 가 켠다. 두 JSON 은 빌드 때 실행 폴더로 복사해 어느 폴더에서 불러도 기본값으로 쓴다(원본은 `Assets/Data` 한 벌). 모르는 키는 오류로 본다.
- 기준 로그는 `.gitignore` 의 `*.log` 를 피해 `.txt` 로 둔다. `BattleGoldenLogTests` 는 유니티에서 System.Text.Json 을 못 쓰므로 같은 값을 테스트 코드로 만들어 비교하고, `check.sh` 는 JSON 을 읽은 CLI 출력을 같은 기준 로그와 비교한다. 로그에 나오는 값(스탯, 슬롯, 상한, 피해 폭)이 데이터와 테스트에서 어긋나면 여기서 걸린다. 배속은 로그에 나오지 않아 걸리지 않는다. `check.sh` 는 저장소 밖 폴더(`/tmp`)에서도 CLI 를 한 번 불러 데이터 찾기가 현재 폴더에 기대지 않는지 본다.
- 규칙을 일부러 바꿨을 때만 CLI 출력으로 기준 로그를 새로 만들고, PR 에서 차이를 읽는다.
- 완료조건: AC-1, AC-2b, AC-4, AC-9, AC-10c. `Tools/check.sh` 통과.

## 검증

- **AC-1 시드를 준 CLI 한 번으로 전투가 시작부터 승패까지 돌고 이벤트 로그가 나온다.**
  - `--seed 918273` → 종료 코드 0, 첫 이벤트 `RoundStarted round=1 queue=0,1,2,3`, 마지막 줄 `BattleEnded result=Win reason=EnemiesDefeated round=10`, 플레이어 HP 282. (이 절의 숫자는 계획 때 규칙을 파이썬으로 따로 짜서 얻었다. 다르면 어느 쪽이 틀렸는지 먼저 가린다)
  - 슬라임을 5마리로 늘린 임시 JSON 과 같은 시드 → 7라운드에 `result=Lose reason=PlayerDied`, 종료 코드 0.
- **AC-2 같은 시드와 입력이면 로그가 글자까지 같다. 다른 시드면 로그가 달라질 수 있다.**
  - (AC-2a, C3) 918273 두 번 → 같은 글. 918273 과 1 → 머리 두 부분(시드, 유닛)을 뺀 이벤트가 다르다. 첫 피해가 101 과 104, 끝날 때 플레이어 HP 가 282 와 372.
  - 수동으로 플레이어 행동 3번 → 자동 켬 → 자동으로 고른 플레이어 행동이 정확히 2번 나온 뒤 끔 → 다시 `WaitingForInput` → 끝까지 수동. 이 입력 목록을 새 시뮬레이션에 다시 넣음 → 같은 글(D5).
  - 문화권을 `ar-SA`, `de-DE`, `tr-TR` 로 바꿈 → 같은 글, `\r` 없음.
  - (AC-2b, C4) 기준 로그 `seed-918273.txt` 와 dotnet, 유니티 EditMode, CLI 출력이 글자까지 같다.
- **AC-3 규칙 어셈블리는 UnityEngine 을 참조하지 않고, 그것을 자동 검사가 확인한다.**
  - 지금 소스 → `BattleAssemblyTests` 통과.
  - `using UnityEngine;` 한 줄을 넣음 → dotnet 빌드 실패.
  - `#if UNITY_5_3_OR_NEWER` 로 감싸 넣음 → dotnet 빌드는 되고 소스 문자열 테스트가 실패. 두 실패 출력을 증거로 남기고 되돌린다.
- **AC-4 CLI 는 규칙을 복사하지 않고 같은 소스를 쓴다.**
  - `git ls-files Tools` 의 `.cs` → `Program.cs`, `BattleFiles.cs` 둘뿐. `BattleCli.csproj` 는 `Tools/Battle` 을 ProjectReference 로 쓰고 PackageReference 가 없다.
  - `TemporaryBattleRules` 의 피해 식을 잠깐 바꿈 → CLI 출력도 바뀌어 `check.sh` 의 기준 로그 비교가 실패한다. 실패 출력을 증거로 남기고 되돌린다.
- **AC-5 행동 순서: SPD 내림차순, 동속은 아군 먼저, 적끼리는 슬롯 순. 라운드 중 SPD 변경은 다음 라운드부터. 죽은 유닛은 건너뛴다.**
  - 플레이어 10, 적 슬롯 0·1·2 가 10·15·10 → 큐 `2,0,1,3`. 적 목록을 슬롯 2·0·1 순서로 넣어도 같다(G8).
  - 플레이어 10, 적 8·8, RoundStart 구독이 unit 2 를 99 로 올림 → 1라운드 `0,1,2`, 2라운드 `2,0,1`.
  - 1라운드 플레이어 턴에 unit 1 이 죽음 → 1라운드 큐는 `0,1,2` 그대로이고 unit 1 의 TurnStarted 가 없다. 2라운드 큐 `0,2`.
- **AC-6 턴 단계와 트리거 9종이 규칙 3·4·6 의 순서로 불린다. 행동 불가면 충전 뒤 TurnEnd 로 간다.**
  - BattleStart 콜백이 본 상태(2-2) → 모든 유닛이 `CurrentHp`=최대 HP, `Shield`=0, `Energy`=넣은 초기값(null 이면 null), 라운드 1 이전 이벤트 없음.
  - 플레이어 `Energy` 2, 몬스터 null → 충전 자리는 플레이어 턴에만 불린다(4-2).
  - 1대1, 둘 다 `Energy` 가 있고 아무도 안 죽는 1라운드 → BattleStart, RoundStart, 유닛마다 (TurnStart, 충전, 행동 가능 판정, 행동 선택, 타겟, BeforeAction, 판정, AfterAction, TurnEnd), RoundEnd. 2라운드는 RoundStart 부터이고 BattleStart 는 한 번뿐이다.
  - `CanAct` 가 unit 1 에게 false → TurnStart, 충전, 행동 가능 판정, TurnEnd. ActionChosen 과 BeforeAction 이 없다.
  - 몬스터가 자기 TurnStart 에서 죽고 다른 적이 있음 → 큐에 아직 행동하지 않은 산 유닛이 있으면 UnitDied 다음이 그 유닛의 TurnStart, 없으면 RoundEnd. 어느 쪽도 그 몬스터의 충전과 TurnEnd 가 없다.
  - 반사 피해로 몬스터가 자기 행동 중 죽고 다른 적이 있음 → AfterAction 은 있고 TurnEnd 는 없다.
  - 행위자인 몬스터가 BeforeAction 에서 죽고 다른 적이 있음 → 판정 없이 AfterAction, TurnEnd 없음. 플레이어가 자기 BeforeAction 에서 죽음 → 판정도 AfterAction 도 없이 `Lose`. 다른 적이 남은 채 대상만 BeforeAction 에서 죽음 → 판정 단계의 Damaged 없이 AfterAction, TurnEnd.
- **AC-7 승패: 플레이어 사망 즉시 패배, 적 전멸 즉시 승리, 마지막 킬의 AfterAction 처리, 동시 사망은 패배, 라운드 상한 초과는 패배.**
  - 몬스터 공격으로 플레이어 사망 → UnitDied, BattleEnd 순서로 끝나고 AfterAction·TurnEnd·RoundEnd 가 없다. `Lose`.
  - 플레이어가 마지막 적을 죽임 → UnitDied, AfterAction, BattleEnd. TurnEnd·RoundEnd 가 없다. `Win`.
  - 마지막 적이 RoundStart 피해로 죽음 → TurnStart 없이 `Win`. 같은 시점에 뒤에 등록한 구독은 불리지 않는다(G3).
  - 마지막 킬 판정 중 반사, 또는 그 AfterAction 의 피해로 플레이어도 죽음 → 둘 다 `Lose`.
  - 마지막 적이 TurnStart 에서 죽고, UnitDied 구독 둘이 플레이어를 때리는데 둘째에서 죽음 → `Lose`(G2).
  - 상한 2, 서로 못 죽임 → RoundStart 2번, RoundEnd 2번, `Lose reason=RoundLimit round=2`.
  - 이긴 뒤 BattleEnd 구독이 플레이어에게 치명 피해를 넣음 → 콜백 안에서 읽은 `result` 가 이미 `Win`, 플레이어 HP 그대로, Damaged·UnitDied 가 늘지 않음, BattleEnd 는 한 번, 마지막 이벤트는 BattleEnded(D9, G5).
- **AC-8 수동이면 입력을 기다리고, 자동이면 고르며, 토글과 배속이 규칙 7 대로다. 배속은 로그의 전투 결과를 바꾸지 않는다.**
  - 수동 → 플레이어 턴에 `WaitingForInput`, `phase=ActionSelect`. 입력 없이 `Step()` 을 세 번 더 불러도 이벤트 수가 같다. `SubmitAction` 뒤 `Step()` 은 TurnStart 를 다시 부르지 않고 그 턴을 끝낸다.
  - 대기 중에 자동을 켬 → 다음 `Step()` 이 그 턴의 행동을 고른다. 몬스터 턴 뒤에 끔 → 다음 플레이어 턴에서 멈춘다(G1).
  - 배속 1 로 끝까지, 3 으로 끝까지, 중간에 1→3 → 로그가 모두 같다. 시작 값 배속 2·자동 true 를 주면 `BattleState` 에 그대로 있다(D10).
  - 자동전투를 정하지 않고 만든 전투 → 꺼져 있고 첫 플레이어 턴에 `WaitingForInput`.
  - `SubmitAction` 뒤 `Step()` 전에 자동을 켬 → 그 턴의 ActionChosen 과 판정이 한 번씩이고, 자동 선택 자리(`ChooseAction`)는 그 턴에 불리지 않는다.
- **AC-9 dotnet 빌드·테스트, Unity 컴파일, EditMode 테스트가 통과한다.**
  - `Tools/check.sh`, 유니티 6000.3.16f1 EditMode, PR 의 `Battle .NET Tests` 와 `Unity Tests` → 모두 통과. 유니티와 dotnet 의 결과 XML 에 `Battle` 테스트 클래스가 모두 있고 전투 테스트의 수가 서로 같다(테스트가 발견되지 않은 통과를 막는다). 새 job 은 보호 규칙의 필수 체크가 아니므로 머지 전에 눈으로 확인한다.
- **AC-10 잘못된 입력은 전투를 망가뜨리지 않는다.**

| 나눔 | 입력 | 기대값 |
|---|---|---|
| a (C2) | 적 0마리, 적 6마리, 적 슬롯 중복, 음수 슬롯 | `ArgumentException`, 메시지에 `enemies` 또는 `slotIndex`. 적 1마리와 5마리는 된다 |
| a | Hp·Atk·Spd 가 0 이하, 적의 종류가 Player, 비어 있는(null) 플레이어·적 목록·적 | `ArgumentException`, 메시지에 `hp`·`atk`·`spd`·`unitType`·`player`·`enemies` 중 틀린 필드 이름 |
| a | `speedOptions` 에 없는 시작 배속, 빈 `speedOptions`, `maxRounds`·`maxEnemies` 0 이하, 0~100 을 벗어난 피해 폭 | `ArgumentException`, 메시지에 `speed`·`speedOptions`·`maxRounds`·`maxEnemies`·`temporaryDamageSpreadPercent` 중 틀린 이름 |
| a | 음수 피해 / 다른 전투의 유닛에 피해 / `Step()` 밖의 피해, 콜백이나 규칙 안의 `Step()`, 첫 `Step()` 뒤의 `Subscribe`, 콜백이 예외를 던진 뒤의 `Step()` | `ArgumentOutOfRangeException` / `ArgumentException` / 모두 `InvalidOperationException`. 상태와 이벤트는 그대로다 |
| a | 이미 죽은 대상에게 또 피해, 끝난 뒤의 피해 | HP·이벤트·난수 상태가 그대로이고 UnitDied 가 다시 나지 않는다. 죽은 대상만 있는 판정은 난수를 뽑지 않는다 |
| b (C3) | 대기 중이 아닐 때 행동 입력, 없는 행동 종류, `Step()` 전에 연달아 두 번 입력(연타) | `false`. 연타는 첫 입력만 쓴다. 이벤트가 늘지 않는다 |
| b | 끝난 전투에 행동·자동·배속 입력, `Step()` | 입력은 `false`, `Step()` 은 `Ended`. 상태와 로그가 그대로다 |
| b | 전투 중 `SetSpeed(4)` | `false`, 배속 그대로 |
| c (C4) | CLI: `--seed` 없음, `--seed abc`, 모르는 인자, 없는 파일, 깨진 JSON, a 의 잘못된 값이 든 JSON | 표준 오류에 이유 한 줄(인자·파일·필드 이름 포함), 표준 출력은 비어 있음, 종료 코드 1 |
| c | JSON 이 `{}`, `player` 없음, `enemies: null`, 모르는 키 하나 | 위와 같고 오류에 빠진 키나 모르는 키의 이름 |

- **AC-11 이벤트가 빠짐없이 순서대로 남는다.** 적 2마리의 짧은 판을 정해(행동 불가 턴 하나, 일반 피격, 마지막 킬 포함) 이벤트 전체를 종류·행위자·대상까지 손으로 적은 기대 목록과 비교한다. `seq` 는 1부터 빈 번호 없이 늘고, 로그만으로 각 유닛의 마지막 HP 를 계산하면 `BattleState` 와 같다.
- **AC-12 동반자는 유닛이 아니다.** 동반자 하나를 넣음 → `units` 와 큐에 없다. 발동 주체를 그 동반자로 한 피해 → 이벤트의 `actorId=0`, `sourceRef` 는 Companion 0. 발동 주체를 Equipment 3 으로 주면 그대로 남고, 비우면 `sourceRef` 는 Unit·행위자 번호로 읽힌다(8-4).

일어나지 않는 것: 돈 부족과 옛 저장 데이터는 재화와 세이브가 없어 해당 없다. 앱 종료 복구는 D5.

### 01 규칙과 완료조건 대응

| 규칙 | 덮는 곳 |
|---|---|
| 1-1, 1-2, 1-3 | AC-5(번호·슬롯), AC-10(마릿수·종류) |
| 1-4 | 하지 않음. 펫 스탯 합산은 04·09, 펫 패시브는 06 |
| 1-5 | AC-12. 펫 위치 연출은 화면이라 제외 |
| 1-6 | AC-5, AC-6 |
| 2-1 | AC-2 |
| 2-2 | AC-6. 에너지 초기값은 입력값 그대로이고 값은 02 |
| 2-3, 2-4 | AC-6 |
| 3-1, 3-2, 3-3, 3-4 | AC-5 |
| 3-5, 3-6, 3-7 | AC-6. "N라운드마다" 조건 자체는 06 |
| 3-8 | AC-7 |
| 4-1, 4-3, 4-5, 4-6, 4-8 | AC-6. 상태이상 틱과 지속 감소는 07 |
| 4-2 | AC-6(부르는 시점과 에너지 있는 유닛만). 충전량은 02 |
| 4-4 | AC-8 |
| 4-7 | AC-6(부르는 시점만). 판정은 05, "피격 시"는 G6 |
| 5-1 ~ 5-6 | AC-7 |
| 6 (트리거 9종) | AC-6, AC-7(UnitDied, BattleEnd) |
| 7-1, 7-2, 7-3 | AC-8. 배속 버튼과 재생 시간은 화면이라 제외 |
| 7-4 | AC-8(값을 받는 데까지). 유지는 세이브 |
| 8-1, 8-3 | AC-2, AC-3 |
| 8-2 | AC-11 |
| 8-4, 8-5 | AC-12(소유자와 발동 주체 구분). 스킬·장비 쪽은 06·13 |

## 계획 검토에서 반영하지 않은 것

Codex 검토(gpt-6.3-astra, 1회)의 지적은 아래를 빼고 모두 반영했다.

- 화면(순서 바, 배속 버튼, 승패 화면), 펫 스탯 합산, "N라운드마다", 에너지 수치, 상태이상 틱이 완료조건에 없다는 지적: 이번 범위가 아니다. "넣지 않는 것"과 대응표에 적은 대로 뒤 기획서의 몫이다.
- 배속·자동전투의 전투 간 유지 검증이 없다는 지적: 세이브의 몫이다(D10).

## 구조 판정에서 반영하지 않은 것

- 최소 피해 1 을 데이터로 빼기: 임시 규칙이고 05 의 `minDamage` 가 그 자리다. 05 때 함께 옮긴다.
- 진행 상태 여러 개(`_started`, `_waiting` 등)를 enum 하나로 묶기: 지적대로 지금 닿는 잘못된 조합은 없다. 02 에서 입력 종류가 늘 때 다시 본다.
- `Record` 의 인자를 묶음 타입으로 바꾸기: 부르는 곳이 한 클래스 안의 몇 줄뿐이다.
