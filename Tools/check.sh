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
tail -n 1 "$tmp/out" | grep -F "result=Win reason=EnemiesDefeated round=6"
"$dotnet" "$cli" --seed 918273 --battle "$boss" --actions basic@3,skill_cleave >"$tmp/out"
tail -n 1 "$tmp/out" | grep -F "result=Win reason=EnemiesDefeated round=8"

# 스탯 판은 보정이 든 내역까지 두 번 다 기준 로그와 같다.
stat=Assets/Data/Battle/stat-battle.json
stat_golden=Assets/Tests/EditMode/Battle/Golden/seed-918273-stat-actions.txt
for _ in 1 2; do
  "$dotnet" "$cli" --seed 918273 --battle "$stat" --actions basic,skill_cleave,basic,skill_cleave | diff "$stat_golden" -
done
"$dotnet" "$cli" --seed 918273 --battle "$stat" >"$tmp/out"
tail -n 1 "$tmp/out" | grep -F "result=Win reason=EnemiesDefeated round=5"

# 피해 판은 빗나감, 치명타, 쉴드 흡수까지 두 번 다 기준 로그와 같다.
damage=Assets/Data/Battle/damage-battle.json
damage_golden=Assets/Tests/EditMode/Battle/Golden/seed-918273-damage-actions.txt
damage_actions=skill_fireball,basic,skill_smash,basic,basic,skill_fireball
for _ in 1 2; do
  "$dotnet" "$cli" --seed 918273 --battle "$damage" --actions "$damage_actions" | diff "$damage_golden" -
done
for word in " Miss " "crit=True" "absorbed=" " ShieldBroken "; do grep -qF -- "$word" "$damage_golden"; done
"$dotnet" "$cli" --seed 918273 --battle "$damage" >"$tmp/out"
tail -n 1 "$tmp/out" | grep -Fx "171 BattleEnded result=Win reason=EnemiesDefeated round=11"

# 스킬 판은 능동 스킬, 패시브, 펫, 회복, 쉴드까지 두 번 다 기준 로그와 같다.
skill_battle=Assets/Data/Battle/skill-battle.json
skill_golden=Assets/Tests/EditMode/Battle/Golden/seed-918273-skill-actions.txt
skill_actions=basic@3,skill_fireball,skill_heal,basic,basic,basic,basic,basic,skill_heal,basic,skill_cleave
for _ in 1 2; do
  "$dotnet" "$cli" --seed 918273 --battle "$skill_battle" --actions "$skill_actions" | diff "$skill_golden" -
done
"$dotnet" "$cli" --seed 918273 --skills Assets/Data/Battle/skills.json --battle "$skill_battle" --actions "$skill_actions" | diff "$skill_golden" -
"$dotnet" "$cli" --seed 918273 --skills Assets/Data/Battle/skills.json,Tools/BattleCli/CheckData/extra-skills.json --battle "$skill_battle" --actions "$skill_actions" | diff "$skill_golden" -
# 쉼표가 든 이름의 파일이 있으면 파일 하나로 읽는다.
cp Assets/Data/Battle/skills.json "$tmp/a,b.json"
"$dotnet" "$cli" --seed 918273 --skills "$tmp/a,b.json" --battle "$skill_battle" --actions "$skill_actions" | diff "$skill_golden" -
for word in "trigger=OnHitTaken" "trigger=OnKill" "trigger=OnHpBelow" "trigger=OnEveryNRounds" " Healed " " ShieldChanged " " StatChanged " " source=Companion:0 "; do grep -qF -- "$word" "$skill_golden"; done
"$dotnet" "$cli" --seed 918273 --battle "$skill_battle" >"$tmp/out"
tail -n 1 "$tmp/out" | grep -Fx "203 BattleEnded result=Win reason=EnemiesDefeated round=8"

# 상태 판은 지속 피해, 기절, 공격력 증감, 시한 쉴드와 정리까지 두 번 다 기준 로그와 같다.
status_battle=Assets/Data/Battle/status-battle.json
status_golden=Assets/Tests/EditMode/Battle/Golden/seed-918273-status-actions.txt
status_actions=skill_shield_bash,basic@2,basic@4,basic@3,basic@4
for _ in 1 2; do
  "$dotnet" "$cli" --seed 918273 --battle "$status_battle" --actions "$status_actions" | diff "$status_golden" -
done
"$dotnet" "$cli" --seed 918273 --statuses Assets/Data/Battle/statuses.json --battle "$status_battle" --actions "$status_actions" | diff "$status_golden" -
for word in ":status_burn stacks=1 " ":status_poison stacks=5 " ":status_stun stacks=1 " ":status_atk_mod stacks=1 " ":status_atk_down stacks=1 " " StatusTicked " " StatusExpired " \
  " ActionSkipped " "reason=Death" "reason=BattleEnd" "reason=ShieldBroken"; do grep -qF -- "$word" "$status_golden"; done
"$dotnet" "$cli" --seed 918273 --battle "$status_battle" >"$tmp/out"
tail -n 1 "$tmp/out" | grep -Fx "207 BattleEnded result=Win reason=EnemiesDefeated round=8"

