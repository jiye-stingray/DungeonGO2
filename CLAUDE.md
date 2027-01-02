# DungeonGO2 프로젝트 규칙

## 프로젝트 개요
- 카피바라 GO 스타일의 로그라이트 턴제 전투 모바일 게임. Unity 6 (6000.3.x), 2D URP.
- 저장소 루트가 유니티 프로젝트 루트다. 유니티 쪽은 `Assets/`, `Packages/`, `ProjectSettings/`만 추적한다. 유니티가 읽지 않는 것으로 `Tools/`(터미널 실행기, dotnet 검사)와 `docs/`(계획서, 팀 결정, 기록)를 함께 추적한다.
- 시스템 기획서는 노션 `DungeonGO2 / 기획서` 데이터베이스에 시스템당 1페이지로 있다. 코드는 기획서의 번호(01 전투 코어 ~ 07 상태이상)와 데이터 구조 이름(BattleUnit, SkillDef, StatusDef 등)을 따른다.
- 개발 원칙: 프로토타입 우선, 점진 확장. 각 기획 페이지의 "프로토타입 범위" 절이 1차 구현 범위다.

## 커밋 메시지 규칙 (gitmoji)
- 형식: `<이모지> <제목>`. 이모지는 `:sparkles:` 같은 코드가 아니라 **실제 이모지 문자**를 쓴다.
- 제목은 한국어, 50자 이내, 명령형으로 끝맺음 없이 쓴다. 예: `✨ 전투 턴 순서 큐 구현`
- 본문이 필요하면 빈 줄 하나 뒤에 "왜"를 쓴다. "무엇"은 diff가 말해준다.
- 한 커밋에는 한 종류의 변경만 담는다. 기능과 리팩터를 섞지 않는다.

| 이모지 | 용도 | 예 |
|---|---|---|
| 🎉 | 프로젝트 시작, 초기 설정 | 🎉 유니티 프로젝트 초기 커밋 및 CI 구성 |
| ✨ | 새 기능 | ✨ 에너지 충전·소모 규칙 구현 |
| 🐛 | 버그 수정 | 🐛 다단 히트 중 사망 시 남은 히트 처리 수정 |
| ♻️ | 리팩터 (동작 변화 없음) | ♻️ 데미지 파이프라인 단계별 함수로 분리 |
| ⚡️ | 성능 개선 | ⚡️ 스탯 재계산 캐시 추가 |
| ✅ | 테스트 추가·수정 | ✅ 방어 계수식 경계값 테스트 추가 |
| 📝 | 문서 (md, 주석) | 📝 CLAUDE.md 커밋 규칙 추가 |
| 🎨 | 코드 구조·포맷 정리 | 🎨 네임스페이스 정리 |
| 💄 | UI·연출 | 💄 데미지 숫자 팝업 색상 적용 |
| 🍱 | 에셋 추가·교체 (스프라이트, 사운드, 프리팹) | 🍱 슬라임 스프라이트 추가 |
| 🔧 | 설정 파일 (ProjectSettings, manifest, gitignore) | 🔧 URP 렌더러 설정 변경 |
| 👷 | CI 워크플로 | 👷 PR 테스트 워크플로 추가 |
| 🚚 | 파일 이동·이름 변경 | 🚚 유니티 프로젝트를 저장소 루트로 이동 |
| 🔥 | 코드·파일 삭제 | 🔥 사용하지 않는 activation 워크플로 삭제 |
| ⬆️ | 패키지·의존성 업그레이드 | ⬆️ Input System 1.19 → 1.20 |
| 🏗️ | 아키텍처 변경 | 🏗️ 전투 시뮬레이션과 연출 레이어 분리 |
| 🔖 | 버전 태그·릴리즈 | 🔖 v0.1.0 |
| 🚀 | 배포 관련 | 🚀 Android 빌드 워크플로 추가 |
| 🚧 | 진행 중 (WIP, 머지 전 정리 대상) | 🚧 스킬 슬롯 UI 작업 중 |
| ⏪ | 되돌리기 | ⏪ 편차 5% 적용 되돌림 |

- 위 표에 없는 상황은 https://gitmoji.dev 목록에서 고른다. 표는 자주 쓰는 것만 추린 것이다.

## 브랜치 규칙
- 오래 사는 브랜치는 `main`과 `dev` 둘이다.
  - `dev`: 통합 브랜치. 기본 브랜치이며 모든 작업 브랜치의 PR 대상이다.
  - `main`: 배포 가능 상태만 둔다. `dev`에서 PR로만 합친다. 직접 푸시는 보호 규칙으로 막혀 있다.
