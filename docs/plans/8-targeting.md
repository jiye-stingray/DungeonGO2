# 03 타겟팅 (GH-8)

목표: 플레이어가 고른 적(포커스)과 행동의 타겟 타입으로 대상이 정해지고, 누가 왜 대상이 됐는지 로그에 보인다. 타겟을 지정한 입력으로 같은 전투를 다시 돌릴 수 있다.
기획서: 노션 `DungeonGO2 / 기획서` 03 타겟팅 (2026-09-25 판). 저장소가 공개라 원문은 옮기지 않고 `03 규칙 4-3` 처럼 번호로 가리킨다. 앞 단계: [6-energy-action.md](6-energy-action.md)

## 무엇이 달라지나

게임 화면은 바뀌지 않는다. 터미널에서 적을 지정해 때릴 수 있고, 로그에 포커스와 대상이 정해진 이유가 나온다.

```
$ ~/.dotnet/dotnet run --project Tools/BattleCli -- --seed 918273 --battle Assets/Data/Battle/target-battle.json --actions basic@3,basic,skill_execute
...
4 FocusChanged from=1 to=3 reason=PlayerTap
5 ActionChosen actor=0 action=BasicAttack targets=3 energy=2->2 by=Manual
6 TargetsResolved actor=0 type=SingleEnemy rule=Focus requested=3 resolved=3
...
27 UnitDied actor=0 target=3
28 FocusChanged from=3 to=1 reason=Default
...
41 TargetsResolved actor=0 type=LowestHpEnemy requested=2 resolved=2
```

- `<행동>@<unitId>` 는 그 적을 탭한 뒤 행동한다는 뜻이다. 탭한 적은 죽을 때까지 포커스로 남는다. `@` 를 더 붙이면 차례로 탭한다.
- 자동전투는 포커스를 무시하고 가장 앞의 적을 친다. 지금까지의 판은 대상·피해·승패가 그대로이고 로그에 새 줄만 는다.
- 무작위 적, HP 가 가장 낮은 적을 노리는 스킬이 든 판(`Assets/Data/Battle/target-battle.json`)이 하나 더 있다.

## 정한 것

### 빈 곳과 기획서와 달라지는 곳 (팀 결정)

| # | 정한 것 | 이유 |
|---|---|---|
| D1 | 해석 결과는 `ActionChosen` 이 아니라 새 이벤트 `TargetsResolved` 로 판정 직전에 남긴다. 바뀐 것이 없어도 언제나 남긴다. `ActionChosen` 의 `targetIds` 는 1차 대상 그대로다 (4-1, 4-3) | 최종 대상은 BeforeAction 이 끝나야 정해지는데 `ActionChosen` 은 그 앞에 기록된다. 지난 이벤트를 고치지 않는다 |
| D2 | `TargetsResolved` 에 `rule`(Focus / Default)을 더한다. 행동에 적용한 규칙이고 `SingleEnemy` 에만 있다. 포커스로 고르려다 필터나 재지정으로 다른 적이 되어도 Focus 다. 바뀐 이유는 `filter`·`fallback` 이 말한다 | 같은 `SingleEnemy` 라도 포커스인지 기본 타겟인지 데이터 정의의 다섯 칸만으로는 알 수 없다 |
| D3 | `RandomEnemy` 는 타겟 지정 단계에서 뽑은 적이 첫 히트의 대상이다. 판정 직전에 죽어 있을 때만 다시 뽑는다. 둘째 히트부터 히트마다 새로 뽑는다 (3-3) | 4-1 이 1차 대상을 먼저 채우라고 한다. 살아 있는데 또 뽑으면 로그의 1차 대상이 뜻을 잃는다 |
| D4 | `LowestHpEnemy` 는 판정 직전에 다시 계산한다. BeforeAction 에서 HP 가 바뀌면 대상도 바뀐다 (3-4) | 히트마다 재평가하는 타입이고 첫 히트도 히트다 |
| D5 | `fallbackApplied` 는 `SingleEnemy` 가 죽어 다른 적으로 바뀐 때만 참이다. 바꿀 적이 없으면 거짓이고 대상이 빈다. D3·D4 로 바뀐 것은 `requested` 와 `resolved` 의 차이로 보인다 (4-3, 4-4) | 재지정은 단일 대상의 규칙이다 |
| D6 | `filterApplied` 는 필터 때문에 대상이 달라졌을 때만 참이다. 판정 직전에 다시 고른 타입은 마지막 선택만 본다. `RandomEnemy` 는 후보가 줄었으면 같은 적이 뽑혀도 참이다. 필터가 비어 무시되면 거짓이다 (5-2) | 데이터 정의가 "결과를 바꿨는지"이고 남기는 결과는 최종 대상이다. 무작위는 필터가 없을 때의 결과를 난수 없이 알 수 없다 |
| D7 | 포커스 대상이 필터로 빠지면 남은 후보 중 가장 앞의 적을 친다. 포커스 자체는 바뀌지 않는다. 포커스 재설정은 필터를 보지 않는다 | 5-1 의 순서를 지키면서 플레이어가 고른 것을 지우지 않는다. 2-2 의 기본 타겟은 생존만 본다 |
| D8 | 이미 포커스인 적을 탭하면 받아들이지만 아무것도 바뀌지 않고 이벤트도 없다. `focusSetBy` 도 그대로다 | 바뀐 것이 없다. 빈 이벤트가 쌓이지 않는다 |
| D9 | 전투를 시작할 때의 포커스도 `FocusChanged`(이전 값 없음, Default)로 남기고, BattleStart 트리거보다 먼저 정한다. 마지막 적이 죽으면 새 포커스 없음으로 남긴다 (2-2, 2-4) | 로그만으로 언제나 현재 포커스를 알 수 있다. BattleStart 효과가 대상을 물어도 답이 있다 |
| D10 | 행동을 넣은 뒤에는 그 턴의 탭을 받지 않는다. 비용이 모자라 거절된 행동은 넣은 것이 아니다 (2-3) | 행동 선택 단계가 끝났다 |
| D11 | 패시브·펫 효과가 스스로 대상을 고를 때 `SingleEnemy` 는 자동전투가 꺼져 있으면 포커스, 켜져 있으면 기본 타겟이다. 몬스터 소유면 플레이어다 | 3-1 은 행동만 말한다. 06 이 부를 자리라 행동과 같은 기준을 둔다. "행동의 타겟"을 그대로 쓰는 효과(06 규칙 4)는 고르지 않으므로 여기 들지 않는다 |