# 데이터 파일이 쓰지 않는 옵션(필중, 방어 무시, 관통, 여러 번, True, 효과별 타겟, 생략한 maxStacks)도 읽은 대로 쓰인다.
options=Tools/BattleCli/CheckData/options
"$dotnet" "$cli" --seed 1 --skills "$options-skills.json" --battle "$options-battle.json" --actions sweep@4,pierce@4,pierce@4,pierce@4 | diff "$options-seed-1.txt" -
# 상태의 옵션(면역, Ignore 인 피해와 보정, 기본 지속 없음, 지속을 적은 StatMod, 만료되는 쉴드, 플레이어의 기절)도 같다.
status_options=Tools/BattleCli/CheckData/status-options
"$dotnet" "$cli" --seed 1 --statuses "$status_options-statuses.json" --skills "$status_options-skills.json" --battle "$status_options-battle.json" \
  --actions ward,rally@2,quake,rally,ward,rally | diff "$status_options-seed-1.txt" -

# 같은 판의 첫 화염구는 치명타를 100, 편차를 0 으로 두면 피해 156, 흡수 30, HP 374 다.
sed '1,/"critRate"/s/"critRate": 50/"critRate": 100/' "$damage" >"$tmp/battle.json"
sed 's/"variancePercent": 5/"variancePercent": 0/' Assets/Data/Battle/battle-config.json >"$tmp/config.json"
"$dotnet" "$cli" --seed 918273 --config "$tmp/config.json" --battle "$tmp/battle.json" --actions skill_fireball | grep -E ' (ShieldBroken|Damaged) ' | sed -n '1,2s/^[0-9]* //p' | diff - <(cat <<'EXAMPLE'
ShieldBroken actor=0 target=1
Damaged actor=0 target=1 kind=Skill skill=1:skill_fireball damage=156 crit=True absorbed=30 hpDamage=126 hp=374 steps=base:150,defense:100,bonus:104,crit:156 layers=Defense:66.7,Attacker:130,Target:80,Crit:150,Variance:100
EXAMPLE
)

# --stats 는 한 유닛의 스탯 17개와 내역만 적는다.
"$dotnet" "$cli" --seed 918273 --battle "$stat" --stats 0 | diff - <(cat <<'STATS'
stat 0 Hp final=1200 base=1000 flat=Equipment:200
stat 0 Atk final=195 base=100 flat=Equipment:30,Pet:20 percent=Equipment:10,Run:20
stat 0 Def final=56 base=50 percent=Equipment:12.5
stat 0 Spd final=7 base=10 flat=Run:-3
stat 0 CritRate final=25.5 base=5 flat=Equipment:12.5,Pet:8
stat 0 CritDmg final=150 base=150
stat 0 Dodge final=60 base=5 flat=Equipment:70 clamped=True
stat 0 Accuracy final=100 base=100
stat 0 EnergyMax final=4 base=3 flat=Talent:1
stat 0 EnergyGainPerTurn final=0 base=0
stat 0 EnergyGainPerBasic final=2 base=1 flat=Talent:1
stat 0 DmgDealt final=0 base=0
stat 0 DmgTaken final=0 base=0
stat 0 SkillDmg final=0 base=0
stat 0 BasicDmg final=0 base=0
stat 0 HealPower final=0 base=0
stat 0 ShieldPower final=0 base=0
STATS
)
"$dotnet" "$cli" --seed 918273 --battle "$stat" --stats 1 >"$tmp/out"
[[ $(wc -l <"$tmp/out") -eq 17 && $(grep -cE '^stat 1 [A-Za-z]+ final=([0-9]+) base=\1$' "$tmp/out") -eq 17 ]] || exit 1

# 숫자 표기가 다른 지역 설정에서도 같은 값을 읽고 적는다.
for locale in ar_EG.UTF-8 fa_IR.UTF-8 de_DE.UTF-8; do
  LC_ALL=$locale "$dotnet" "$cli" --seed 918273 | diff "$golden" -
  LC_ALL=$locale "$dotnet" "$cli" --seed 918273 --battle "$boss" --actions basic,skill_cleave,basic,basic,basic,skill_cleave | diff "$boss_golden" -
  LC_ALL=$locale "$dotnet" "$cli" --seed 918273 --battle "$target" \
    --actions basic@3,basic,skill_execute,skill_arrow@2,basic,basic@1,skill_execute | diff "$target_golden" -
  LC_ALL=$locale "$dotnet" "$cli" --seed 918273 --battle "$stat" --actions basic,skill_cleave,basic,skill_cleave | diff "$stat_golden" -
  LC_ALL=$locale "$dotnet" "$cli" --seed 918273 --battle "$damage" --actions "$damage_actions" | diff "$damage_golden" -
  LC_ALL=$locale "$dotnet" "$cli" --seed 918273 --battle "$skill_battle" --actions "$skill_actions" | diff "$skill_golden" -
  LC_ALL=$locale "$dotnet" "$cli" --seed 918273 --battle "$status_battle" --actions "$status_actions" | diff "$status_golden" -
done

# 음수, 소수 1자리, 가장 큰 정수를 적힌 그대로 읽는다.
sed -e '1,/"dmgTaken"/s/"dmgTaken": 0/"dmgTaken": -50/' -e '1,/"critRate"/s/"critRate": 5,/"critRate": 5.50,/' -e '1,/"hp"/s/"hp": 1000/"hp": 2147483647/' "$stat" >"$tmp/battle.json"
"$dotnet" "$cli" --seed 1 --battle "$tmp/battle.json" --stats 0 >"$tmp/out"
grep -Fx "stat 0 DmgTaken final=-50 base=-50" "$tmp/out"
grep -Fx "stat 0 CritRate final=26 base=5.5 flat=Equipment:12.5,Pet:8" "$tmp/out"
grep -Fx "stat 0 Hp final=2147483647 base=2147483647 flat=Equipment:200 clamped=True" "$tmp/out"

