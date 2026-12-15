#!/usr/bin/env bash
# Run the actual QML component in a disposable profile without navigating to Apple.
set -euo pipefail
cd "$(dirname -- "$0")"
node --test *.test.mjs
root=$(mktemp -d)
trap 'rm -r -- "$root"' EXIT
export HOME="$root" XDG_DATA_HOME="$root/data" XDG_CONFIG_HOME="$root/config"
export XDG_CACHE_HOME="$root/cache" XDG_RUNTIME_DIR="$root/run"
mkdir -m700 "$XDG_RUNTIME_DIR"
export QT_QPA_PLATFORM=offscreen QT_QUICK_BACKEND=software
export QTWEBENGINE_CHROMIUM_FLAGS="--disable-gpu --mute-audio"
execdir=$(qmake6 -query QT_INSTALL_BINS)
dbus-run-session -- "$execdir/qmltestrunner" -input tst_profile.qml