도발·은신의 도입 시점(미결)은 정하지 않는다. 필터가 끼어들 자리만 연다.

### 구현에서 정한 것

- 03 은 이제 진짜 규칙이라 `IBattleRules.SelectTargets` 를 없애고 전투 본체 쪽에 둔다. 07 이 채울 필터만 `FilterTargets` 로 남긴다.
- 히트마다 대상을 다시 보는 일은 판정하는 쪽(05·06)이 히트 수만큼 `TargetSelection.NextHit()` 을 부르는 것으로 끝난다. 03 규칙이 판정 코드에 흩어지지 않는다.
- 몬스터도 같은 길을 쓴다. 후보가 "살아 있는 상대 진영"이라 지금은 플레이어 하나다(6-1, 6-3). 몬스터의 `RandomEnemy` 도 난수를 하나 쓴다.
- 02 검수에서 남긴 경고 둘을 이번에 고친다. (1) 고르는 도중 예외가 난 전투에서 `SetAutoBattle`·`SetSpeed` 가 `false` 대신 "고르는 중" 예외를 던진다. (2) `check.sh` 의 두 판 플레이어 비교가 JSON 들여쓰기에 기댄다. 둘 다 이번에 고치는 코드와 겹친다.

## 넣지 않는 것

- 화면: 타겟 마커, 탭 받기, 전체 타겟 버튼 연출. 화면은 `State.Focus`, `SetFocus`, `FocusChanged` 를 쓰면 된다.
- 05 피해 판정, 06 효과별 타겟·히트 수·패시브 발동과 "행동의 타겟"을 물려받는 효과, 07 도발·은신, 소환(2-5 의 등장·퇴장은 소환을 만드는 기획서의 완료조건으로 넘긴다. 지금은 "죽지 않으면 그대로"까지만 본다).
- 자동전투가 에너지를 모았다 쓰는 규칙. 자동전투의 스킬 선택은 바꾸지 않는다.

### 임시 규칙

"스킬 타겟"과 "플레이어는 가장 앞의 적" 두 임시 규칙이 없어진다. 스킬 피해, 회복 스킬, 스킬 정의, 보스 행동 패턴, 행동 가능 판정은 02 계획서의 표 그대로다. 새로 생기는 것은 하나다.

| 자리 | 임시 규칙 | 바꿀 기획서 |
|---|---|---|
| 타겟 필터 | 거르지 않는다(후보를 그대로 돌려준다) | 07 |

모든 스킬은 지금도 한 번만 때린다. 다단 히트 규칙은 테스트의 대역이 여러 번 불러 확인한다.

## 구조

```mermaid
flowchart LR
    CLI["Tools/BattleCli<br>행동@타겟 읽기"] -->|SetFocus, SubmitAction| SIM
    subgraph RULES["Assets/Scripts/Battle (DungeonGO2.Battle, 엔진 비참조)"]
        SIM["BattleSimulation<br>포커스, 턴 흐름, 이벤트"] --> SEL["TargetSelection<br>타입별 해석, 재지정, 다음 히트"]
        SEL -->|후보 거르기| IR["IBattleRules<br>CanAct, TryGetPattern, FilterTargets, ResolveAction"]
        SIM --> IR
        TMP["TemporaryBattleRules"] -. 구현 .-> IR
        TMP -->|NextHit| SEL
        SIM --> ST["BattleState.Focus"]
    end
```

