#!/usr/bin/env bash
# 유니티 없이 저장 규칙을 빌드하고 테스트한 뒤, 저장 파일이 일반 JSON 도구로도 읽히는지 본다.
set -euo pipefail

cd "$(dirname "$0")/.."

dotnet=dotnet
command -v dotnet >/dev/null || dotnet="$HOME/.dotnet/dotnet"

"$dotnet" build Tools/Save.sln
"$dotnet" test Tools/Save.sln --no-build

# 얼려 둔 저장 파일(버전 1, 버전 2 의 시험 런과 모험, 버전 3 의 도전 중인 모험과 이긴 모험)은 다른 JSON 읽기로도 읽히고, 주석이 없고, 형식 이름과 버전이 맨 위에 있다.
python3 - Assets/Tests/EditMode/Save/Fixtures <<'PY'
import json, os, sys
folder = sys.argv[1]
for name, version in (("save-v1.json", 1), ("save-v2-trial.json", 2), ("save-v2-adventure.json", 2), ("save-v3-challenge.json", 3), ("save-v3-won.json", 3)):
    text = open(os.path.join(folder, name), encoding="utf-8").read()
    save = json.loads(text)
    assert list(save)[:2] == ["format", "version"], (name, list(save))
    assert save["format"] == "dungeongo2-save" and save["version"] == version, (name, save["version"])
    for word in ("//", "/*", "_comment"):
        assert word not in text, (name, word)
    assert not text.startswith("\ufeff"), name
    run = save["run"]
    if run is not None:
        assert (run["state"] is None) != (run["adventure"] is None), name
    if version >= 3:
        assert isinstance(save["progress"]["challenges"], list), name
        assert run is None or isinstance(run["raisedRecord"], bool), name
PY

echo "save-check: ok"
