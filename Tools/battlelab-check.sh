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
  "$dotnet" "$lab" "${battles[@]}" --games 200 --policy auto,save,random --format "$format" --threads 1 >"$tmp/one" 2>/dev/null
  (cd /tmp && "$dotnet" "$lab" "${battles[@]}" --games 200 --policy auto,save,random --format "$format" --threads 8 >"$tmp/many" 2>/dev/null)
  diff "$tmp/one" "$tmp/many"
done

# 자동전투 한 판은 BattleCli 와 같은 결과다.
"$dotnet" "$lab" --battle Assets/Data/Battle/boss-battle.json --seed 918273 --games 1 --format csv 2>/dev/null | sed -n 2p \
  | grep -Fx "boss-battle,auto,918273,Win,EnemiesDefeated,15,249,1000,0,0,"

# 탐색은 공개된 창구로는 미래 난수를 보지 않고 만들 수 없어 거절한다.
status=0
"$dotnet" "$lab" --battle Assets/Data/Battle/boss-battle.json --policy search >/dev/null 2>"$tmp/err" || status=$?
if [[ $status != 1 ]]; then echo "FAIL: --policy search exit=$status"; exit 1; fi
grep -qF "new random seed" "$tmp/err"
echo "battlelab-check: ok"