| 새로 / 바뀜 | 하는 일 |
|---|---|
| 새 `TargetSelection` | 한 행동(또는 효과)의 대상. `Type`, `NextHit()`. 생성과 확정은 어셈블리 안에서만 한다 |
| `BattleSimulation` | `SetFocus(int unitId)`, `SelectTargets(owner, type, attacker = null, sourceRef = null)`. `SetAutoBattle`·`SetSpeed` 는 끝나거나 멈춘 전투면 먼저 `false` |
| `BattleState` | `Focus`(`FocusState`: `UnitId`, `SetBy`). 밖에서는 읽기만 |
| `IBattleRules` | `SelectTargets` 를 빼고 `FilterTargets(battle, actor, candidates)` 를 더한다. `ResolveAction` 의 마지막 인자가 `TargetSelection` 이다 |
| `BattleEvent` | 새 `TargetsResolvedPayload`(`TargetType`, `Rule?`, `RequestedIds`, `ResolvedIds`, `FallbackApplied`, `FilterApplied`), `FocusChangedPayload`(`FromUnitId?`, `ToUnitId?`, `Reason`) |
| `BattleEnums` | `TargetType` 여섯 값, `EventType` 에 `TargetsResolved`·`FocusChanged`, 새 `FocusSource`(Default, PlayerTap), `TargetRule`(Focus, Default) |
| `SkillDef` | 피해는 적 대상 네 타입, 회복은 `Self`. `Attacker` 는 능동 스킬이 가질 수 없어 거절한다(1-3) |

행동 하나의 흐름
1. 타겟 지정: 생존 상대(슬롯 순) → `FilterTargets` → 타입별 선택 → 1차 대상. `ActionChosen` 의 `targetIds` 가 된다.
2. BeforeAction 트리거. 여기서 행위자가 죽거나 전투가 끝나면 확정하지 않고 `TargetsResolved` 도 없다.
3. 확정: 타입별로 다시 본다(아래 표). `TargetsResolved` 를 남긴다.
4. `ResolveAction`. 대상이 비어도 부른다. 일반 공격 충전은 그대로 일어난다.

| 타입 | 확정할 때 | 첫 `NextHit()` | 그다음 `NextHit()` |
|---|---|---|---|
| SingleEnemy | 죽었으면 기본 타겟으로(필터 적용) | 확정한 대상 | 살아 있으면 같은 대상, 죽었으면 없음 |
| AllEnemies | 죽은 적만 뺀다 | 확정한 대상 | 그중 살아 있는 적 |
| RandomEnemy | 죽었으면 다시 뽑는다 | 확정한 대상 | 새로 뽑는다(필터 적용) |
| LowestHpEnemy | 다시 계산한다 | 확정한 대상 | 다시 계산한다(필터 적용) |
| Self, Attacker | 죽었으면 없음 | 확정한 대상 | 살아 있으면 같은 대상 |

약속
- `NextHit()` 이 주는 목록에는 부른 순간 살아 있는 유닛만 있다. 전투가 끝났으면 빈 목록이고 난수를 쓰지 않는다. 트리거와 규칙 안에서만 부른다(밖이거나 `FilterTargets` 안이면 `InvalidOperationException`). 목록을 받은 뒤에 죽은 유닛은 때리는 쪽이 건너뛴다.
- 뽑을 후보가 없으면 난수를 쓰지 않는다.
- `FilterTargets` 는 고르기만 한다. 그 안에서 전투를 바꾸면(`ApplyDamage`, `ChangeEnergy`, `SetAutoBattle`, `SetSpeed`) `InvalidOperationException` 이다. 결과가 null 이거나 후보에 없는 유닛이 있으면 `ArgumentException`. 순서와 겹침은 무시하고 후보의 슬롯 순을 쓴다. Self 와 Attacker 에는 부르지 않는다.
- `SelectTargets` 는 트리거와 규칙 안에서만 부른다. 바로 확정해 `TargetsResolved`(행위자는 소유자, 발동 주체는 `sourceRef`)를 남긴다. 끝난 전투면 빈 대상을 주고 이벤트가 없다. `Attacker` 에는 `attacker` 가 꼭 있어야 하고 다른 타입에는 주지 않는다. 어긋나거나 다른 전투의 유닛이면 `ArgumentException`.
- `SetFocus` 는 입력을 기다리는 중이고, 행동을 넣기 전이고, 자동전투가 꺼져 있고, 살아 있는 적일 때만 `true`. 나머지는 `false` 이고 아무것도 바뀌지 않는다.
- 포커스 재설정은 `UnitDied` 이벤트 바로 뒤, `UnitDied` 트리거보다 앞이다.

로그 글: 빈 목록과 없는 포커스는 `-`. `fallback=True`, `filter=True` 는 참일 때만 붙인다.

