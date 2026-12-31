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

# 보스 판은 같은 행동을 넣으면 두 번 다 기준 로그와 같다.
boss=Assets/Data/Battle/boss-battle.json
boss_golden=Assets/Tests/EditMode/Battle/Golden/seed-918273-boss-actions.txt
for _ in 1 2; do
  "$dotnet" "$cli" --seed 918273 --battle "$boss" --actions basic,skill_cleave,basic,basic,basic,skill_cleave | diff "$boss_golden" -
done

# 타겟 판은 탭을 섞은 같은 행동을 넣으면 두 번 다 기준 로그와 같다.
target=Assets/Data/Battle/target-battle.json
target_golden=Assets/Tests/EditMode/Battle/Golden/seed-918273-target-actions.txt
for _ in 1 2; do
  "$dotnet" "$cli" --seed 918273 --battle "$target" \
    --actions basic@3,basic,skill_execute,skill_arrow@2,basic,basic@1,skill_execute | diff "$target_golden" -
done
"$dotnet" "$cli" --seed 918273 --battle "$target" >"$tmp/out"
tail -n 1 "$tmp/out" | grep -F "result=Win reason=EnemiesDefeated round=8"
"$dotnet" "$cli" --seed 918273 --battle "$boss" --actions basic@3,skill_cleave >"$tmp/out"
tail -n 1 "$tmp/out" | grep -F "result=Lose reason=PlayerDied round=8"

# 두 판의 플레이어는 같다.
player_json() { python3 -c 'import json, sys; print(json.dumps(json.load(open(sys.argv[1]))["player"], sort_keys=True))' "$1"; }
sample_player=$(player_json Assets/Data/Battle/sample-battle.json)
boss_player=$(player_json "$boss")
diff <(echo "$sample_player") <(echo "$boss_player")

# 자동전투가 고른 행동을 그대로 넣으면 고른 주체와 대상 규칙만 다르다.
"$dotnet" "$cli" --seed 918273 --battle "$boss" >"$tmp/auto"
tail -n 1 "$tmp/auto" | grep -F "result=Win reason=EnemiesDefeated round=11"
actions=$(sed -n -e 's/.* ActionChosen actor=0 action=BasicAttack .*/basic/p' \
  -e 's/.* ActionChosen actor=0 action=Skill skill=[0-9]*:\([^ ]*\) .*/\1/p' "$tmp/auto" | paste -sd, -)
"$dotnet" "$cli" --seed 918273 --battle "$boss" --actions "$actions" >"$tmp/manual"
without_chooser_and_rule() { sed -e 's/ by=.*//' -e 's/ rule=[A-Za-z]*//' "$1"; }
diff <(without_chooser_and_rule "$tmp/auto") <(without_chooser_and_rule "$tmp/manual")

