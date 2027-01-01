#!/usr/bin/env bash
# 유니티 없이 저장 규칙을 빌드하고 테스트한 뒤, 저장 파일이 일반 JSON 도구로도 읽히는지 본다.
set -euo pipefail

cd "$(dirname "$0")/.."

dotnet=dotnet
command -v dotnet >/dev/null || dotnet="$HOME/.dotnet/dotnet"

"$dotnet" build Tools/Save.sln
"$dotnet" test Tools/Save.sln --no-build

# 얼려 둔 버전 1 저장 파일은 다른 JSON 읽기로도 읽히고, 주석이 없고, 형식 이름과 버전이 맨 위에 있다.
python3 - Assets/Tests/EditMode/Save/Fixtures/save-v1.json <<'PY'
import json, sys
path = sys.argv[1]
text = open(path, encoding="utf-8").read()
save = json.loads(text)
assert list(save)[:2] == ["format", "version"], list(save)
assert save["format"] == "dungeongo2-save" and save["version"] == 1, save
for word in ("//", "/*", "_comment"):
    assert word not in text, word
assert not text.startswith("\ufeff")
PY

echo "save-check: ok"
