#!/usr/bin/env bash
# Install for this desktop user, leaving NAP and audio routing untouched.
set -euo pipefail
cd "$(dirname -- "$0")"
case "${1:-}" in
  "") ./build.sh ;;
  --no-build) ;;
  *) echo 'Usage: ./install.sh [--no-build]' >&2; exit 2 ;;
esac
lib="$HOME/.local/lib/girlie-music"
bin="$HOME/.local/bin"
data="${XDG_DATA_HOME:-$HOME/.local/share}"
app="$data/applications/girlie-music.desktop"
publish() {
    local tmp
    mkdir -p "$(dirname -- "$2")"
    tmp=$(mktemp "$2.XXXXXXXX")
    install -m "$3" "$1" "$tmp"
    mv -fT -- "$tmp" "$2"
}
for file in girlie-music.dll girlie-music.deps.json girlie-music.runtimeconfig.json libgirlieqt.so; do
    publish "build/app/$file" "$lib/$file" 644
done
publish build/app/girlie-music "$lib/girlie-music" 755
publish desktop/launcher "$bin/girlie-music" 755
publish assets/girlie-music.svg "$data/icons/hicolor/scalable/apps/girlie-music.svg" 644
# The graphical session may not have ~/.local/bin on PATH.
launcher="$bin/girlie-music"
launcher=${launcher//%/%%}
launcher=${launcher//\\/\\\\}
launcher=${launcher//\"/\\\"}
mkdir -p "$data/applications"
tmp=$(mktemp "$app.XXXXXXXX")
while IFS= read -r line; do
    if [[ $line == Exec=* ]]; then printf 'Exec="%s"\n' "$launcher"
    else printf '%s\n' "$line"
    fi
done < desktop/girlie-music.desktop > "$tmp"
chmod 644 "$tmp"
mv -fT -- "$tmp" "$app"
if command -v update-desktop-database >/dev/null; then update-desktop-database "$data/applications"; fi
echo "Installed Girlie Music at $bin/girlie-music"
if [[ ! -x "$bin/nap-atmos" ]] && ! command -v nap-atmos >/dev/null; then
    echo "Install nap-atmos from https://github.com/novesce/nap for local object audio."
fi
