#!/usr/bin/env bash
# 유니티 없이 BattleLab 을 빌드하고 테스트한 뒤, 터미널에서 병렬로 돌려도 결과가 같은지 본다.
set -euo pipefail

cd "$(dirname "$0")/.."

dotnet=dotnet
command -v dotnet >/dev/null || dotnet="$HOME/.dotnet/dotnet"

"$dotnet" build Tools/BattleLab.sln
"$dotnet" test Tools/BattleLab.sln --no-build

lab="$PWD/Tools/BattleLab/bin/Debug/net10.0/BattleLab.dll"
tmp=$(mktemp -d)
trap 'rm -rf "$tmp"' EXIT

battles=()
for battle in "$PWD"/Assets/Data/Battle/*-battle.json; do battles+=(--battle "$battle"); done

# 스레드 수와 부른 폴더가 달라도 표, CSV, JSON 이 글자까지 같다.
for format in table csv json; do
  "$dotnet" "$lab" "${battles[@]}" --games 200 --policy auto,immediate,save,random --format "$format" --threads 1 >"$tmp/one" 2>/dev/null
  (cd /tmp && "$dotnet" "$lab" "${battles[@]}" --games 200 --policy auto,immediate,save,random --format "$format" --threads 8 >"$tmp/many" 2>/dev/null)
  diff "$tmp/one" "$tmp/many"
done

# 자동전투 한 판은 BattleCli 와 같은 결과다. 바로 쓰기는 모았다 쓰기 전의 자동전투와 같다.
"$dotnet" "$lab" --battle Assets/Data/Battle/boss-battle.json --seed 918273 --games 1 --format csv 2>/dev/null | sed -n 2p \
  | grep -Fx "boss-battle,auto,918273,Win,EnemiesDefeated,8,489,1000,0,0,0,"
"$dotnet" "$lab" --battle Assets/Data/Battle/boss-battle.json --seed 918273 --games 1 --policy immediate --format csv 2>/dev/null | sed -n 2p \
  | grep -Fx "boss-battle,immediate,918273,Win,EnemiesDefeated,13,303,1000,0,0,0,"

# --statuses 로 준 파일이 쓰인다. 화상이 피해를 거의 주지 않으면 더 오래 걸린다. 화염구를 쓰는 바로 쓰기로 본다.
sed '/"status_burn"/,/"tickCoefPercent"/s/"tickCoefPercent": 30/"tickCoefPercent": 0.1/' Assets/Data/Battle/statuses.json >"$tmp/statuses.json"
"$dotnet" "$lab" --battle Assets/Data/Battle/boss-battle.json --statuses "$tmp/statuses.json" --seed 918273 --games 1 --policy immediate --format csv 2>/dev/null | sed -n 2p \
  | grep -Fx "boss-battle,immediate,918273,Win,EnemiesDefeated,15,157,1000,0,0,0,"
status=0
"$dotnet" "$lab" --battle Assets/Data/Battle/boss-battle.json --statuses "$tmp/missing.json" --games 1 >"$tmp/out" 2>"$tmp/err" || status=$?
if [[ $status != 1 || -s "$tmp/out" || $(wc -l <"$tmp/err") -ne 1 ]] || ! grep -qF missing.json "$tmp/err"; then echo "FAIL: --statuses missing.json exit=$status $(cat "$tmp/err")"; exit 1; fi

# 탐색은 공개된 창구로는 미래 난수를 보지 않고 만들 수 없어 거절한다.
status=0
"$dotnet" "$lab" --battle Assets/Data/Battle/boss-battle.json --policy search >/dev/null 2>"$tmp/err" || status=$?
if [[ $status != 1 ]]; then echo "FAIL: --policy search exit=$status"; exit 1; fi
grep -qF "new random seed" "$tmp/err"
# 런 방식: 스레드 수와 부른 폴더가 달라도 표, CSV, JSON, 따라가기가 글자까지 같다.
run="$PWD/Assets/Data/Run/trial-run.json"
for format in table csv json trace; do
  "$dotnet" "$lab" --run "$run" --games 60 --play auto,highest --format "$format" --threads 1 >"$tmp/one" 2>/dev/null
  (cd /tmp && "$dotnet" "$lab" --run "$run" --games 60 --play auto,highest --format "$format" --threads 8 >"$tmp/many" 2>/dev/null)
  diff "$tmp/one" "$tmp/many"
done

# 모험 방식: 스레드 수와 부른 폴더가 달라도 표와 JSON 이 글자까지 같고, 막히거나 오류 난 모험이 없다.
adventure="$PWD/Assets/Data/Adventure/chapter-1.json"
for format in table json; do
  "$dotnet" "$lab" --adventure "$adventure" --games 100 --route random,safe,elite --format "$format" --threads 1 >"$tmp/one" 2>/dev/null
  (cd /tmp && "$dotnet" "$lab" --adventure "$adventure" --games 100 --route random,safe,elite --format "$format" --threads 8 >"$tmp/many" 2>/dev/null)
  diff "$tmp/one" "$tmp/many"
done
"$dotnet" "$lab" --adventure "$adventure" --games 100 --route random,safe,elite 2>/dev/null | awk '$1 ~ /^(random|safe|elite)$/ && NF > 8 { n++; if ($7 != 0 || $8 != 0) { print "FAIL: " $0; exit 1 } } END { if (n != 3) { print "FAIL: adventure routes=" n; exit 1 } }'

# 시험 런의 판 파일은 적만 있다. 예시 판의 플레이어를 붙이면 BattleCli 의 엄격한 읽기로도 읽힌다.
cli="$PWD/Tools/BattleCli/bin/Debug/net10.0/BattleCli.dll"
"$dotnet" build Tools/BattleCli -v q >/dev/null
for battle in Assets/Data/Run/trial-*-battle.json; do
  python3 - "$battle" Assets/Data/Battle/sample-battle.json "$tmp/with-player.json" <<'PY'
import json, sys
# 판 파일은 글자 그대로 두고 맨 앞 { 뒤에 플레이어만 끼운다. 겹친 키 같은 것도 BattleCli 가 그대로 본다.
text = open(sys.argv[1], encoding="utf-8").read()
player = json.dumps(json.load(open(sys.argv[2], encoding="utf-8"))["player"])
at = text.index("{") + 1
open(sys.argv[3], "w", encoding="utf-8").write(text[:at] + '"player": ' + player + "," + text[at:])
PY
  "$dotnet" "$cli" --battle "$tmp/with-player.json" --seed 918273 | tail -n 1 | grep -F " BattleEnded "
done

echo "battlelab-check: ok"
