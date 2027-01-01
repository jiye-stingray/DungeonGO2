# 전투 재생 — 만든 기록

- 무엇: 전투 규칙이 남긴 이벤트 로그를 유니티 화면에서 차례로 재생한다. 기사가 돌진하고, 맞은 쪽이 번쩍이며 숫자가 떠오르고, 쉴드가 생기고 깨지고, 회복하면 초록 숫자가 뜨고, 죽은 유닛은 깜빡이다 사라진다. 배속과 건너뛰기가 된다. 데모 씬은 판 JSON 하나를 읽어 자동전투를 재생한다.
- 언제: 2027-01-01
- 일감·PR: [GH-18](https://github.com/jiye-stingray/DungeonGO2/issues/18), [PR #20](https://github.com/jiye-stingray/DungeonGO2/pull/20) · 규칙 쪽 선행: [GH-28 이벤트에 발동 번호 싣기](https://github.com/jiye-stingray/DungeonGO2/issues/28) ([PR #29](https://github.com/jiye-stingray/DungeonGO2/pull/29)) · 남긴 일: [GH-26 판 읽기 둘 합치기](https://github.com/jiye-stingray/DungeonGO2/issues/26), [GH-30 콜백 피해에 고름 번호](https://github.com/jiye-stingray/DungeonGO2/issues/30)
- 계획서: [18-battle-playback.md](../plans/18-battle-playback.md) · 결정: [decisions.md](../decisions.md) · 아트 기준: [style.md](../art/style.md)

## 왜 이렇게 설계했나

- **규칙은 화면을 모른다.** 전투 규칙은 엔진을 참조하지 않는 어셈블리다. 재생은 규칙이 남긴 이벤트를 읽기만 한다.
- **재생은 짐작하지 않는다.** 처음에는 대상 종류, 고른 대상, 슬롯 순서로 "이 피격들이 한 동작인가"를 짐작했다. 그런데 새 스킬 조합마다 짐작이 틀렸다(교차 검수 스무 번 넘게). 그래서 규칙이 이벤트마다 그것을 낸 발동(행동, 패시브, 상태, 콜백)과 효과·히트 번호를 싣게 했다(PR #29). 이 일은 정보만 더했다. 변경 전후 CLI 로그 420판과 BattleLab 4만 2천 판의 결과가 바이트 단위로 같다. 재생은 그 번호로 묶기만 한다.
- **재생도 두 층이다.** 이벤트를 "무엇을 어떤 순서로 보일지"로 바꾸는 층은 엔진 없이 돌고, 그림을 그리는 층만 유니티다. 순서, 배속, 건너뛰기를 화면 없이 테스트한다.
- **화면은 재생 위치 하나에서 정해진다.** 유닛 그림은 상태를 쌓지 않고 "지금 하는 동작과 그 진행도"만 받는다. 배속을 바꾸거나 건너뛰어도 어긋나지 않고, 테스트가 시간을 넣어 같은 장면을 몇 번이고 다시 만든다.
- **끝 값은 전투가 정한다.** 재생이 끝나거나 건너뛰면 화면을 전투가 끝난 값으로 맞춘다. 다음 기획서가 이벤트를 더해 재생이 그 이벤트를 몰라도 마지막 HP 와 생존은 틀리지 않는다. 07 상태이상이 들어왔을 때 지속 피해는 피격, 시한 쉴드가 끝난 것은 쉴드 잃음으로 이어 붙였다.
- **판 읽기는 하나다.** 06 이 테스트용으로 만든 JSON 읽기를 엔진 비참조 어셈블리로 옮겨, 테스트는 파일에서, 데모는 에셋에서 같은 읽기를 쓴다. 읽기를 세 벌로 늘리지 않았다.
- **도트는 격자를 벗어나지 않는다.** 위치는 원본 1px 단위로만 움직이고, 셰이더는 빛을 받지 않아 그림의 색이 그대로 나간다. 캡처의 모든 색이 타일셋의 66색 안에 있는지 검사했다.

## 확인한 것과 증거

데모 씬 `Assets/Scenes/BattlePlaybackDemo.unity` 를 플레이하면 `damage-battle.json` 을 시드 918273 자동전투로 돌려 재생한다. 스페이스는 배속(1·2·3), S 는 건너뛰기, R 은 다시 보기다. 자동전투가 모았다 쓰기로 바뀐 뒤(GH-31) 이 판은 12라운드가 아니라 10라운드에 끝난다. 아래 캡처와 영상은 바뀌기 전의 판이다.

| 장면 | 그림 (180×320 을 4배, 최근접) |
|---|---|
| 기사의 돌진 | ![공격](images/battle-playback/1-attack-x4.png) |
| 치명타 큰 숫자 | ![치명타](images/battle-playback/2-crit-x4.png) |
| 쉴드 깨짐 | ![쉴드 깨짐](images/battle-playback/3-shield-break-x4.png) |
| 빗나감 | ![빗나감](images/battle-playback/4-miss-x4.png) |
| 사망 깜빡임 | ![사망](images/battle-playback/5-death-x4.png) |
| 끝(건너뛴 뒤) | ![끝](images/battle-playback/6-end-x4.png) |
| 쉴드 생김(06) | ![쉴드 생김](images/battle-playback/7-shield-gain-x4.png) |
| 회복(06, 스킬 판) | ![회복](images/battle-playback/8-heal-x4.png) |

- 영상: [1배속 20초 뒤 건너뛰기](images/battle-playback/playback-20s-then-skip.mp4) (540×960, 30fps)
- 원본 시트와 나란히: [치명타](images/battle-playback/compare-2-crit.png), [쉴드 깨짐](images/battle-playback/compare-3-shield-break.png), [쉴드 생김](images/battle-playback/compare-7-shield-gain.png), [회복](images/battle-playback/compare-8-heal.png)
- 캡처의 모든 픽셀이 타일셋의 66색 안이고 반투명이 없다. 캡처 테스트(`Capture_KeyMomentsAndFrames`)가 직접 검사한다. 새 그림 58장도 같다.
- 테스트: 유니티 EditMode·PlayMode, 저장소의 dotnet 검사(`Tools/check.sh`)에 재생 테스트가 들어 있다. PlayMode 는 데모 씬을 실제 프레임으로 켜서 판을 읽고, 시간이 흐르고, 끝까지 재생되는지 본다.
- 스트리핑 High 의 Mac 플레이어(Mono)에서 데모가 판을 읽어 같은 판(묶음 124, 승리)을 만들었다. iOS 로 IL2CPP 변환까지 성공했다(기기에서 돌려 보지는 못했다).

## 지예 님이 직접 확인한 것

(빈 칸. 지예 님이 채운다)
