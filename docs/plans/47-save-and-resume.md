# GH-47 저장과 이어하기: 런 밖 상태와 진행 중인 런

## 목표

모험(11)을 만들기 전에 저장의 바탕을 만든다. 런 밖 상태(캐릭터, 펫, 설정)와 진행 중인 런 하나를 기기 안의 파일에 저장하고, 앱을 껐다 켜도 잇게 한다. 화면과, 화면이 저장을 부르는 연결은 이번 범위가 아니다(카드 화면 #44 가 머지된 뒤 따로).

기획 초안: 저장만의 기획서 페이지가 아직 없어 상태 폴더의 `spec-save.md` 로 먼저 썼다. 노션에는 지예 님이 올린다. 규칙 번호는 그 초안의 것이다.

## 범위

- 새 어셈블리 `DungeonGO2.Save`(`Assets/Scripts/Save`, 엔진 비참조): 저장 자료, 파일 모양과 버전, 쓰기·읽기, 옛 버전 옮기기, 순번이 붙은 저장 칸 셋을 돌려 쓰는 저장소.
- 새 어셈블리 `DungeonGO2.Save.Device`(`Assets/Scripts/SaveDevice`): 파일 시스템 저장소와 기기의 저장 자리(`Application.persistentDataPath`). 엔진을 쓰는 것은 `DeviceSave.cs` 한 파일이다.
- 새 테스트 `Assets/Tests/EditMode/Save/`. 같은 파일을 `Tools/SaveTests` 가 컴파일하고 `Tools/Save.sln` · `Tools/save-check.sh` 로 돌린다. CI 의 ".NET" 잡에 한 단계를 더한다.
- 다른 워커의 파일(`Assets/Scripts/Run`, 전투 화면, `AutoBattlePolicy`, `skills.json`, `trial-run.json`, `Tools/BattleLab`)은 읽기만 한다. 함께 고치는 파일은 테스트 asmdef 의 references 두 줄, `ci.yml` 의 한 단계, `docs/decisions.md` 의 내 절이다.

## 구조

| 파일 | 맡는 일 |
|---|---|
| `Save/SaveData.cs` | 저장 자료: `SaveData`(설정, 캐릭터, 펫, 런), `GameSettings`, `CharacterCollection`, `OwnedPet`, `PetCollection`, `SavedRun`(런 순서 이름 + `RunState`). 값의 규칙은 생성자가 본다. `SavedRun.Resume(RunData)` 가 런을 잇거나 이유를 돌려준다. 진화 상한·장착 칸 수는 `Hero`·`Battle` 의 상수를 쓴다 |
| `Save/SaveFormat.cs` | 형식 이름·버전·순번(`SavedFile`)·내용 검사값(SHA-256), JSON 쓰기와 엄격한 읽기, 옛 버전 옮기기(`SaveMigration`), 읽지 못한 이유(`SaveProblem`) |
| `Save/SaveJson.cs` | 사람이 읽기 좋은 JSON 쓰기(두 칸 들여쓰기, 칸 순서 고정)와 엄격한 읽기 도우미. 읽기는 런 데이터와 같은 DataContractJson 이라 새 패키지가 없다 |
| `Save/SaveStore.cs` | 저장소 창구 `ISaveStorage`, 칸 셋 읽기와 런 되살리기(`SaveStore.Load`, 읽기만 함), 읽은 결과이자 유일한 저장 창구(`SaveLoad.Save`), 저장 결과(`SaveResult`)와 알림(`SaveNotice`) |
| `SaveDevice/FileSaveStorage.cs` | 폴더 하나의 파일 저장소. System.IO 만 써서 .NET 테스트도 같은 파일을 컴파일한다 |
| `SaveDevice/DeviceSave.cs` | `DeviceSave.Open()` — 기기의 쓰기 폴더의 저장소. 앱 하나에 하나이고 늘 같은 것을 돌려준다(살아 있는 읽기 결과는 마지막 `Load` 의 것 하나) |

의존 방향: `Save` → `Run`, `Hero` → `Battle`. 캐릭터·펫은 키와 숫자만 담고(상수만 `Hero` 의 것을 쓴다), 정의와 맞추는 일은 조립(연결 단계)이 한다.

### 창구

```
var load = DeviceSave.Open().Load(runData);    // 읽기만 한다. 런 밖 상태는 순번이 가장 큰 온전한 칸, 런은 이어지는 가장 새 칸
var data = load.Data ?? NewPlayer();           // 읽을 것이 없으면 부르는 쪽이 새 저장을 만든다
var run = load.Run ?? new RunSession(runData, seed); // 어느 저장의 런도 잇지 못하면 null(RunDiscarded 알림)
foreach (var notice in load.Notices) Show(notice.Kind);
...
var saved = load.Save(data.WithRun(SavedRun.Of(run))); // 차례가 바뀔 때마다. 전투 중에는 부르지 않는다. 실패해도 앞 저장은 그대로(saved.Problem)
```

## RunSession 에 필요한 창구

새로 필요한 것이 없다. `RunSession.State`(공개), `RunSession.Restore(RunData, RunState)`(공개, 데이터와 맞는지 확인), `RunState`·`OwnedAugment`·`AugmentOffer`·`RunPick` 의 공개 생성자와 속성으로 모두 된다. 그래서 `Assets/Scripts/Run` 은 고치지 않는다.

## 완료조건과 확인 방법

| 완료조건 | 확인 |
|---|---|
| 시험 런의 모든 차례(전투 전, 카드 고르기, 교체, 끝남)에서 저장했다 읽어 이은 결과가 끊지 않은 것과 같다. 여러 시드 | `SaveRunTests.ResumeAtEveryStep_EndsLikeTheRunWithoutABreak`(시드 8개, 차례마다), `Seeds_CoverEveryPhase`(다섯 차례가 모두 나옴), `CrashInBattle_ReplaysTheSameBattleFromTheStart`, `ResumeInReplace_CancelGoesBackToTheSameOffer`, `EndedRun_ComesBackEnded` |
| 쓰다 끊긴 파일, 빈 파일, 깨진 파일, 더 새 버전, 옛 버전마다 테스트 | `SaveFormatTests`(`CutFile_IsNotJson` 모든 바이트, `EmptyFile_IsEmpty`, `BrokenFile_IsNotJson`, `RandomBytes_AreNeverRead`, `FlippedByte_...`, `NewerVersion_IsNewerVersion`, `OlderVersionWithoutMigration_IsUnsupported`, `OldVersion_IsMigratedStepByStep`, `FrozenVersion1File_IsStillRead`), `SaveStoreTests`(`UnreadableSlot_IsKeptOnlyWhenOverwritten`, `KeptCopies_AreTheNewestFive`, `NewerVersionSlot_...`, `OldVersionSlot_...`), 쉼표 뒤 닫는 괄호 `TrailingComma_IsNotJson`·`TrailingCommaBeforeEveryClosingBracket_IsNotJson` |
| (중심) 저장을 시도한 뒤 어떤 일이 있어도 시도하기 전보다 오래된 상태로 돌아가지 않는다 | `SaveStoreTests.SaveAttempt_EveryCellAndBreakAndFault_NeverGoesBehindALoad`(칸 상태 여섯 × 순번 배치 셋 × 읽은 뒤 깨지는 칸 넷 × 모든 동작의 장애 넷 × 한 번 더 저장, 기대값은 따로 구함), `NewestBrokenAfterTheLoad_ThenTornWrite_KeepsTheRunThatFits`, `CopyNumberAtItsLimit_DeletesNoOldCopy`, `SaveStoreTests.SaveAttempt_NeverGoesBackToAnOlderState`(세 칸 상태 4가지 × 순번 배치 3가지 = 192 조합 × 쓰기의 모든 동작 × 꺼짐·실패·일부만 쓰임, 그 뒤 저장 두 번), `LoadWithAFailingStorage_NeverThrows`, `FaultWhileLoading_ThenSaving_NeverGoesBack`(읽을 때의 실패 뒤 저장), `SlotChangedSinceTheLoad_StopsSaving`, `AnotherLoadSavedInBetween_StopsTheOlderLoad`, `SlotWithAChangedValue_IsNotTrusted`, `CorruptWriteThenTornRetry_KeepsTheOnlyRunSource`, `SecurityException_IsAStorageFailure`, `CopyNumbers_AreReadOnlyInTheStandardForm`, `LoadingAgain_RetiresTheOlderLoad`, `LoneSurrogateInAnotherSlot_DoesNotStopTheLoad`, `RetryWhileTheUnconfirmedSlotCannotBeRead_DoesNotReuseItsNumber`, `NewerSaveThatCannotBeReadWhileSaving_IsNotBuried`, `SameBytesSavedByAnotherLoad_AreNotTakenForOwnAttempt`, `SavingARunThatDoesNotFitTwice_KeepsTheRunThatFits`, `CopyNumberAtItsLimit_DoesNotOverwriteACopy`, `LoadWithoutRunData_CannotSave`, `CopiesThatCannotBePruned_StopTheOverwrite`, `Load_WritesNothing`, `SlotThatCannotBeKept_IsNotOverwritten`, `SlotThatCannotBeRead_StopsSaving`, `TextThatDoesNotReadBack_IsRefused`, 실제 폴더의 `FileStorage_ReadOnlyFolder_FailsToSaveAndStillLoads`·`FileStorage_FolderThatIsAFile_FailsToSave` |
| 사람이 열어 볼 수 있고 JSON 에 주석이 없다 | `File_IsReadableJsonWithoutComments`, `save-check.sh` 의 파이썬 `json.loads` 와 주석 검사, 얼린 파일 `Assets/Tests/EditMode/Save/Fixtures/save-v1.json` |
| .NET, EditMode, CI 통과 | `Tools/save-check.sh`, 유니티 EditMode 전체, PR 체크 |

## 정한 것

`docs/decisions.md` 의 "저장과 이어하기 (GH-47)" 절에 있다.