stats='"stats":{"hp":300,"atk":40,"spd":8}'
energy='"energy":{"maxEnergy":3,"initialEnergy":2,"gainPerTurn":0,"gainPerBasicAttack":1}'
hero() { # player 의 나머지 필드
  echo "{\"sourceId\":\"player\",\"stats\":{\"hp\":1000,\"atk\":100,\"spd\":10}${1:+,$1}}"
}
player=$(hero "$energy")
enemy() { # slot [unitType] [stats]
  echo "{\"sourceId\":\"mon_slime_01\",\"unitType\":\"${2:-Normal}\",\"slotIndex\":$1,${3:-$stats}${4:+,$4}}"
}
battle() { # enemies [player] [speed]
  echo "{\"battleId\":\"t\",\"speed\":${3:-1},\"player\":${2:-$player},\"enemies\":$1}" >"$tmp/battle.json"
}
policy() { # skillPriority healThresholdPercent preferAoeWhenEnemies
  echo "{\"skillPriority\":\"$1\",\"healThresholdPercent\":$2,\"preferAoeWhenEnemies\":$3}"
}
config() { # maxEnemies maxRounds speedOptions spread [autoBattlePolicy]
  echo "{\"maxEnemies\":$1,\"maxRounds\":$2,\"speedOptions\":$3,\"temporaryDamageSpreadPercent\":$4,\"autoBattlePolicy\":${5:-$(policy HighestCost 50 3)}}" >"$tmp/config.json"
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
fails_config autoBattlePolicy 5 50 '[1]' 5 null
fails_config skillPriority 5 50 '[1]' 5 "$(policy Random 50 3)"
fails_config skillPriority 5 50 '[1]' 5 "$(policy HighestCost,LowestCost 50 3)"
fails_config healThresholdPercent 5 50 '[1]' 5 "$(policy HighestCost -1 3)"
fails_config healThresholdPercent 5 50 '[1]' 5 "$(policy HighestCost 101 3)"
fails_config preferAoeWhenEnemies 5 50 '[1]' 5 "$(policy HighestCost 50 0)"
fails_json autoBattlePolicy --config '{"maxEnemies":5,"maxRounds":50,"speedOptions":[1],"temporaryDamageSpreadPercent":5}'

fails_json maxRounds --config '{}'
fails_json battleId --battle '{}'
fails_json player --battle "{\"battleId\":\"t\",\"speed\":1,\"enemies\":$one}"
fails_json extraKey --battle "{\"battleId\":\"t\",\"speed\":1,\"player\":$player,\"enemies\":$one,\"extraKey\":1}"

# 에너지와 스킬 값
energies() { # maxEnergy initialEnergy gainPerTurn gainPerBasicAttack
  echo "\"energy\":{\"maxEnergy\":$1,\"initialEnergy\":$2,\"gainPerTurn\":$3,\"gainPerBasicAttack\":$4}"
}
skill() { # id cost targetType effect coefPercent
  echo "{\"id\":\"$1\",\"cost\":$2,\"targetType\":\"$3\",\"effect\":\"$4\",\"coefPercent\":$5}"
}
skills="\"skills\":[$(skill s 1 SingleEnemy Damage 100)]"
fails_skill() { local word=$1; shift; fails_battle "$word" "$one" "$(hero "$energy,\"skills\":[$(skill "$@")]")"; }

fails_battle maxEnergy "$one" "$(hero "$(energies -1 0 0 0)")"
fails_battle initialEnergy "$one" "$(hero "$(energies 3 -1 0 0)")"
fails_battle gainPerTurn "$one" "$(hero "$(energies 3 0 -1 0)")"
fails_battle gainPerBasicAttack "$one" "$(hero "$(energies 3 0 0 -1)")"
fails_battle initialEnergy "$one" "$(hero "$(energies 3 4 0 0)")"
fails_battle energy "$one" "$(hero)"
fails_battle energy "[$(enemy 0 Boss)]"
fails_battle energy "[$(enemy 0 Elite "$stats" "$skills")]"
fails_battle energy "[$(enemy 0 Normal "$stats" "$energy")]"
fails_battle energy "[$(enemy 0 Elite "$stats" "$energy")]"
fails_battle skills "[$(enemy 0 Normal "$stats" "$skills")]"
fails_battle skills "$one" "$(hero "$energy,\"skills\":null")"
fails_battle skills "$one" "$(hero "$energy,\"skills\":[null]")"
fails_skill id "" 1 SingleEnemy Damage 100
fails_skill cost s 0 SingleEnemy Damage 100
fails_skill coefPercent s 1 SingleEnemy Damage 0
fails_skill coefPercent s 1 SingleEnemy Damage 10001
fails_skill targetType s 1 Nobody Damage 100
fails_skill effect s 1 SingleEnemy Stun 100
fails_skill targetType s 1 SingleEnemy,AllEnemies Damage 100
fails_skill effect s 1 SingleEnemy Damage,Heal 100
fails_battle unitType "[$(enemy 0 Normal,Elite)]"
fails_skill id 'a b' 1 SingleEnemy Damage 100
fails_skill targetType s 1 Self Damage 100
fails_skill targetType s 1 SingleEnemy Heal 100
fails_skill targetType s 1 Attacker Damage 100
fails_skill targetType s 1 Attacker Heal 100

fails_skill id 'a\u0000b' 1 SingleEnemy Damage 100

# 행동 목록
fails "--actions is given twice" --seed 1 --actions unknown --actions basic
fails "--seed is given twice" --seed 1 --seed 2
fails "--actions needs a value" --seed 1 --actions
fails "--actions: action 2 is unknown: nope" --seed 1 --actions basic,nope
fails "--actions: action 2 is unknown: " --seed 1 --actions basic,,basic
fails "--actions: action 1 cannot be used: skill_cleave" --seed 918273 --actions skill_cleave
fails "--actions: action 2 cannot be used: skill_fireball" --seed 918273 --actions skill_fireball,skill_fireball
battle "[$(enemy 0 Normal '"stats":{"hp":1,"atk":1,"spd":1}')]"
fails "--actions: 2 actions left" --seed 1 --battle "$tmp/battle.json" --actions basic,basic,basic
# 타겟 지정
for action in basic@ basic@x basic@-1 basic@+1 basic@3@ @1; do
  fails "--actions: action 1 is unknown: $action" --seed 1 --actions "$action"
done
fails "--actions: action 1 cannot target: 0" --seed 1 --actions basic@0
fails "--actions: action 1 cannot target: 9" --seed 1 --actions basic@9
fails "--actions: action 1 cannot target: 9" --seed 1 --actions basic@3@9
battle "[$(enemy 0 Normal '"stats":{"hp":1,"atk":1,"spd":1}'),$(enemy 1)]"
fails "--actions: action 2 cannot target: 1" --seed 1 --battle "$tmp/battle.json" --actions basic,basic@1
fails_names() { # 오류에 있어야 할 id, 플레이어의 스킬 목록
  battle "$one" "$(hero "$energy,\"skills\":[$2]")"
  fails "--actions cannot name the skill: $1" --seed 1 --battle "$tmp/battle.json" --actions basic
}
fails_names s "$(skill s 1 SingleEnemy Damage 100),$(skill s 2 SingleEnemy Damage 100)"
fails_names basic "$(skill basic 1 SingleEnemy Damage 100)"
fails_names a,b "$(skill a,b 1 SingleEnemy Damage 100)"
fails_names a@b "$(skill a@b 1 SingleEnemy Damage 100)"

"$dotnet" test Tools/Battle.sln --no-build
