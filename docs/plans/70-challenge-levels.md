# GH-70 11 모험 규칙 9: 도전 단계

## 목표

챕터를 깨면 그 챕터의 도전 1단계가 열리고, 한 단계를 깨면 다음 단계가 열린다(5단계까지). 조건은 쌓이고, 런 시작 때 고르며 도중에 바꾸지 않는다. 0단계가 보통이다. 보상은 없다.

## 완료조건

1. 단계와 조건을 데이터(`Assets/Data/Adventure/challenges.json`)로 정의하고, 조건 다섯과 쌓임을 엔진 비참조 C# 로 만든다. 0단계 모험은 같은 시드·같은 선택에서 바꾸기 전과 완전히 같다(회귀 시험, BattleLab 5000판 비교).
2. 깬 단계 기록을 런 밖에 저장한다. 버전 1·2 저장을 그대로 읽고 진행 중 모험을 잃지 않는다. 이긴 순간 한 번만 기록하고, 결과 창에서 껐다 켜도 빠지거나 두 번 되지 않는다. 버전마다 얼린 파일이 있다.
3. 시작 화면에서 열린 단계를 고르고 쌓인 조건을 읽는다. 깬 적이 없으면 잠긴 것이 분명하다. 모험 중·이어하기·결과 화면에 지금 단계가 보이고, 새로 연 단계를 결과 화면이 알린다. 글자 겹침 시험과 세 해상도 시험에 새 화면이 든다.
4. 1080x1920 캡처(깬 적 없는 시작 화면, 단계 고르는 화면, 모험 중, 새 단계가 열린 결과)를 타일셋 원본과 나란히 놓는다.
5. BattleLab 에서 단계를 골라 돌리고, 0~5단계 random 5000판 승률 표를 보고서에 둔다. 영향이 거의 없거나 0% 근처인 단계는 바꿀 안과 숫자를 보고서 맨 위에 적는다.
6. 도전 단계 시험이 지금 밸런스 수치에 기대지 않는다.

## 범위

- `Assets/Scripts/Adventure/Challenge.cs`: 조건(`ChallengeCondition`), 쌓인 규칙(`ChallengeRules`), 단계표(`ChallengeBook`).
- `Assets/Scripts/Battle/Monsters/EncounterAssembler.cs`: 적 조정(`EnemyTuning`, Hp·Atk 비율과 보스 패턴 시작 단계). `PatternDef.StartingAt`.
- `Assets/Scripts/Adventure`: 모험이 단계를 받아 적 조정·회복·첫 스테이지 엘리트 특성에 쓴다. 규칙 데이터에 단계표를 더한다.
- `Assets/Scripts/Save`: 형식 버전 3(`progress.challenges`, `run.raisedRecord`). 버전 1·2 옮기기.
- `Assets/Scripts/AdventureScreen`: 시작 화면의 단계 자리와 단계 창, 런 막대·이어하기·결과 창의 단계, 새 단계 알림.
- `Tools/BattleLab`: `--challenge`, `--challenges`.
- 범위 밖: 보상, 상점, 새 유물 열림, 챕터 2, 몬스터·유물·카드·스킬 수치와 진행도 배율.