# 확장 스탯의 기본값은 모든 판에서 0 이다.
python3 - Assets/Data/Battle/*-battle.json <<'PY'
import json, sys
for path in sys.argv[1:]:
    battle = json.load(open(path))
    for unit in [battle["player"], *battle["enemies"]]:
        for stat in ("dmgDealt", "dmgTaken", "skillDmg", "basicDmg", "healPower", "shieldPower"):
            assert unit["stats"][stat] == 0, (path, unit["sourceId"], stat)
PY

# 두 판의 플레이어는 같다.
player_json() { python3 -c 'import json, sys; print(json.dumps(json.load(open(sys.argv[1]))["player"], sort_keys=True))' "$1"; }
sample_player=$(player_json Assets/Data/Battle/sample-battle.json)
boss_player=$(player_json "$boss")
diff <(echo "$sample_player") <(echo "$boss_player")

# 자동전투가 고른 행동을 그대로 넣으면 고른 주체와 대상 규칙만 다르다.
"$dotnet" "$cli" --seed 918273 --battle "$boss" >"$tmp/auto"
tail -n 1 "$tmp/auto" | grep -F "result=Win reason=EnemiesDefeated round=8"
actions=$(sed -n -e 's/.* ActionChosen actor=0 action=BasicAttack .*/basic/p' \
  -e 's/.* ActionChosen actor=0 action=Skill skill=[0-9]*:\([^ ]*\) .*/\1/p' "$tmp/auto" | paste -sd, -)
"$dotnet" "$cli" --seed 918273 --battle "$boss" --actions "$actions" >"$tmp/manual"
without_chooser_and_rule() { sed -e 's/ by=.*//' -e 's/ rule=[A-Za-z]*//' "$1"; }
diff <(without_chooser_and_rule "$tmp/auto") <(without_chooser_and_rule "$tmp/manual")

all_stats() { # hp atk spd [energyMax energyGainPerTurn energyGainPerBasic] [critRate 의 값]. 나머지는 예시 판의 첫 적과 같다
  python3 -c 'import json, sys
stats = json.load(open("Assets/Data/Battle/sample-battle.json"))["enemies"][0]["stats"]
print(json.dumps("stats") + ":{" + ",".join("%s:%s" % (json.dumps(k), dict(zip(("hp", "atk", "spd", "energyMax", "energyGainPerTurn", "energyGainPerBasic", "critRate"), sys.argv[1:])).get(k, v)) for k, v in stats.items()) + "}")' "$1" "$2" "$3" "${4:-0}" "${5:-0}" "${6:-0}" "${7:-0}"
}
stats=$(all_stats 300 40 8)
energy='"initialEnergy":2'
hero() { # player 의 나머지 필드 [스탯]
  echo "{\"sourceId\":\"player\",${2:-$(all_stats 1000 100 10 3 0 1)}${1:+,$1}}"
}
player=$(hero "$energy")
enemy() { # slot [unitType] [stats]
  echo "{\"sourceId\":\"mon_slime_01\",\"unitType\":\"${2:-Normal}\",\"slotIndex\":$1,${3:-$stats}${4:+,$4}}"
}
battle() { # enemies [player] [speed]
  echo "{\"battleId\":\"t\",\"speed\":${3:-1},\"player\":${2:-$player},\"enemies\":$1}" >"$tmp/battle.json"
}
policy() { # skillPriority healThresholdPercent preferAoeWhenEnemies [energyUse] [healFirst]
  echo "{\"skillPriority\":\"$1\",\"healThresholdPercent\":$2,\"preferAoeWhenEnemies\":$3,\"energyUse\":\"${4:-Immediate}\",\"healFirst\":${5:-false}}"
}
limits=$(python3 -c 'import json; print(json.dumps(json.load(open("Assets/Data/Battle/battle-config.json"))["statLimits"]))')
damage_values() { # defenseConstant minDamage variancePercent
  echo "{\"defenseConstant\":$1,\"minDamage\":$2,\"variancePercent\":$3}"
}
config() { # maxEnemies maxRounds speedOptions variancePercent [autoBattlePolicy] [statLimits] [damage]
  echo "{\"maxEnemies\":$1,\"maxRounds\":$2,\"speedOptions\":$3,\"damage\":${7:-$(damage_values 100 1 "$4")},\"autoBattlePolicy\":${5:-$(policy HighestCost 50 3)},\"statLimits\":${6:-$limits}}" >"$tmp/config.json"
}

# 슬라임 5마리는 7라운드에 진다.
battle "[$(enemy 0),$(enemy 1),$(enemy 2),$(enemy 3),$(enemy 4)]"
"$dotnet" "$cli" --seed 918273 --battle "$tmp/battle.json" >"$tmp/out"
tail -n 1 "$tmp/out" | grep -F "result=Lose reason=PlayerDied round=7"

# 피해 설정의 세 값은 소수까지 그대로 쓰인다.
config 5 50 '[1]' 5 "" "" "$(damage_values 12.5 99 0.5)"
"$dotnet" "$cli" --seed 918273 --config "$tmp/config.json" --actions skill_fireball >"$tmp/out"
sed -n '/^6 /p' "$tmp/out" | grep -F "damage=99 " | grep -F "layers=Defense:38.5," | grep -F "Variance:100.4"