데이터 파일: 새 `target-battle.json`. 플레이어는 수치가 다른 두 판과 같고 스킬이 `skill_arrow`(코스트 1, RandomEnemy, 120), `skill_execute`(2, LowestHpEnemy, 160), `skill_cleave`(3, AllEnemies, 100)다. 적은 슬라임(슬롯 0, Hp 300), 스킬 있는 엘리트 `mon_slime_guard`(슬롯 1, Hp 260, Atk 45, Spd 9, 에너지 3·0·0·1, `skill_guard_wave` 코스트 2 AllEnemies 150), 슬라임(슬롯 2, Hp 200). 저장 형식은 없다.

## 카드

| 카드 | 하는 일 | 선행 | 화면 변화 |
|---|---|---|---|
| C1 타겟 해석 | 타입 여섯, 필터 자리, `TargetSelection`, `TargetsResolved`, 효과용 `SelectTargets`, 02 경고 1 | 없음 | 로그에 `TargetsResolved` |
| C2 포커스 | `FocusState`, `SetFocus`, `FocusChanged`, 재설정, 수동 행동의 대상, `rule` | C1 | 로그에 포커스 |
| C3 타겟을 지정한 입력 | CLI `행동@unitId`, 새 판과 기준 로그, 02 경고 2 | C2 | `--actions` 의 `@` |

