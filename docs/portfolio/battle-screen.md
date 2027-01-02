# 전투 화면 — 만든 기록

- 무엇: 유니티에서 전투 한 판을 직접 한다. 시안 A(좌우 대치)대로 라운드·턴 순서, HP·쉴드·에너지, 머리 위 상태 칩, 패시브 칸, 공격 버튼과 스킬 4칸, 배속·자동, 승리·패배 창을 그렸다. 내 턴에 적을 탭해 마커를 옮기고 버튼을 누르면 그 턴이 재생되고 다음 입력을 기다린다.
- 언제: 2027-01-01
- 일감: [GH-32](https://github.com/jiye-stingray/DungeonGO2/issues/32) · 계획서: [32-battle-screen.md](../plans/32-battle-screen.md) · 결정: [decisions.md](../decisions.md) · 아트 기준: [style.md](../art/style.md)

## 왜 이렇게 설계했나

- **규칙은 그대로다.** 규칙에는 이미 한 턴씩 나아가고 입력을 받는 API 가 있었다. 화면은 `LiveBattle` 한 곳에서만 그 API 를 부르고, 한 턴마다 나온 이벤트를 토막으로 재생한다. 자동전투도 규칙의 것을 켤 뿐이다.
- **HUD 는 재생을 앞지르지 않는다.** 규칙은 한 턴을 순식간에 끝내지만, 화면의 에너지·상태 칩·라운드는 재생이 그 이벤트에 닿았을 때 바뀐다. 토막이 끝나면 규칙의 값으로 맞추므로 이벤트가 없는 변화도 틀리지 않는다.
- **버튼으로 한 판 = 규칙만 돌린 판.** 테스트가 화면의 버튼 자리를 실제로 눌러 한 판을 끝내고(중간에 자동전투 켰다 끄기, 에너지 모자란 스킬 누르기 포함), 같은 입력을 규칙에만 넣은 판과 로그를 글자 단위로 비교한다. 배속 1 에 건너뛰기 없이 한 판과 배속 3 에 매번 건너뛴 판도 같다.
- **HUD 도 도트 격자 위에 있다.** Canvas 와 TextMeshPro 대신 180×320 원본 격자에 스프라이트로 찍는다. 한글은 Galmuri 를 안티앨리어싱 없이 구운 글자판에서 찍는다. 1080×1920, 720×1280, 1170×2532(노치), 1536×2048 기기 화면을 찍어 배율 칸마다 잘랐을 때 원본 화면과 픽셀이 모두 같은지 테스트한다.

## 확인한 것과 증거

`Assets/Scenes/BattleScreen.unity` 를 플레이한다. 키보드: Space 배속, S 건너뛰기, A 자동, Q 공격, 1~4 스킬.

| 장면 | 그림 (180×320 을 3배) |
|---|---|
| 판 고르기 | ![판 고르기](images/battle-screen/0-picker-x3.png) |
| 내 턴, 적 5마리(보스 포함) | ![보통](images/battle-screen/1-normal-x3.png) |
| 에너지 부족 알림 | ![에너지 부족](images/battle-screen/2-no-energy-x3.png) |
| 자동전투 | ![자동](images/battle-screen/3-auto-x3.png) |
| 치명타와 쉴드 흡수 | ![치명타](images/battle-screen/4-crit-x3.png) |
| 쉴드 깨짐 | ![쉴드 깨짐](images/battle-screen/5-shield-break-x3.png) |
| 승리 | ![승리](images/battle-screen/6-victory-x3.png) |
| 패배 | ![패배](images/battle-screen/7-defeat-x3.png) |

유니티 화면, 타일셋 원본 조각, 시안 A 를 같은 6배로 나란히: ![비교](images/battle-screen/compare-unity-tileset-mockA.png)