# 잘못된 입력은 종료 코드 1, 표준 출력 없음, 표준 오류 한 줄이다.
# 여덟 개씩 함께 돌린다. 다음 경우가 입력 파일을 고쳐 쓰므로 경우마다 사본을 준다.
cases=0
fails() { # 오류에 있어야 할 말, CLI 인자...
  local dir="$tmp/case$cases" from="$tmp/" to="$tmp/case$cases/"
  mkdir "$dir"
  if compgen -G "$tmp/*.json" >/dev/null; then cp "$tmp"/*.json "$dir"; fi
  one_fails "$dir" "${@//$from/$to}" >"$dir/result" &
  cases=$((cases + 1))
  if ((cases % 8 == 0)); then wait; fi
}
one_fails() { # 폴더, 오류에 있어야 할 말, CLI 인자...
  local dir=$1 word=$2 status=0
  shift 2
  "$dotnet" "$cli" "$@" >"$dir/out" 2>"$dir/err" || status=$?
  if [[ $status != 1 || -s "$dir/out" || $(wc -l <"$dir/err") -ne 1 ]] || ! grep -qF -- "$word" "$dir/err"; then
    echo "FAIL: $* (exit=$status, expected '$word') $(cat "$dir/out" "$dir/err")"
  else
    echo "ok: $(cat "$dir/err")"
  fi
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
fails_battle "base Hp" "[$(enemy 0 Normal "$(all_stats 0 1 1)")]"
fails_battle "base Atk" "[$(enemy 0 Normal "$(all_stats 1 0 1)")]"
fails_battle "base Spd" "[$(enemy 0 Normal "$(all_stats 1 1 0)")]"
fails_battle unitType "[$(enemy 0 Player)]"
fails_battle player "$one" null
fails_battle enemies null
fails_battle enemies "[null]"
fails_battle speed "$one" "$player" 4
fails_battle initialShield "$one" "$(hero "$energy,\"initialShield\":60")"
fails_config speedOptions 5 50 '[]' 5
fails_config maxRounds 5 0 '[1]' 5
fails_config maxEnemies 0 50 '[1]' 5
fails_config variancePercent 5 50 '[1]' -1
fails_config variancePercent 5 50 '[1]' 100.1
fails_config "one decimal place: 2.55 Path: \$.damage.variancePercent" 5 50 '[1]' 2.55
fails_config defenseConstant 5 50 '[1]' 5 "" "" "$(damage_values 0 1 5)"
fails_config minDamage 5 50 '[1]' 5 "" "" "$(damage_values 100 0 5)"
fails_config "damage is null" 5 50 '[1]' 5 "" "" null
fails_config defenseConstant 5 50 '[1]' 5 "" "" '{"minDamage":1,"variancePercent":5}'
fails_config minDamage 5 50 '[1]' 5 "" "" '{"defenseConstant":100,"variancePercent":5}'
fails_config variancePercent 5 50 '[1]' 5 "" "" '{"defenseConstant":100,"minDamage":1}'
fails_config elementEnabled 5 50 '[1]' 5 "" "" '{"defenseConstant":100,"minDamage":1,"variancePercent":5,"elementEnabled":false}'
fails_config autoBattlePolicy 5 50 '[1]' 5 null
fails_config skillPriority 5 50 '[1]' 5 "$(policy Random 50 3)"
fails_config skillPriority 5 50 '[1]' 5 "$(policy HighestCost,LowestCost 50 3)"
fails_config healThresholdPercent 5 50 '[1]' 5 "$(policy HighestCost -1 3)"
fails_config healThresholdPercent 5 50 '[1]' 5 "$(policy HighestCost 101 3)"
fails_config preferAoeWhenEnemies 5 50 '[1]' 5 "$(policy HighestCost 50 0)"
fails_config energyUse 5 50 '[1]' 5 "$(policy HighestCost 50 3 Later)"
fails_config healFirst 5 50 '[1]' 5 "$(policy HighestCost 50 3 Immediate 1)"
fails_config healFirst 5 50 '[1]' 5 '{"skillPriority":"HighestCost","healThresholdPercent":50,"preferAoeWhenEnemies":3,"energyUse":"Immediate"}'
fails_json autoBattlePolicy --config '{"maxEnemies":5,"maxRounds":50,"speedOptions":[1],"damage":{"defenseConstant":100,"minDamage":1,"variancePercent":5}}'

fails_json maxRounds --config '{}'
fails_json damage --config "{\"maxEnemies\":5,\"maxRounds\":50,\"speedOptions\":[1],\"autoBattlePolicy\":$(policy HighestCost 50 3),\"statLimits\":$limits}"
fails_json temporaryDamageSpreadPercent --config '{"temporaryDamageSpreadPercent":5}'
fails_json battleId --battle '{}'
fails_json player --battle "{\"battleId\":\"t\",\"speed\":1,\"enemies\":$one}"
fails_json extraKey --battle "{\"battleId\":\"t\",\"speed\":1,\"player\":$player,\"enemies\":$one,\"extraKey\":1}"

# 에너지와 스킬 값
energies() { # maxEnergy initialEnergy gainPerTurn gainPerBasicAttack
  hero "\"initialEnergy\":$2" "$(all_stats 1000 100 10 "$1" "$3" "$4")"
}
own() { # id source
  echo "{\"id\":\"$1\",\"source\":\"$2\"}"
}
skills="\"skills\":[$(own skill_smash Monster)]"

fails_battle EnergyMax "$one" "$(energies -1 0 0 0)"
fails_battle initialEnergy "$one" "$(energies 3 -1 0 0)"
fails_battle EnergyGainPerTurn "$one" "$(energies 3 0 -1 0)"
fails_battle EnergyGainPerBasic "$one" "$(energies 3 0 0 -1)"
fails_battle initialEnergy "$one" "$(energies 3 4 0 0)"
fails_battle initialEnergy "$one" "$(hero)"
fails_battle initialEnergy "[$(enemy 0 Boss)]"
fails_battle initialEnergy "[$(enemy 0 Elite "$stats" "$skills")]"
fails_battle initialEnergy "[$(enemy 0 Normal "$stats" "$energy")]"
fails_battle initialEnergy "[$(enemy 0 Elite "$stats" "$energy")]"
fails_battle EnergyMax "[$(enemy 0 Normal "$(all_stats 1 1 1 3 0 0)")]"
fails_battle EnergyGainPerTurn "[$(enemy 0 Normal "$(all_stats 1 1 1 0 1 0)")]"
fails_battle EnergyGainPerBasic "[$(enemy 0 Normal "$(all_stats 1 1 1 0 0 1)")]"
fails_battle skills "[$(enemy 0 Normal "$stats" "$skills")]"
fails_battle skills "$one" "$(hero "$energy,\"skills\":null")"
fails_battle skills "$one" "$(hero "$energy,\"skills\":[null]")"
fails_battle unitType "[$(enemy 0 Normal,Elite)]"
fails_own() { local word=$1; shift; fails_battle "$word" "$one" "$(hero "$energy,\"skills\":[$1]")"; }
fails_own "unknown skill: nope" "$(own nope Run)"
fails_own "skill source is unknown: Shop" "$(own skill_smash Shop)"
fails_own "source cannot be Talent" "$(own skill_smash Talent)"
fails_own "cannot be Pet for Player" "$(own pet_freya_battle Pet)"
fails_own "3 active skills from Character" "$(own skill_smash Character),$(own skill_heal Character),$(own skill_cleave Character)"
fails_own "2 active skills from Weapon" "$(own skill_smash Weapon),$(own skill_heal Weapon)"
fails_own "5 active skills" "$(own skill_smash Run),$(own skill_heal Run),$(own skill_cleave Run),$(own skill_arrow Run),$(own skill_execute Run)"
fails_companion() { # 오류에 있어야 할 말, 동반자
  fails_json "$1" --battle "{\"battleId\":\"t\",\"speed\":1,\"player\":$player,\"enemies\":$one,\"companions\":[$2]}"
}
fails_companion "unknown skill: nope" '{"slot":0,"petId":"p","skills":["nope"]}'
fails_companion "trigger of skill_smash must be OnEveryNRounds" '{"slot":0,"petId":"p","skills":["skill_smash"]}'
fails_companion "unknown skill: " '{"slot":0,"petId":"p","skills":[null]}'
fails_companion "companion skills" '{"slot":0,"petId":"p","skills":null}'
fails_companion "null value" null

# 스킬 정의 파일
change_skill() { # 스킬 id, 스킬 s 를 바꾸는 파이썬
  python3 -c 'import json, sys
skills = json.load(open("Assets/Data/Battle/skills.json")); s = next(s for s in skills if s["id"] == sys.argv[1]); e = s["effects"]; exec(sys.argv[2]); print(json.dumps(skills))' "$1" "$2" >"$tmp/skills.json"
}
fails_def() { # 오류에 있어야 할 말, 스킬 id, 바꾸는 파이썬
  change_skill "$2" "$3"
  fails "$1" --seed 1 --skills "$tmp/skills.json"
}
fails missing.json --seed 1 --skills "$tmp/missing.json"
for text in '' '[' null '[null]' '{}'; do
  echo "$text" >"$tmp/skills.json"
  fails skills --seed 1 --skills "$tmp/skills.json"
  fails skills --seed 1 --skills "$tmp/skills.json" --stats 0
done
fails_def "$tmp/skills.json: skills has a null value" skill_smash 'skills.append(None)'
fails_def "skill skill_smash is defined twice" skill_smash 'skills.append(s)'
fails_def "skill skill_smash: name is missing" skill_smash 's["name"] = None'
# 스킬 파일 여러 개는 쉼표로 잇고, 파일을 건너 id 가 겹치면 거절한다.
fails "skill skill_smash is defined twice" --seed 1 --skills Assets/Data/Battle/skills.json,Assets/Data/Battle/skills.json
fails "status status_burn is defined twice" --seed 1 --statuses Assets/Data/Battle/statuses.json,Assets/Data/Battle/statuses.json
fails_def "skill a b: id" skill_smash 's["id"] = "a b"'
fails_def "skill skill_smash: kind of OnSelect must be Active" skill_smash 's["kind"] = "Passive"'
fails_def "kind of OnHitTaken must be Passive" passive_counter 's["kind"] = "Active"'
fails_def "trigger is unknown: OnDance" passive_counter 's["trigger"] = "OnDance"'
fails_def "targetType is unknown: Nobody" skill_smash 's["targetType"] = "Nobody"'
fails_def "targetType is unknown: SingleEnemy,AllEnemies" skill_smash 's["targetType"] = "SingleEnemy,AllEnemies"'
fails_def "cost" skill_smash 's["cost"] = 0'
fails_def "cooldownTurns is not supported" skill_smash 's["cooldownTurns"] = 1'
fails_def "cooldownTurns is not supported" skill_smash 's["cooldownTurns"] = -1'
fails_def "maxTriggersPerTurn of OnHpBelow must be 1" passive_last_stand 's["maxTriggersPerTurn"] = 2'
fails_def "triggerParam is required" passive_last_stand 's["triggerParam"] = None'
fails_def "triggerParam is not allowed" passive_counter 's["triggerParam"] = 1'
fails_def "effects is null" skill_smash 's["effects"] = None'
fails_def "effects is empty" skill_smash 's["effects"] = []'
fails_def "effects[0]: the effect is null" skill_smash 's["effects"] = [None]'
fails_def "skill skill_fireball: effects[1]: chance" skill_fireball 'e[1]["chance"] = 101'
fails_def "effects[0]: type is unknown: Stun" skill_smash 'e[0]["type"] = "Stun"'
for type in ExtraBasicAttack Dispel Summon; do fails_def "effects[0]: $type is not supported yet" skill_smash "e[0] = {'type': '$type'}"; done
fails_def "Damage needs coefPercent" skill_smash 'del e[0]["coefPercent"]'
fails_def "Damage does not use maxHpPercent" skill_smash 'e[0]["maxHpPercent"] = 10'
fails_def "one of coefPercent and maxHpPercent" skill_heal 'e[0]["maxHpPercent"] = 10'
fails_def "damageKind is unknown: Fire" skill_smash 'e[0]["damageKind"] = "Fire"'
fails_def "damageKind" skill_smash 'e[0]["damageKind"] = "Dot"'
fails_def "flatDamage" skill_smash 'e[0]["damageOptions"] = {"flatDamage": 10}'
fails_def "durationTurns must be 1 or more" passive_last_stand 'e[0]["durationTurns"] = 0'
fails_def "durationTurns must be 1 or more" pet_freya_battle 'e[1]["durationTurns"] = 0'
fails_def "Damage does not use durationTurns" skill_smash 'e[0]["durationTurns"] = 2'
fails_def "value of statModifier times maxStacks is too large" pet_freya_battle 'e[1]["maxStacks"] = 2147483647'
fails_def "StatMod needs statModifier" pet_freya_battle 'del e[1]["statModifier"]'
fails_def "modifier kind of SkillDmg must be Flat" pet_freya_battle 'e[1]["statModifier"]["kind"] = "Percent"'
fails_def "EnergyMod needs energyAmount" passive_kill_energy 'del e[0]["energyAmount"]'
fails_def "statusId" skill_fireball 'del e[1]["statusId"]'
fails_def "skill skill_fireball: effects[1]: statusId is unknown: status_none" skill_fireball 'e[1]["statusId"] = "status_none"'
fails_def "stacks of status_burn must be between 1 and 1" skill_fireball 'e[1]["stacks"] = 2'
fails_def "stacks of status_poison must be between 1 and 5" skill_venom 'e[1]["stacks"] = 6'
fails_def "durationTurns must be 1 or more" skill_fireball 'e[1]["durationTurns"] = 0'
fails_def "skill skill_smash: effects[0]: targetType of Damage cannot be Self" skill_smash 's["targetType"] = "Self"'
fails_def "targetType Attacker is only for OnHitTaken" skill_smash 's["targetType"] = "Attacker"'
fails_def "levelTable 1 has another coefPercent" skill_smash 's["levelTable"]["1"]["coefPercent"] = 131'
fails_def "levelTable 1 has another maxHpPercent" passive_opening_shield 's["levelTable"]["1"]["maxHpPercent"] = 7'
fails_def "levelTable 1 has another chance" passive_counter 's["levelTable"]["1"]["chance"] = 29'
fails_def "coefPercent must be greater than 0" skill_smash 's["levelTable"]["2"] = {"coefPercent": -5}'
fails_def "value of statModifier cannot be 0" pet_freya_battle 'e[1]["statModifier"]["value"] = 0'
fails_def "one decimal place: 1.25" skill_smash 'e[0]["coefPercent"] = 1.25'
fails_def "extraKey" skill_smash 's["extraKey"] = 1'
fails_def "name" skill_smash 'del s["name"]'

# 상태 정의 파일
change_status() { # 상태 id, 상태 s 를 바꾸는 파이썬
  python3 -c 'import json, sys
statuses = json.load(open("Assets/Data/Battle/statuses.json")); s = next(s for s in statuses if s["id"] == sys.argv[1]); exec(sys.argv[2]); print(json.dumps(statuses))' "$1" "$2" >"$tmp/statuses.json"
}
fails_status() { # 오류에 있어야 할 말, 상태 id, 바꾸는 파이썬
  change_status "$2" "$3"
  fails "$1" --seed 1 --statuses "$tmp/statuses.json"
}
fails missing.json --seed 1 --statuses "$tmp/missing.json"
for text in '' '[' null '[null]' '{}'; do
  echo "$text" >"$tmp/statuses.json"
  fails "$tmp/statuses.json" --seed 1 --statuses "$tmp/statuses.json"
  fails "$tmp/statuses.json" --seed 1 --statuses "$tmp/statuses.json" --stats 0
done
echo '[]' >"$tmp/statuses.json"
fails "statusId is unknown: status_burn" --seed 1 --statuses "$tmp/statuses.json"
fails_status "status status_burn is defined twice" status_burn 'statuses.append(s)'
fails_status "status a b: id" status_burn 's["id"] = "a b"'
for name in status_shield status_stat_mod; do fails_status "status $name: id is reserved" status_burn "s['id'] = '$name'"; done
fails_status "category is unknown: Magic" status_burn 's["category"] = "Magic"'
for name in Shield Special; do fails_status "status status_burn: category cannot be $name" status_burn "s['category'] = '$name'"; done
fails_status "refreshMode is unknown: Replace" status_burn 's["refreshMode"] = "Replace"'
fails_status "refreshMode of Control must be Ignore" status_stun 's["refreshMode"] = "Refresh"'
fails_status "maxStacks must be 1 or more" status_poison 's["maxStacks"] = 0'
fails_status "maxStacks of Refresh must be 1" status_burn 's["maxStacks"] = 2'
fails_status "defaultDurationTurns must be 1 or more" status_burn 's["defaultDurationTurns"] = 0'
fails_status "tickCoefPercent is required for Dot" status_burn 's["tickCoefPercent"] = None'
fails_status "tickCoefPercent is not allowed for Control" status_stun 's["tickCoefPercent"] = 10'
fails_status "coefPercent must be" status_burn 's["tickCoefPercent"] = 0'
fails_status "coefPercent must be" status_poison 's["tickCoefPercent"] = 5000'
fails_status "one decimal place: 10.25" status_poison 's["tickCoefPercent"] = 10.25'
fails_status "controlType is required for Control" status_stun 's["controlType"] = None'
fails_status "controlType is unknown: Sleep" status_stun 's["controlType"] = "Sleep"'
for name in FailChance Freeze; do fails_status "controlType $name is not supported yet" status_stun "s['controlType'] = '$name'"; done
fails_status "statModifier is required for StatMod" status_atk_mod 's["statModifier"] = None'
fails_status "statModifier is not allowed for Dot" status_burn 's["statModifier"] = {"stat": "Atk", "kind": "Percent", "value": 20}'
fails_status "value of statModifier cannot be 0" status_atk_mod 's["statModifier"]["value"] = 0'
fails_status "modifier stat is unknown: Luck" status_atk_mod 's["statModifier"]["stat"] = "Luck"'
fails_status "modifier kind of CritRate must be Flat" status_atk_mod 's["statModifier"]["stat"] = "CritRate"'
for field in failChance thawPerTurn healTakenPercent; do fails_status "$field is not supported yet" status_burn "s['$field'] = 20"; done
fails_status "targetFilter is not supported yet" status_burn 's["targetFilter"] = "Taunt"'
fails_status "a removedBy with values is not supported yet" status_burn 's["removedBy"] = ["status_burn"]'
fails_status "extraKey" status_burn 's["extraKey"] = 1'
fails_status "isDebuff" status_burn 'del s["isDebuff"]'
fails_battle "immuneCategories can only have Dot, Control and StatMod" "$one" "$(hero "$energy,\"immuneCategories\":[\"Shield\"]")"
fails_battle "immuneCategories can only have Dot, Control and StatMod" "[$(enemy 0 Normal "$stats" '"immuneCategories":["Special"]')]"
fails_battle "immuneCategories has a duplicate" "$one" "$(hero "$energy,\"immuneCategories\":[\"Dot\",\"Dot\"]")"
fails_battle "Magic" "$one" "$(hero "$energy,\"immuneCategories\":[\"Magic\"]")"
fails_battle "immuneCategories" "$one" "$(hero "$energy,\"immuneCategories\":null")"

# 적지 않은 값은 기본값과 같다.
change_status status_burn '
for s in statuses:
    for key in ("tickCoefPercent", "controlType", "statModifier", "dispellable", "iconKey", "removedBy"):
        if key in s and s[key] in (None, True, []): del s[key]
    if s.get("maxStacks") == 1: del s["maxStacks"]'
"$dotnet" "$cli" --seed 918273 --statuses "$tmp/statuses.json" --battle "$status_battle" --actions "$status_actions" | diff "$status_golden" -
change_skill skill_smash '
for s in skills:
    for key in ("chance", "maxTriggersPerTurn"):
        if s[key] == {"chance": 100, "maxTriggersPerTurn": 1}[key]: del s[key]
    for key in ("cooldownTurns", "levelTable", "vfxKey"): s.pop(key, None)
    for e in s["effects"]:
        for key in ("hits", "damageKind", "stacks", "durationTurns"): e.pop(key, None)'
"$dotnet" "$cli" --seed 918273 --skills "$tmp/skills.json" --battle "$skill_battle" --actions "$skill_actions" | diff "$skill_golden" -

# 스탯
stats_without() { python3 -c 'import json, sys; s = json.loads("{" + sys.argv[1] + "}"); del s["stats"][sys.argv[2]]; print(json.dumps(s)[1:-1])' "$stats" "$1"; }
fails_battle "stats has no critRate" "[$(enemy 0 Normal "$(stats_without critRate)")]"
fails_battle "stats has an unknown stat: luck" "[$(enemy 0 Normal "${stats%\}},\"luck\":1}")]"
fails_battle "stats.hp" "[$(enemy 0 Normal "${stats%\}},\"hp\":1}")]"
fails_battle "one decimal place: 0.25 Path: \$.enemies[0].stats.critRate" "[$(enemy 0 Normal "$(all_stats 1 1 1 0 0 0 0.25)")]"
fails_battle "one decimal place" "[$(enemy 0 Normal "$(all_stats 100.00000000000000000000000000001 1 1)")]"
fails_battle "one decimal place" "[$(enemy 0 Normal "$(all_stats 1e28 1 1)")]"
fails_battle "too large: 2147483648 Path: \$.enemies[0].stats.hp" "[$(enemy 0 Normal "$(all_stats 2147483648 1 1)")]"
fails_battle "too large" "[$(enemy 0 Normal "$(all_stats -99999999999999999999999999999999 1 1)")]"
fails_battle "base CritRate is out of range: 100.1" "[$(enemy 0 Normal "$(all_stats 1 1 1 0 0 0 100.1)")]"
modifier() { # stat kind value source
  echo "{\"stat\":\"$1\",\"kind\":\"$2\",\"value\":$3,\"source\":\"$4\",\"sourceId\":1}"
}
fails_modifier() { local word=$1; shift; fails_battle "$word" "$one" "$(hero "$energy,\"modifiers\":[$(modifier "$@")]")"; }
fails_modifier "modifier stat is unknown: Luck" Luck Flat 1 Equipment
fails_modifier "modifier kind is unknown: Times" Atk Times 1 Equipment
fails_modifier "modifier source is unknown: Shop" Atk Flat 1 Shop
fails_modifier "modifier source cannot be Buff" Atk Flat 1 Buff
fails_modifier "modifier kind of CritRate must be Flat" CritRate Percent 10 Equipment
fails_modifier "one decimal place: 0.25 Path: \$.player.modifiers[0].value" Atk Percent 0.25 Equipment
fails_battle modifiers "$one" "$(hero "$energy,\"modifiers\":null")"
fails_battle modifiers "$one" "$(hero "$energy,\"modifiers\":[null]")"
changed_limits() { python3 -c 'import json, sys; l = json.loads(sys.argv[1]); exec(sys.argv[2]); print(json.dumps(l))' "$limits" "$1"; }
fails_limits() { fails_config "$1" 5 50 '[1]' 5 "" "$(changed_limits "$2")"; }
fails_config statLimits 5 50 '[1]' 5 "" null
fails_limits "statLimits has no dodge" 'del l["dodge"]'
fails_limits "statLimits has an unknown stat: luck" 'l["luck"] = {"min": 0, "max": 1}'
fails_limits "null value: Dodge" 'l["dodge"] = None'
fails_limits max 'del l["dodge"]["max"]'
fails_limits "min of Dodge is greater than max" 'l["dodge"]["min"] = 61'
fails_limits "min of Def must be 1 or more" 'l["def"]["min"] = 0'
fails_json statLimits --config "{\"maxEnemies\":5,\"maxRounds\":50,\"speedOptions\":[1],\"damage\":$(damage_values 100 1 5),\"autoBattlePolicy\":$(policy HighestCost 50 3)}"
fails "--stats has no unit: 9" --seed 1 --stats 9
fails "--stats is not an int: x" --seed 1 --stats x
fails "cannot be used with --actions" --seed 1 --stats 0 --actions basic

# 빈 보정 목록은 보정을 적지 않은 것과 같다.
battle "$one" "$(hero "$energy")"
"$dotnet" "$cli" --seed 1 --battle "$tmp/battle.json" >"$tmp/out"
battle "$one" "$(hero "$energy,\"modifiers\":[]")"
"$dotnet" "$cli" --seed 1 --battle "$tmp/battle.json" | diff "$tmp/out" -

# 행동 목록
fails "--actions is given twice" --seed 1 --actions unknown --actions basic
fails "--seed is given twice" --seed 1 --seed 2
fails "--actions needs a value" --seed 1 --actions
fails "--actions: action 2 is unknown: nope" --seed 1 --actions basic,nope
fails "--actions: action 2 is unknown: " --seed 1 --actions basic,,basic
fails "--actions: action 1 cannot be used: skill_cleave" --seed 918273 --actions skill_cleave
fails "--actions: action 2 cannot be used: skill_fireball" --seed 918273 --actions skill_fireball,skill_fireball
battle "[$(enemy 0 Normal "$(all_stats 1 1 1)")]"
fails "--actions: 2 actions left" --seed 1 --battle "$tmp/battle.json" --actions basic,basic,basic
# 타겟 지정
for action in basic@ basic@x basic@-1 basic@+1 basic@3@ @1; do
  fails "--actions: action 1 is unknown: $action" --seed 1 --actions "$action"
done
fails "--actions: action 1 cannot target: 0" --seed 1 --actions basic@0
fails "--actions: action 1 cannot target: 9" --seed 1 --actions basic@9
fails "--actions: action 1 cannot target: 9" --seed 1 --actions basic@3@9
battle "[$(enemy 0 Normal "$(all_stats 1 1 1)"),$(enemy 1)]"
fails "--actions: action 2 cannot target: 1" --seed 1 --battle "$tmp/battle.json" --actions basic,basic@1
fails_names() { # 강타의 새 id
  change_skill skill_smash "s['id'] = '$1'"
  battle "$one" "$(hero "$energy,\"skills\":[$(own "$1" Run)]")"
  fails "--actions cannot name the skill: $1" --seed 1 --skills "$tmp/skills.json" --battle "$tmp/battle.json" --actions basic
}
fails_names basic
fails_names a,b
fails_names a@b
fails "--actions: action 1 is unknown: passive_counter" --seed 1 --battle "$skill_battle" --actions passive_counter
# 같은 스킬 둘은 자동전투로만 돌릴 수 있다.
battle "$one" "$(hero "$energy,\"skills\":[$(own skill_smash Character),$(own skill_smash Run)]")"
"$dotnet" "$cli" --seed 1 --battle "$tmp/battle.json" >"$tmp/out"
grep -F "skill 0 1:skill_smash source=Run slot=1" "$tmp/out"
fails "--actions cannot name the skill: skill_smash" --seed 1 --battle "$tmp/battle.json" --actions basic
# 런의 판 파일은 적만 있어 BattleCli 로 돌리지 않고 런 도구로 가리킨다.
fails "has no player; a run battle file holds only enemies, so run it with BattleLab --run" --seed 1 --battle Assets/Data/Run/trial-1-battle.json

# 잘못된 입력의 결과를 모은다.
wait
for ((i = 0; i < cases; i++)); do cat "$tmp/case$i/result"; done >"$tmp/results"
cat "$tmp/results"
if [[ $(grep -c '^ok: ' "$tmp/results") -ne $cases ]]; then exit 1; fi

"$dotnet" test Tools/Battle.sln --no-build
