#!/usr/bin/env bash
# 유니티 없이 전투 규칙을 빌드하고, CLI 를 확인한 뒤 테스트한다.
set -euo pipefail

cd "$(dirname "$0")/.."

dotnet=dotnet
command -v dotnet >/dev/null || dotnet="$HOME/.dotnet/dotnet"

"$dotnet" build Tools/Battle.sln

cli="$PWD/Tools/BattleCli/bin/Debug/net10.0/BattleCli.dll"
golden=Assets/Tests/EditMode/Battle/Golden/seed-918273.txt
tmp=$(mktemp -d)
trap 'rm -rf "$tmp"' EXIT

# CLI 출력은 어느 폴더에서 불러도 기준 로그와 같다.
"$dotnet" "$cli" --seed 918273 | diff "$golden" -
(cd /tmp && "$dotnet" "$cli" --seed 918273) | diff "$golden" -

stats='"stats":{"hp":300,"atk":40,"spd":8}'
player='{"sourceId":"player","stats":{"hp":1000,"atk":100,"spd":10}}'
enemy() { # slot [unitType] [stats]
  echo "{\"sourceId\":\"mon_slime_01\",\"unitType\":\"${2:-Normal}\",\"slotIndex\":$1,${3:-$stats}}"
}
battle() { # enemies [player] [speed]
  echo "{\"battleId\":\"t\",\"speed\":${3:-1},\"player\":${2:-$player},\"enemies\":$1}" >"$tmp/battle.json"
}
config() { # maxEnemies maxRounds speedOptions spread
  echo "{\"maxEnemies\":$1,\"maxRounds\":$2,\"speedOptions\":$3,\"tieBreak\":\"AllyFirstThenSlot\",\"temporaryDamageSpreadPercent\":$4}" >"$tmp/config.json"
}

# 슬라임 5마리는 7라운드에 진다.
battle "[$(enemy 0),$(enemy 1),$(enemy 2),$(enemy 3),$(enemy 4)]"
"$dotnet" "$cli" --seed 918273 --battle "$tmp/battle.json" >"$tmp/out"
tail -n 1 "$tmp/out" | grep -F "result=Lose reason=PlayerDied round=7"

# 잘못된 입력은 종료 코드 1, 표준 출력 없음, 표준 오류 한 줄이다.
fails() { # 오류에 있어야 할 말, CLI 인자...
  local word=$1 status=0
  shift
  "$dotnet" "$cli" "$@" >"$tmp/out" 2>"$tmp/err" || status=$?
  if [[ $status != 1 || -s "$tmp/out" || $(wc -l <"$tmp/err") -ne 1 ]] || ! grep -qF -- "$word" "$tmp/err"; then
    echo "FAIL: $* (exit=$status, expected '$word')"
    cat "$tmp/out" "$tmp/err"
    exit 1
  fi
  echo "ok: $(cat "$tmp/err")"
}
fails_battle() { local word=$1; shift; battle "$@"; fails "$word" --seed 1 --battle "$tmp/battle.json"; }
fails_config() { local word=$1; shift; config "$@"; fails "$word" --seed 1 --config "$tmp/config.json"; }
fails_json() { # 오류에 있어야 할 말, --config 또는 --battle, 파일 내용
  echo "$3" >"$tmp/bad.json"
  fails "$1" --seed 1 "$2" "$tmp/bad.json"
}

fails --seed
fails --seed --seed abc
fails --wat --seed 1 --wat 2
fails missing.json --seed 1 --battle "$tmp/missing.json"
fails_json bad.json --battle '{"battleId":'
fails_json bad.json --config '{'

one="[$(enemy 0)]"
fails_battle enemies "[]"
fails_battle enemies "[$(enemy 0),$(enemy 1),$(enemy 2),$(enemy 3),$(enemy 4),$(enemy 5)]"
fails_battle slotIndex "[$(enemy 0),$(enemy 0)]"
fails_battle slotIndex "[$(enemy -1)]"
fails_battle hp "[$(enemy 0 Normal '"stats":{"hp":0,"atk":1,"spd":1}')]"
fails_battle atk "[$(enemy 0 Normal '"stats":{"hp":1,"atk":0,"spd":1}')]"
fails_battle spd "[$(enemy 0 Normal '"stats":{"hp":1,"atk":1,"spd":0}')]"
fails_battle unitType "[$(enemy 0 Player)]"
fails_battle player "$one" null
fails_battle enemies null
fails_battle enemies "[null]"
fails_battle speed "$one" "$player" 4
fails_config speedOptions 5 50 '[]' 5
fails_config maxRounds 5 0 '[1]' 5
fails_config maxEnemies 0 50 '[1]' 5
fails_config temporaryDamageSpreadPercent 5 50 '[1]' -1

fails_json maxRounds --config '{}'
fails_json battleId --battle '{}'
fails_json player --battle "{\"battleId\":\"t\",\"speed\":1,\"enemies\":$one}"
fails_json extraKey --battle "{\"battleId\":\"t\",\"speed\":1,\"player\":$player,\"enemies\":$one,\"extraKey\":1}"

"$dotnet" test Tools/Battle.sln --no-build