- 흐름: `작업 브랜치 → (PR) → dev → (PR) → main`.
- 작업 브랜치 이름: `<종류>/<짧은-설명>`. 설명은 영어 소문자 kebab-case, 3~5단어.
  - 종류: `feat`(기능) / `fix`(버그) / `refactor` / `test` / `ci` / `chore`(설정·정리) / `docs` / `asset`
  - 예: `feat/battle-turn-queue`, `fix/dot-tick-death-order`, `ci/pr-test-workflow`, `chore/init-project-and-ci`
  - 이슈가 있으면 번호를 앞에 붙인다: `feat/12-energy-system`
- PR 제목은 커밋 규칙과 같은 gitmoji 형식으로 쓴다. 본문에는 기획서 페이지 번호와 확인 방법을 적는다.
- 머지 조건: "Unity Tests" 체크가 초록이어야 합칠 수 있다(`main`·`dev` 보호 규칙). 리뷰 승인은 요구하지 않는다.
- 작업 브랜치 → `dev`는 **Squash merge**를 기본으로 한다. 합쳐지는 커밋 하나의 제목이 gitmoji 규칙을 따르면 된다. `dev` → `main`은 커밋 이력을 보존하는 Merge commit을 쓴다.
- 합친 작업 브랜치는 자동 삭제된다(저장소 설정). `main`과 `dev`는 삭제하지 않는다.
- 릴리즈·핫픽스 브랜치는 배포 단계가 오면 그때 정한다.

## 아트 풍 규칙
- UI, 디자인, 그림, 이펙트를 만들거나 바꾸면 먼저 `docs/art/style.md` 를 읽는다. 게임 전체의 아트 풍은 0x72 DungeonTileset II 다.
- 끝내기 전에 그 문서의 "완료 전 확인표"를 채워 PR 에 붙인다. "다름"이 하나라도 있으면 완료가 아니다.

## 코드 규칙
- 전투 로직은 순수 C#으로 작성하고 UnityEngine 연출 코드와 분리한다. 로직은 시드 하나로 결정적이어야 하며 이벤트 로그를 남긴다(기획서 01 규칙 8).
- 테스트는 `Assets/Tests/EditMode/` 아래 asmdef에 둔다. 새 게임 코드 어셈블리를 만들면 테스트 asmdef의 references에 추가한다.
- 전투 규칙은 유니티 없이 확인한다. 빌드·테스트는 `Tools/check.sh`, 한 판 돌리기는 `~/.dotnet/dotnet run --project Tools/BattleCli -- --seed 918273`(플레이어 행동을 넣으려면 `--actions basic,skill_cleave`, 때릴 적까지 정하려면 `--actions basic@3,skill_cleave`, 다른 판은 `--battle <json>`, 다른 스킬 정의는 `--skills <json>`, 다른 상태 정의는 `--statuses <json>`, 전투를 돌리지 않고 유닛의 최종 스탯과 내역만 보려면 `--stats <unitId>`). 같은 테스트를 유니티 EditMode 도 돌린다.
- 전투를 여러 판 돌려 승률·라운드·남은 HP 를 보려면 `~/.dotnet/dotnet run --project Tools/BattleLab -- --battle Assets/Data/Battle/boss-battle.json --games 5000 --policy immediate,auto`(방식은 지금 자동전투 `auto`, 예전 바로 쓰기 `immediate`, 비교 기준 `save`, `random`, 출력은 `--format table|csv|json`, 시작 시드는 `--seed`, 다른 스킬·상태 정의는 `--skills <json>`·`--statuses <json>`). 모험(기획서 11)을 여러 번 돌려 승률·죽은 방·방 종류·유물·카드 통계를 보려면 `~/.dotnet/dotnet run --project Tools/BattleLab -- --adventure Assets/Data/Adventure/chapter-1.json --games 5000 --route random,safe,elite`(갈림길 고르는 방법은 무작위 `random`, 엘리트를 피하는 `safe`, 엘리트를 찾는 `elite`, 다른 몬스터 폴더는 `--monsters <폴더>`, 다른 시작 구성은 `--start <런 순서 json>`, 카드 고르는 방법은 `--pick random|noreplace`·`--take <카드 id>`·`--keep <카드 id>`·`--avoid <카드 id>`, 모험마다 한 줄 JSON 은 `--format runs`, 도전 단계별로 나눠 보려면 `--challenge 0,1,2,3,4,5`, 다른 도전 단계 정의는 `--challenges <json>`). BattleLab 은 유니티가 쓰지 않는 도구라 테스트를 `Tools/BattleLabTests` 에 두고 `Tools/battlelab-check.sh` 로 확인한다.
- 수치 밸런스 값은 코드에 하드코딩하지 않고 데이터(ScriptableObject 또는 JSON)로 둔다. 기획서의 예시값을 기본값으로 쓴다.
