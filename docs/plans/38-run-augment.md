# GH-38 10 런 내 증강: 카드 뽑기·레벨업·진화·칸 교체와 시험 런

## 목표

기획서 10 의 규칙과 데이터를 유니티 없이 도는 순수 C# 으로 만든다. 전투 5판을 잇는 시험 런을 터미널과 AI 플레이어(BattleLab)로 돌려, 카드마다 고른 비율과 골랐을 때의 승률, 몇 번째 판에서 지는지를 뽑는다. 카드 화면과 교체 화면은 이번 범위가 아니다.

## 범위

- 새 어셈블리 `DungeonGO2.Run`(`Assets/Scripts/Run`, 엔진 비참조). `DungeonGO2.Battle` 과 `DungeonGO2.Battle.Data` 를 참조한다.
- 새 데이터 `Assets/Data/Run/`: 카드 14장과 공통 설정(`augments.json`), 진화 스킬과 새 스킬(`run-skills.json`), 시험 런(`trial-run.json`)과 그 전투 5판(`trial-1-battle.json` ~ `trial-5-battle.json`).
- 새 테스트 `Assets/Tests/EditMode/Run/`. 같은 파일을 .NET 테스트 `Tools/RunTests` 가 컴파일한다. `Tools/BattleLab.sln` 에 넣어 `Tools/battlelab-check.sh` 가 함께 돌린다.
- `Tools/BattleLab` 에 런 방식(`--run`)을 더한다.
- 다른 워커의 파일(`Assets/Scripts/Battle`, `Assets/Scripts/BattleData`, `Assets/Data/Battle`, `Assets/Tests/EditMode/Battle`, `Tools/BattleCli`)은 읽기만 한다. 함께 고치는 파일은 테스트 asmdef 의 references 한 줄과 `docs/decisions.md` 의 내 절뿐이다.
- 밸런스(캐릭터·스킬·카드 수치)는 바꾸지 않는다. 시험 런의 적 구성만 정한다.

## 앞 일감에 기대는 것

