#!/usr/bin/env bash
# 유니티 없이 전투 규칙을 빌드하고 테스트한다.
set -euo pipefail

cd "$(dirname "$0")/.."

dotnet=dotnet
command -v dotnet >/dev/null || dotnet="$HOME/.dotnet/dotnet"

"$dotnet" build Tools/Battle.sln
"$dotnet" test Tools/Battle.sln --no-build
