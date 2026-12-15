#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname -- "$0")"
export DOTNET_CLI_TELEMETRY_OPTOUT=1
if ! command -v dotnet >/dev/null; then export PATH="$HOME/.dotnet:$PATH"; fi
cmake -G Ninja -S . -B build/qt -DCMAKE_BUILD_TYPE=Release
cmake --build build/qt --parallel "${JOBS:-4}"
dotnet publish GirlieMusic.csproj -c Release --no-self-contained -o build/app
install -m755 build/qt/libgirlieqt.so build/app/
dotnet run --project tests/Tests.csproj -c Release
