# 카드 고르기 화면 — 만든 기록

- 무엇: 전투에서 이기면 카드 셋 중 하나를 고르고, 스킬 칸이 차 있으면 버릴 칸을 골라 바꾸고, 건너뛸 수도 있는 화면을 만들었다. 시험 런 5판을 전투 화면과 이어 처음부터 끝까지 직접 플레이하고, 끝나면 얻은 카드 목록이 든 런 결과 창이 뜬다.
- 언제: 2027-01-01
- 일감: [GH-44](https://github.com/jiye-stingray/DungeonGO2/issues/44) · 결정: [decisions.md](../decisions.md) · 아트 기준: [style.md](../art/style.md) · 런 규칙: [run-augment.md](run-augment.md)

## 왜 이렇게 설계했나

- **화면은 카드 규칙을 모른다.** 고르면 무엇이 되는지(레벨, 진화, 들어갈 칸, 교체가 필요한지)는 런 규칙의 `RunSession.Preview` 가 알려 주고, 고른 것은 `Submit` 으로 넘긴다. 화면이 레벨이나 칸을 따로 계산하지 않으니 규칙이 바뀌어도 화면이 어긋나지 않는다.
- **카드 문구에 숫자를 적지 않는다.** 문구 파일은 `{coef}`·`{stacks.2}` 같은 자리표만 갖고, 읽을 때 그 레벨의 실제 스킬 값으로 채운다. 밸런스 작업으로 수치가 바뀌면 카드 글도 따라 바뀐다. 카드 14장·진화 10장의 모든 레벨 문구가 한 줄 폭 안에 드는지 테스트가 잰다.
- **흐름은 엔진 없이 시험한다.** 탭과 시간만 받는 `CardFlow`(고르기, 교체, 취소, 건너뛰기 두 번 누르기, 고른 직후 연출 시간)는 유니티를 쓰지 않아 .NET 테스트로도 돈다. 화면 런과 규칙만으로 돌린 런이 3택마다 같은지 본다.
- **화면 런 = 규칙만의 런.** PlayMode 테스트가 RunScreen 씬에서 전투 화면의 자동 버튼과 결과 창의 "계속", 카드를 실제로 눌러 런을 끝낸다. 이긴 런과 진 런 모두 같은 시드·같은 선택으로 규칙만 돌린 런과 판마다 기록이 같다. 런 도중에는 진 전투를 "다시 하기"로 되돌릴 수 없다.
- **어둡게 해도 팩 색 안이다.** 고르지 않은 카드와 뒤 전장은 반투명 막 대신 팩 색상표 안의 한 단계 어두운 색으로 바꾼다(셰이더와 같은 표). 카드 화면 캡처의 모든 픽셀이 팩 색 안에 있는지 확인했다.

## 확인한 것과 증거

`Assets/Scenes/RunScreen.unity` 를 플레이한다.

| 장면 | 그림 (180×320 을 3배) |
|---|---|
| 첫 3택 | ![첫 3택](images/card-screen/1-offer.png) |
| 레벨업과 진화 카드 | ![진화](images/card-screen/2-evolve.png) |
| 스킬 칸이 가득 찬 새 스킬 | ![교체 필요](images/card-screen/3-needs-replace.png) |
| 교체 화면 | ![교체](images/card-screen/4-replace.png) |
| 버릴 칸을 고름 | ![버릴 칸](images/card-screen/5-replace-chosen.png) |
| 고른 직후, 번쩍임이 칸으로 날아감 | ![번쩍임](images/card-screen/6a-picked-flash.png) |
| 고른 직후, 칸에 닿음 | ![고른 직후](images/card-screen/6-picked.png) |
| 건너뛰기 한 번 누름 | ![건너뛰기](images/card-screen/7-skip-armed.png) |
| 엘리트를 이긴 뒤 | ![엘리트](images/card-screen/9-elite.png) |
| 런 결과(얻은 카드 목록) | ![런 결과](images/card-screen/8-run-result.png) |
| 진화한 맹독침으로 싸우는 다음 판 | ![다음 판](images/card-screen/battle-after-evolve.png) |

시안(왼쪽)과 유니티(오른쪽): ![첫 3택 비교](images/card-screen/compare-first.png) ![교체 비교](images/card-screen/compare-replace.png)

유니티 화면과 타일셋 원본 조각을 같은 6배로: ![타일셋 비교](images/card-screen/tileset-compare.png)

- 모든 캡처의 색이 팩 66색 안이다. 런 결과 창 뒤를 어둡게 하는 막(전투 결과 창과 같은 것)의 6색만 예외다. 모든 캡처가 180×320 의 정수배 칸으로 고르다.
- 540×960, 1080×1920, 1170×2532(세로로 긴 노치 화면)에서 누를 자리가 모두 보이는 캔버스 안에 있는지 캡처 테스트가 본다.

## 남은 것

- 시험 런에는 펫이 없어 패시브 줄의 펫 칸이 비어 있다. 시험 런의 시작 플레이어를 캐릭터 조립으로 바꾸는 일(이슈 43)에서 채워진다.
- 맹독 사냥꾼은 한 줄(118px)에 효과를 다 쓰지 못해, 조건부 피해를 한 줄에 쓰고 "일반 공격에 독" 은 처음 얻는 카드의 칩 자리에 적는다.