카드는 모두 `BattleSimulation.cs` 나 기준 로그에 닿으므로 차례로 한다. 01 계획서의 "모든 카드에 해당하는 것"(`.meta` 를 직접 만들기, C# 9, `record`·`init`·`Assert.Multiple` 금지)이 그대로 적용된다. 기준 로그의 기대값은 규칙만 보고 따로 짠 계산기의 출력을 코디네이터가 준다. 구현 출력으로 만들지 않는다.

01·02 의 테스트 중 바뀌는 것은 아래뿐이다.
- C1: 순서 기록의 `SelectTargets n` 이 `FilterTargets n` 으로, 대역의 `OnSelectTargets` 가 `OnFilterTargets` 로 바뀐다. 이를 쓰는 비용 차감 시점과 변경 금지 테스트도 같이 옮긴다. 재지정이나 재계산이 있으면 한 번 더 불린다.
- C1: 이벤트 목록을 비교하는 곳에 `TargetsResolved` 가 더해진다.
- C1: 대상이 BeforeAction 에서 죽는 테스트 셋은 규칙이 바뀐다(4-3). `TargetDiesAtBeforeAction_ResolvesWithoutDamage` 와 `Cost_IsNotRefundedWhenTargetDies` 는 다음 적이 맞는다(HP 1000 → 900). 이름도 맞춘다. `TargetDiesAtBeforeAction_Charges` 와 비용 테스트에는 적이 하나뿐이라 아무도 맞지 않는 경우를 더한다.
- C1: `ResolveAction` 을 직접 부르던 두 테스트(`DamageToDeadUnit_ChangesNothing`, `DamageAfterEnd_ChangesNothing`)는 유닛이 죽기 전에 `SelectTargets` 로 대상을 얻어 두고, 죽인 뒤의 이벤트를 저장하고, 그 대상을 넘긴다. 피해도 난수 소비도 없다는 확인은 그대로다.
- C2: 이벤트 목록에 `FocusChanged` 가 더해진다. `SampleBattle_MatchesGoldenLog` 는 첫 이벤트가 아니라 첫 `RoundStarted` 를 본다. `BattleStart_SeesFreshUnitsAndNoEvents` 는 `FocusChanged` 하나만 있다고 본다(이름도 맞춘다).
- C2: 자동이 고른 행동을 손으로 넣어 비교하는 두 곳(`check.sh`, `AutoChoices_EnteredByHand_GiveSameBattle`)은 `by=` 와 함께 `rule=` 도 빼고 비교한다. 포커스를 옮기지 않으면 포커스와 기본 타겟이 같은 적이라 나머지는 모두 같다.
- 기준 로그 둘은 새 줄이 더해지고 그만큼 줄 번호가 밀린다. 나머지 글은 같다.

### C1 타겟 해석
- 새로: `Assets/Scripts/Battle/TargetSelection.cs`, `Assets/Tests/EditMode/Battle/BattleTargetingTests.cs`
- 고침: `Assets/Scripts/Battle/` 의 `BattleEnums`, `BattleEvent`, `BattleLogText`, `BattleSkill`, `IBattleRules`, `TemporaryBattleRules`, `BattleSimulation`; `Assets/Tests/EditMode/Battle/` 의 `BattleTestKit` 과 위에 적은 테스트, `Golden/` 둘; `Tools/check.sh`
- 이 카드에서 `SingleEnemy` 는 언제나 기본 타겟이고 `rule` 은 아직 없다.
- 완료조건: AC-3, AC-4, AC-5, AC-6, AC-7, AC-9(스킬 부분), AC-10(중단된 전투). `Tools/check.sh` 통과.

### C2 포커스
- 새로: `Assets/Tests/EditMode/Battle/BattleFocusTests.cs`
- 고침: `BattleEnums`, `BattleEvent`, `BattleLogText`, `BattleState`, `TargetSelection`, `BattleSimulation`, `BattleTestKit`, 위에 적은 테스트, `Golden/` 둘, `Tools/check.sh`(자동·수동 비교 한 줄)
- 완료조건: AC-1, AC-2, AC-8. `Tools/check.sh` 통과.

### C3 타겟을 지정한 입력
- 새로: `Assets/Data/Battle/target-battle.json`, `Golden/seed-918273-target-actions.txt`
- 고침: `Tools/BattleCli/Program.cs`, `Tools/check.sh`, `BattleTestKit.cs`, `BattleGoldenLogTests.cs`, `BattleReplayTests.cs`
- 행동 하나는 `<basic 또는 스킬 id>[@<unitId>]...` 이다. 플레이어 턴마다 적힌 순서대로 `SetFocus` 하고 `SubmitAction` 한다. 받아들일지는 전투가 정하고 CLI 는 규칙을 두지 않는다.
- 완료조건: AC-0, AC-9(CLI 부분), AC-10(플레이어 비교), AC-11. `Tools/check.sh` 통과.

## 검증

숫자는 규칙을 파이썬으로 따로 짜서 얻었다. 따로 적지 않으면 플레이어가 유닛 0, 적은 슬롯 0·1·2 가 유닛 1·2·3 이다.

- **AC-0 CLI 에서 타겟을 지정한 입력으로 같은 전투를 다시 돌리고, 누가 왜 대상이 됐는지 로그로 안다.**
  - `--seed 918273 --battle Assets/Data/Battle/target-battle.json --actions basic@3,basic,skill_execute,skill_arrow@2,basic,basic@1,skill_execute` 두 번 → 두 출력이 같고 기준 로그 `seed-918273-target-actions.txt` 와 글자까지 같다. `Win` 7라운드, 플레이어 HP 520, 이벤트 95개.
  - 그 로그에 다음이 있다. `4 FocusChanged from=1 to=3 reason=PlayerTap`, 3번이 죽은 뒤 `28 FocusChanged from=3 to=1 reason=Default`, `54 ActionChosen … skill_arrow targets=1`(포커스 2 인데 무작위로 1), 플레이어 여섯째 행동 `basic@1` 앞에는 이미 1 이라 `FocusChanged` 가 없음, 마지막에 `94 FocusChanged from=1 to=- reason=Default`.
  - 같은 판을 `--actions` 없이 → `Win` 8라운드, HP 243.
  - 보스 판에 `--actions basic@3,skill_cleave` → `Lose` 8라운드. 보스 판과 예시 판의 02 결과는 그대로다(자동 11라운드 71, 행동 입력 8라운드 182, 예시 자동 9라운드 402).
  - 예시 판·보스 판의 새 기준 로그에서 `FocusChanged`·`TargetsResolved` 줄을 빼고, 두 로그 모두 줄 번호를 지우면 02 의 기준 로그와 글자까지 같다.
  - 같은 판에 `--actions basic@3@2` → `FocusChanged` 가 1 → 3, 3 → 2 순서로 나고 첫 일반 공격의 대상이 2 다.
  - (규칙 테스트) 탭·행동·자동 전환을 섞은 입력을 새 전투에 다시 넣음 → 같은 글.
- **AC-1 포커스의 시작과 재설정. (2-1, 2-2, 2-4)**
  - 적을 슬롯 2, 0, 1 순서로 넣음 → BattleStart 콜백에서 읽은 포커스가 슬롯 0 의 유닛 1, Default. 첫 이벤트가 `FocusChanged`(없음 → 1, Default).
  - 3 을 탭한 뒤 3 을 죽임 → 이벤트가 `Damaged`, `UnitDied`, `FocusChanged`(3 → 1, Default) 순서이고 UnitDied 콜백이 본 포커스가 이미 1. 탭하지 않은 1 이 죽음 → 2. 포커스가 아닌 적이 죽음 → 그대로, 이벤트 없음.
  - UnitDied 콜백이 다음 포커스까지 이어 죽임 → 포커스가 남은 적으로 두 번 옮겨 간다. 마지막 적이 죽음 → 없음(Default), 그 뒤 `BattleEnded`.
  - 플레이어가 죽어 패배 → 포커스는 그대로다.
- **AC-2 탭. (2-3, 2-6)**
  - 입력 대기 중 3 을 탭 → `true`, 포커스 3·PlayerTap, 이벤트 하나, 여전히 대기 중이고 `Step()` 은 `WaitingForInput`. 이어 2 를 탭 → 2. 행동은 일어나지 않는다. 라운드가 바뀌어도 이어진다.
  - 3 을 탭 → 비용이 모자란 스킬 입력은 `false` 이고 대기와 포커스 3 이 그대로 → 2 를 탭 → `true` → 일반 공격의 대상 2.
  - 이미 포커스인 적을 탭 → `true`, 이벤트와 `SetBy` 그대로(1 이 Default 인 채로).
  - 전투 시작 전, 적 턴이 지난 뒤(대기 아님), 콜백 안, 행동을 넣은 뒤, 자동전투 중, 자기 자신(0), 없는 번호(-1, 99), 죽은 적, 끝난 전투, 예외로 멈춘 전투 → 모두 `false`, 포커스와 이벤트 그대로.
- **AC-3 타입별 1차 대상. (3-1 ~ 3-5, 6-1 ~ 6-3)** 적 HP 는 슬롯 순.

| 행위자 | 타입 | 상황 | `targetIds` |
|---|---|---|---|
| 플레이어(자동) | SingleEnemy | 셋 생존 | 1 |
| 플레이어(자동) | SingleEnemy | 1 사망 | 2 |
| 플레이어 | AllEnemies | 2 사망 | 1,3 |
| 플레이어 | LowestHpEnemy | 300, 200, 250 | 2 |
| 플레이어 | LowestHpEnemy | 300, 200, 200 | 2 |
| 플레이어 | LowestHpEnemy | 상한 1000 중 300, 상한 200 중 200 | 2 (비율이 아니라 절대값) |
| 플레이어 | RandomEnemy | 시드 0~2999, 셋 생존 | 1·2·3 이 999·986·1015 번 |
| 플레이어, 보스 | Self | | 자기 자신 |
| 보스 | SingleEnemy, AllEnemies, RandomEnemy, LowestHpEnemy | 다른 적도 생존 | 0. RandomEnemy 만 난수를 하나 쓴다(ResolveAction 앞에서 뽑은 다음 난수로 본다) |

- **AC-4 확정과 재지정. (4-1 ~ 4-4)** BeforeAction 콜백에서 상황을 만든다. 적 셋.
  - 자동 일반 공격의 대상 1 이 죽음 → `requested` 1, `resolved` 2, `fallback` 참, 피해는 2 가 받는다. 아무 일 없음 → 1, 1, 거짓.
  - 적이 1 하나뿐이고 죽음 → `resolved` 없음, `fallback` 거짓, 판정 자리는 불리고 피해 없음, 일반 공격 충전은 일어난다. 코스트 2 스킬이면 에너지가 돌아오지 않는다.
  - AllEnemies 에서 2 가 죽음 → 1,2,3 → 1,3, `fallback` 거짓.
  - RandomEnemy 에서 뽑힌 적이 살아 있음 → 그대로이고 다시 뽑지 않는다(다음 난수가 피해에 쓰인다). 죽음 → 남은 적 중 새로 뽑고 `fallback` 거짓. 유일한 적이 뽑힌 뒤 죽음 → `resolved` 없음, 다시 뽑느라 난수를 쓰지 않음, 코스트 환불 없음, 승리로 끝남.
  - LowestHpEnemy(300, 200, 250)에서 3 의 HP 를 100 으로 만듦 → 2 → 3, `fallback` 거짓.
  - 행위자나 플레이어가 BeforeAction 에서 죽음 → `TargetsResolved` 없음.
- **AC-5 히트마다. (3-2 ~ 3-4, 4-5)** 판정 대역이 임시 판정을 히트 수만큼 부른다. 히트마다 `NextHit()` 한 번, 맞은 대상마다 피해 난수 하나를 쓴다. 피해 폭 0, 공격력 100.

| 타입 | 적 HP | 히트 | 맞는 순서 |
|---|---|---|---|
| SingleEnemy | 150, 1000 | 4 | 1, 1 (남은 두 번은 버림) |
| AllEnemies | 100, 300, 200 | 3 | 1,2,3 / 2,3 / 2 |
| RandomEnemy, 시드 1 | 1000 셋 | 6 | 3, 1, 1, 1, 1, 1 |
| RandomEnemy, 시드 1 | 100 셋 | 6 | 3, 1, 2 (남은 세 번은 대상 없음) |
| LowestHpEnemy | 300, 250, 260 | 4 | 2, 2, 2, 3 |

  - 무작위 두 줄은 뒤이은 난수도 비교한다(차례로 12개, 6개를 쓴 뒤의 값).
  - AllEnemies 의 대상 목록은 처음 정한 그대로다: "1 만" 필터로 고른 1 이 죽음(BeforeAction 이나 첫 히트에서) → 남은 대상 없음, 2·3 으로 넓어지지 않는다.
  - 대상을 확정한 뒤 `NextHit()` 전에 그 유닛들이 죽음 → 빈 목록.
  - AllEnemies 의 1 이 맞아 죽을 때 `UnitDied` 콜백이 2 를 죽임 → 같은 히트에서 2 는 맞지 않고 피해 난수도 쓰지 않으며 3 이 맞는다.
  - `NextHit()` 사이에 전투가 끝남(반사로 플레이어 사망) → 빈 목록. `Step()` 밖이나 필터 안에서 부름 → `InvalidOperationException` 이고 다음 결과가 그대로다(난수를 쓰지 않음).
- **AC-6 필터. (5-1, 5-2)**
  - 후보로 넘어오는 것이 생존 상대뿐이고 슬롯 순이다. 1 이 죽은 뒤에는 2,3.
  - "3 만" 필터 → SingleEnemy 1 → 3, AllEnemies → 3, LowestHpEnemy(300, 200, 250) → 3, RandomEnemy → 3. 모두 `filter` 참. 결과가 필터 없이도 같은 경우(SingleEnemy 에 "1,3 만") → 거짓. RandomEnemy 는 후보가 줄면 참.
  - 필터가 거꾸로 된 순서나 겹친 유닛을 줌 → 슬롯 순, 한 번씩.
  - "3 만" 필터로 3 을 골랐는데 BeforeAction 에서 3 이 죽음 → 필터가 비어 무시되고 1, `fallback` 참, `filter` 거짓. "1,3 만" 필터에서 1 을 골랐는데 죽음 → 3, `fallback` 참, `filter` 참.
  - 빈 결과 → 필터를 무시하고 원래 후보, `filter` 거짓.
  - 재지정과 히트마다의 재평가에도 필터가 걸린다: "2 를 뺌" 필터에서 대상 1 이 죽음 → 3.
  - 필터 안에서 `ApplyDamage`, `ChangeEnergy`, `SetAutoBattle`, `SetSpeed` → `InvalidOperationException`, 상태와 이벤트 그대로. null 이나 후보에 없는 유닛 → `ArgumentException`. Self·Attacker 에는 불리지 않는다.
- **AC-7 효과가 대상을 물을 때. (1-1, 1-3, 3-5, 3-6)** 트리거 안에서 `SelectTargets`.
  - 보스의 행동 중 플레이어 소유로 `Attacker`, 공격자 보스 → 보스. 몬스터 소유, 공격자 플레이어 → 플레이어. 공격자가 이미 죽음 → 빈 대상, `requested` 없음.
  - 플레이어 소유, 발동 주체 Companion 0, `Self` → 대상 0, 이벤트의 `sourceRef` 는 Companion 0.
  - 자동전투 중 `SingleEnemy` → 기본 타겟. 끝난 전투(BattleEnd 콜백) → 빈 대상, 이벤트 없음.
  - `Attacker` 인데 공격자 없음, 다른 타입인데 공격자 있음, 없는 타입, 다른 전투의 유닛 → `ArgumentException`. `Step()` 밖과 필터 안 → `InvalidOperationException`. 상태와 이벤트 그대로.
- **AC-8 포커스와 행동. (2-3, 3-1, 4-3, 5-1)**
  - 3 을 탭하고 일반 공격, 단일 스킬 → 대상 3, `rule` Focus. 행동을 넣은 직후 자동전투를 켬 → 그 행동은 Manual, `rule` Focus, 대상 3 이고 다음 플레이어 턴부터 Default. 전체·HP 최저·무작위 스킬 → 포커스와 상관없이 AC-3 대로이고 `rule` 없음, 포커스도 그대로.
  - 3 을 탭한 채 자동전투를 켬 → 1 을 치고 `rule` Default, 포커스는 3 그대로. 다시 끔 → 3 을 친다.
  - 포커스 3 이 BeforeAction 에서 죽음 → `requested` 3, `resolved` 1, `fallback` 참, `rule` Focus.
  - "3 을 뺌" 필터에서 3 을 탭하고 공격 → 1, `filter` 참, `rule` Focus, 포커스는 3 그대로.
  - 몬스터의 단일 공격 → `rule` Default.
  - 효과의 `SingleEnemy`: 수동이면 포커스 3, 자동이면 1. 몬스터 소유면 0.
- **AC-9 잘못된 값은 이름을 대고 거절한다.**
  - 능동 스킬에 `Attacker`(피해, 회복 모두), 피해에 `Self`, 회복에 적 대상 타입 → `ArgumentException`, 메시지에 `targetType`. CLI 의 JSON 으로도 종료 코드 1, 표준 출력 없음, 표준 오류 한 줄.
  - `--actions` 의 `basic@`, `basic@x`, `basic@-1`, `basic@+1`, `basic@0`(자기 자신), `basic@9`(없음), `basic@3@9`, `basic@3@`, 앞에서 죽은 적, `@1`(행동 없음) → 위와 같고 오류에 `--actions` 와 몇 번째 행동인지. 스킬 id 에 `@` 가 있음 → `--actions cannot name the skill`.
- **AC-10 02 에서 남은 경고.**
  - `TryGetPattern` 이나 `FilterTargets` 에서 예외가 난 전투 → `SetAutoBattle`, `SetSpeed` 가 `false` 이고 값 그대로. 효과의 `SelectTargets` 가 부른 필터에서 난 예외(잘못된 필터 결과 포함)는 콜백이 삼켜도 전투가 멈춘다. 인자가 틀려 거절된 `SelectTargets` 는 `ApplyDamage` 처럼 아무것도 바꾸지 않으므로 콜백이 삼키면 전투가 이어진다(AC-7). 고르는 중에 부르면 여전히 `InvalidOperationException`.
  - 두 판의 플레이어 비교: 한쪽 JSON 의 들여쓰기나 `player` 의 자리만 바꿈 → 통과. 플레이어 값이 하나 다름 → 실패. 비교할 것을 찾지 못함 → 실패.
- **AC-11 빌드와 테스트.** `Tools/check.sh`, PR 의 `Battle .NET Tests` 와 `Unity Tests` 통과. .NET 과 유니티의 전투 테스트 이름과 결과가 같다(코디네이터가 머지 전에 trx 와 유니티 결과 XML 을 비교해 남긴다). 규칙 어셈블리의 엔진 비참조 검사가 새 파일까지 본다.

일어나지 않는 것: 돈 부족과 옛 저장 데이터는 재화와 세이브가 없어 해당 없다. 연타(같은 턴의 연속 탭과 연속 행동)는 AC-2 가 본다. 앱 백그라운드는 규칙이 시간을 읽지 않아 같은 대기다.

### 03 규칙과 완료조건 대응

| 규칙 | 덮는 곳 |
|---|---|
| 1-1 ~ 1-3 | AC-3, AC-7, AC-9 |
| 2-1, 2-2, 2-4 | AC-1 |
| 2-3, 2-6 | AC-2, AC-0 |
| 2-5 | 유닛이 늘거나 사라지는 기능이 없다. "죽지 않으면 그대로"는 AC-1 |
| 3-1 | AC-3, AC-8 |
| 3-2 ~ 3-4 | AC-3, AC-5 |
| 3-5, 3-6 | AC-3, AC-7. 피격 트리거를 일으키는 것은 05·06 |
| 4-1 ~ 4-4 | AC-4, AC-8 |
| 4-5 | AC-5. 히트 수를 정하는 것은 06 |
| 5-1 ~ 5-3 | AC-6, AC-8. 필터의 내용은 07 |
| 6-1 ~ 6-3 | AC-3 |

## 계획 검토에서 반영하지 않은 것

Codex 검토(gpt-6.3-astra, 1회)의 지적은 아래를 빼고 모두 반영했다.

- 화면(마커, 탭, 전체 타겟 표시와 연출, 연출 재생 중의 탭 무시)에 완료조건이 없다는 지적: 전투 화면이 아직 없다. 규칙은 `Step()` 하나가 끝나 입력을 기다릴 때만 탭을 받는다. 연출이 도는 동안 `SetFocus` 를 부르지 않는 것은 화면의 몫이라 화면을 만들 때의 완료조건이다.
- `ActionChosen` 과 함께 기록하라는 데이터 정의와 다르다는 지적, 무작위 대상의 `filterApplied` 가 실제 결과와 다를 수 있다는 지적: D1 과 D6 으로 정한 차이다. 보고에 적어 기획서를 고치게 한다.
- 자동전투를 켠 직후 들어온 수동 행동을 거절하라는 지적: 02 의 입력 규칙이고 이번에 바꾸지 않는다. 지금은 받아서 Manual 로 처리하고, 그러면 대상도 포커스를 따른다.
- 소환·퇴장 때의 포커스 유지, 행동의 타겟을 물려받는 효과: 그 기능을 만드는 기획서(06)의 완료조건이다.

## 종합 검수에서 이슈로 남긴 것 (GH-10)

- 필터나 패턴이 유닛의 `Stats` 를 직접 바꾸거나 `Roll` 로 난수를 쓸 수 있다: `Stats` 의 쓰기 가능은 01 부터이고 04 가 스탯을 다시 만든다. 난수는 12 의 보스 패턴이 쓸 수 있어 지금 막지 않는다. 어느 쪽도 같은 시드와 입력의 결과를 바꾸지 않는다.

## 구조 판정에서 반영하지 않은 것

- 예시 판의 값이 JSON 과 `BattleTestKit` 에 각각 있다: 02 와 같은 이유다. 유니티에는 JSON 을 읽는 코드가 없어 기준 로그로 맞춰 본다. 로그에 드러나지 않는 값(이 판에서 쓰지 않는 `skill_cleave` 의 계수, `battleId`)의 차이는 잡지 못한다. 데이터를 ScriptableObject 로 옮길 때 한 곳으로 모은다.
- 입력 대기 상태 필드 셋을 상태 하나로 합치기: 01·02 의 구조다. 입력을 받을 수 있는지 보는 조건만 한 곳(`AcceptsInput`)으로 모았다.
- `FilterTargets` 의 진짜 구현이 아직 없다: 03 규칙 5-3 이 자리만 정의하라고 한다.