| 것 | 누가 | 그전까지 |
|---|---|---|
| 조건부 피해(규칙 8-3, 8-4)와 맹독 사냥꾼 | 캐릭터·펫 워커(#36) | 맹독 사냥꾼 카드와 그 진화 스킬을 데이터에 넣지 않는다. 카드 13장으로 돈다 |
| 스킬 레벨을 전투에 넣는 길(`SkillSetup` 의 레벨)과 효과별 레벨 수치 | 캐릭터·펫 워커(#36) | 런은 레벨을 세고 진화까지 하지만, 레벨 2 는 전투 수치를 바꾸지 못한다 |
| 플레이어 유닛 조립(08 CharacterDef) | 캐릭터·펫 워커(#37) | 시험 런 전투 파일의 `player` 를 시작 플레이어로 쓴다. 다섯 판의 `player` 가 같은지 테스트가 본다 |

## 구조

| 파일 | 맡는 일 |
|---|---|
| `AugmentDef.cs` | 카드 정의(`AugmentKind`, `AugmentGrade`, `AugmentTag`), 공통 설정 `AugmentConfig`, 카드 묶음 `AugmentCatalog`(확인 포함) |
| `AugmentReader.cs` | `augments.json`, `trial-run.json` 읽기. 스킬은 밖에서 받은 `SkillDef` 표로 찾는다 |
| `AugmentDraw.cs` | 카드 뽑기(규칙 4) |
| `RunSession.cs` | 런 하나의 창구: 지금 낼 수 있는 선택 → 선택을 넣는다 → 다음 상태. 판 준비·결과, 3택, 교체, 건너뛰기, 끝 |
| `OwnedAugments.cs` | 얻은 카드, 레벨, 칸, 얻은 순서. 플레이어 `UnitSetup` 에 런 스킬과 보정을 입힌다 |
| `RunSeeds.cs` | 런 시드에서 전투 시드, 3택 난수, AI 의 난수를 따로 만든다(규칙 4-8) |
| `RunData.cs` | 파일 이름 → 바이트 함수를 받아 전투 설정·스킬·카드·시험 런을 한 번에 읽는다. 테스트, BattleLab, 나중의 화면이 같은 것을 쓴다 |

### 창구

```
var run = new RunSession(data, runSeed);
while (!run.IsOver)
{
    switch (run.Phase)
    {
        case RunPhase.Battle:   var setup = run.PrepareBattle(); /* 전투를 돌린다 */ run.FinishBattle(result, hpLeft); break;
        case RunPhase.Offer:    // run.Offer 의 세 장, run.Choices() 는 Pick(0..2), Skip
        case RunPhase.Replace:  // run.Choices() 는 ReplaceSlot(칸), Cancel
            run.Submit(choice); break;
    }
}
```

- `PrepareBattle` 은 판 파일을 그 판의 전투 시드로 읽고, 시작 플레이어에 런 스킬과 보정을 입힌 `BattleSetup` 을 준다. 런은 HP 를 이어 세고(`State.Hp`), 그 HP 로 전투를 시작하는 것은 #36 의 시작 HP 창구가 머지된 뒤다. 그 전에는 전투가 가득 찬 HP 로 시작한다.
- 능동 스킬은 칸 번호 순서로, 패시브는 얻은 순서로 `Run` 출처에 넣는다. 전투는 같은 출처 안에서 넣은 순서대로 칸을 주므로(런 칸은 빈틈 없이 앞부터 찬다) 런이 정한 칸과 전투의 칸이 같다. 테스트가 이것을 본다.
- 스탯 카드는 고를 때마다 `StatModifier`(출처 `Run`, 번호는 그 카드의 얻은 순서)를 하나씩 더 쌓는다.
- 상태는 `RunState`(런 시드, 판 번호, 얻은 카드, 지금 3택, 교체 대기, 고른 기록)로 꺼내고 다시 넣을 수 있다. 떠 있는 3택은 저장된 것을 그대로 쓴다(규칙 4-9).

### 시드(규칙 4-8)

런 시드 하나에서 SplitMix64 로 섞어 세 줄기를 만든다: 전투 시드(판 번호), 3택 난수(3택 번호), AI 의 난수. 3택은 (런 시드, 3택 번호, 지금 가진 카드)로만 정해지고 전투가 난수를 몇 번 썼는지와 무관하다.

## 규칙 대응

| 규칙 | 구현 | 테스트 |
|---|---|---|
| 1-1 | 이길 때마다 3택, 마지막 판을 이기면 런 승리로 끝 | `Offer_AfterEveryWinButTheLast` |
| 1-2 | 이긴 판에 엘리트·보스가 있으면 희귀 보장 | 4-5 와 함께 |
| 1-3 | 고른 것은 다음 판의 `PrepareBattle` 에 들어간다 | `Pick_AppliesFromNextBattle` |
| 2 | 종류 셋: 능동(칸), 패시브(제한 없음), 스탯(쌓임) | 종류마다 |
| 3 | 등급 가중치는 설정, 등급은 레벨과 무관 | 뽑기 분포 |
| 4-1 | 진화한 카드와 캐릭터·무기가 가진 스킬 카드 빼기 | `Candidates_*` |
| 4-2, 4-3 | 등급 가중 → 등급 안 균등, 후보 없는 등급은 빼고, 한 3택에 중복 없음 | 분포 테스트(큰 표본, 허용 폭) |
| 4-4 | 런 칸이 비어 있으면 첫 장은 능동 후보에서 | `Draw_EmptySlot_FirstIsActive` |
| 4-5 | 엘리트·보스 판 뒤 세 장이 모두 일반이면 마지막 장을 희귀 이상에서 다시 | `Draw_Guarantee_*` |
| 4-6 | 마지막에 자리를 섞는다 | 자리 분포 |
| 4-7 | 카드 묶음은 스탯 카드가 3장 이상이어야 한다 | 읽기 거절 |
| 4-8 | 같은 런 시드·같은 선택이면 같은 카드, 전투 난수와 무관 | `Seeds_*` |
| 4-9 | 3택을 상태에 저장하고 되살린다 | `State_RoundTrip` |
| 5-1 ~ 5-6 | 레벨 1 → 2 → 진화(다른 SkillDef), 칸·순서 유지, 진화 뒤 안 나옴 | `Level_*`, `Evolve_*` |
| 6-1 ~ 6-5 | 가장 작은 빈 런 칸, 없으면 교체(잠긴 칸 못 고름), 버리면 레벨까지 사라짐, 취소하면 같은 3택, 레벨업은 칸을 안 씀 | `Slot_*`, `Replace_*` |
| 7-1 | 건너뛰기 | `Skip_*` |
| 9-1, 9-2 | 런이 끝나면 고른 기록을 주고, 새 런은 런 카드 없이 시작 | `End_*` |

런 칸 수는 `SkillSlots.Count - 잠긴 능동 스킬 수`(08 규칙 2 의 표와 같다).

## 카드 데이터

기획서 표를 그대로 옮긴다. 레벨 1 은 지금 스킬 데이터의 값이다. 진화 스킬은 원래 스킬의 효과 뒤에 기획서의 "진화하면 더해지는 것"을 붙이고, 코스트와 대상 타입을 그대로 둔다. 진화 스킬 id 는 `<원래 id>_evolved`.

| 카드 | 진화에서 더하는 효과 |
|---|---|
| 회복 | `Shield maxHpPercent 10` (Self) |
| 독침 | 독 스택 2 → 3 |
| 방패 치기 | `Shield maxHpPercent 10` (효과 대상 Self) |
| 함성 | `EnergyMod +1` (Self) |
| 전체 베기 | `ApplyStatus status_atk_down` (적 전체) |
| 반격 | `Shield maxHpPercent 3` (효과 대상 Self) |
| 독 묻히기 | 독 스택 1 → 2 |
| 버티기 | `ApplyStatus status_atk_mod` (2턴) |
| 처치 에너지 | `Heal maxHpPercent 5` (Self) |
| 맹독 사냥꾼 | #36 머지 뒤 |
| 스탯 4장 | 진화 없음. Atk +10%, Hp +10%, Def +15%, CritRate +5%p |

## 시험 런

`trial-run.json` 은 판 파일 다섯의 이름만 적는다. 판 파일은 지금 전투 JSON 형식 그대로라 `BattleCli --battle` 로 한 판씩도 돈다. 시작 플레이어는 기사(강타, 캐릭터)와 무기 스킬 하나(화염구)로, 런 칸은 2칸이다. 1~2판은 슬라임, 3판은 엘리트, 4판은 슬라임 무리, 5판은 보스. 적 구성은 시험 런 전체 승률이 0%·100% 에 붙지 않게 정한다.

## BattleLab 런 방식

```
~/.dotnet/dotnet run --project Tools/BattleLab -c Release -- --run Assets/Data/Run/trial-run.json --games 5000 --picker random,grade,tag
```

- 고르는 방법 셋: `random`(세 장 중 무작위), `grade`(등급이 가장 높은 것, 같으면 무작위), `tag`(가진 카드와 겹치는 태그 수가 가장 많은 것, 같으면 등급, 같으면 무작위). 건너뛰지 않는다. 교체가 뜨면 셋 모두 같은 규칙(레벨이 가장 낮은 런 칸, 같으면 앞 칸)으로 바꾼다. 난수는 런 시드에서 따로 만든 줄기다.
- 전투는 기본이 지금 자동전투(`auto`)다. `--play auto,runfirst,rotate` 로 비교용 방식을 더한다. 비교용 방식은 BattleLab 안에서 플레이어 행동을 직접 고르고, 전투 규칙 파일은 고치지 않는다.
  - `runfirst`: 자동전투와 같고 같은 코스트끼리만 런 스킬을 먼저 쓴다.
  - `rotate`: 회복 먼저는 같고, 모으는 목표를 "이 판에서 가장 덜 쓴 능동 스킬"로 잡아 돌아가며 쓴다. 코디네이터가 낸 안("쓰고도 다음 턴에 가장 비싼 스킬을 쓸 에너지가 모이면 싼 스킬도 먼저")은 기사가 턴마다 얻는 에너지가 0 이라 한 번도 참이 되지 않아 바꿨다(코디네이터 승인).
  - 방법은 첫 방법과, 방식은 같은 방법의 첫 방식과 같은 시드로 견준다.
- 출력
  - 방법마다: 런 수, 런 승률과 95% 윌슨 구간, 판마다 진 수(1~5판), 오류 수. 첫 방법과 같은 시드끼리의 짝 비교(기존 `Comparison`).
  - 카드마다: 나온 3택 수, 고른 비율, 골랐을 때의 승률(날것), 그리고 쏠림을 줄인 값: **그 카드가 처음 나온 3택에서 고른 런과 고르지 않은 런의 승률 차**와 95% 구간.
- 쏠림: 오래 산 런일수록 3택을 많이 보고 카드를 많이 고르므로, "고른 런의 승률"은 오래 산 것 자체의 덕을 본다. 처음 나온 3택에서 나누면 두 묶음 모두 그 3택까지 살아남은 런이라 생존 쏠림이 없다. `random` 에서는 고르는 것이 무작위라 이 차가 "그 카드를 고른 효과"의 추정이 된다. `grade`·`tag` 는 고르는 것이 함께 나온 카드에 달려 있어 효과로 읽을 수 없고, 표에 그 한계를 적는다.
- `--format table|csv|json|trace`. `trace` 는 런마다 판 결과, 3택, 고른 것, 교체를 한 줄씩 쓴다(터미널로 한 런을 따라가는 용도).
- 병렬로 돌려도 런 결과를 시드 순서 자리에 넣고 그 순서로만 모아 글자까지 같다.

## 완료조건

| 번호 | 조건 |
|---|---|
| AC-1 | `DungeonGO2.Run` 이 엔진을 참조하지 않고, 규칙 1, 4(1~9), 5, 6, 7-1, 9 를 구현한다. 규칙 번호마다 테스트가 있다. 5-2 는 런이 레벨을 세는 것까지이고, 레벨 2 수치가 전투에 들어가는 것은 #36 머지 뒤다 |
| AC-2 | 창구가 "지금 낼 수 있는 선택 → 선택 → 다음 상태"다. 같은 런 시드와 선택이면 같은 결과다 |
| AC-3 | 런 시드와 전투 시드가 나뉘어, 전투의 난수 사용이 3택을 바꾸지 않는다 |
| AC-4 | 카드 데이터(맹독 사냥꾼은 #36 머지 뒤 14장)와 진화 스킬 데이터가 새 파일에 있고, 모든 카드가 읽히며 진화 스킬이 코스트·대상 타입을 지킨다 |
| AC-5 | 시험 런이 판 순서 파일(`trial-run.json`)의 판을 잇는다. HP 는 이어 가고 이기면 최대 HP 의 5% 를 회복하며, 최대 HP 카드는 늘어난 만큼 지금 HP 도 올린다(11 규칙 3, 지예 님 결정 2027-01-01). 전투에 시작 HP 를 넣는 것은 #36 의 창구가 머지된 뒤다 |
| AC-6 | BattleLab `--run` 이 고른 비율, 골랐을 때의 승률(쏠림을 줄인 값과 한계 포함), 지는 판, 고르는 방법 셋의 같은 시드 비교를 낸다. 스레드 수가 달라도 글자까지 같다 |
| AC-7 | 시험 런 승률이 고르는 방법 셋 모두 20~80% 안이다. 캐릭터·스킬·카드 수치를 바꾸지 않았고 적 구성만 정했다 |
| AC-8 | `Tools/check.sh`, `Tools/battlelab-check.sh`, 유니티 EditMode 가 통과한다 |
| AC-9 | 첫 결과표와 눈에 띄게 세거나 약한 카드 목록을 남긴다. 세다·약하다는 random 의 "처음 나온 3택 효과" 95% 구간이 0 을 넘지 않는 것으로 가르고, 지금 자동전투에서 사용 0회인 카드는 판정하지 않는다. 밸런스는 제안만 하고 제안 값은 임시 파일로만 돌린다 |

## 확인 방법

- `Tools/battlelab-check.sh`(RunTests 포함), `Tools/check.sh`.
- 유니티 EditMode 전체(다른 유니티가 꺼져 있을 때).
- `--threads 1` 과 `--threads 8` 의 출력 비교.

## 계획 검토(Codex) 반영

검토 판정은 NEEDS-REVISION 이었다(`~/.claude/feature-orchestration/dungeon-run-augment/eval/`). 반영한 것:

| 지적 | 반영 |
|---|---|
| 처음 나온 3택 비교를 3택 번호로 나눠야 한다 | 번호별 차를 무게(두 묶음 크기의 조화 평균 꼴)로 합치고, 한쪽이 빈 번호는 뺀다. 남는 번호가 없으면 `-` |
| 자동전투가 코스트 1·같은 코스트 런 스킬을 쓰지 않는다 | 카드표에 uses/run 을 두고 0 회 카드는 판정하지 않는다. 규칙 쪽 판단은 코디네이터에게 넘겼고, 비교용 방식(`runfirst`, `rotate`)을 BattleLab 안에 더했다 |
| BattleLab 런 방식의 테스트와 검사가 없다 | `RunLabTests` 와 `battlelab-check.sh` 의 런 검사(스레드 1·8 글자 비교, 시험 판 파일을 BattleCli 로 읽기) |
| 규칙 9-1 의 포기 | `RunSession.Abandon` 과 테스트 |
| 결과를 두 번 넣기, 끝난 런 복원, 태그가 뽑기를 바꾸지 않음, 교체로 버린 카드를 다시 얻기 | 테스트를 더했다 |
| AC-7·AC-9 를 숫자로 | 위 표에 적었다 |
