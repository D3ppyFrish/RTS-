#!/usr/bin/env bash
# Scripted-input screenshot test for town sites (issue #424): in test mode on the default map, F6 opens the empire
# panel, which lists the best sites for a new town with Look buttons; the first one's button closes the panel and
# looks at that site. The build tool's town hall (N) then marks the sites on the map with beacons and labels.
# Saves PNGs to OUT_DIR and fails if the UI state is not as expected.
# Usage: scripts/ui-townsite-screenshots.sh [OUT_DIR]
set -euo pipefail
OUT="$(realpath -m "${1:-screenshots/townsites}")"
mkdir -p "$OUT"
cd "$(dirname "$0")/.."
dotnet build game/Game.csproj -v q -nologo >/dev/null
[ -d game/.godot ] || godot --headless --path game --import >/dev/null 2>&1 || true

STEPS="
wait 20
key f1
wait 2
print
key f6
wait 3
mouse 1500,850
wait 2
print
shot $OUT/ui-townsite-panel.png
clickui empire_site_1
wait 3
key n
mouse 800,400
wait 3
print
shot $OUT/ui-townsite-marked.png
key escape
wait 2
print
"
LOG="$OUT/ui-townsite.log"
xvfb-run -a -s "-screen 0 1600x900x24" \
  godot --path game --rendering-driver opengl3 -- --test-mode --input="$STEPS" 2>&1 \
  | grep -E "^(UI|Saved|Screenshot)" | tee "$LOG"

fail() { echo "UI town site test failed: $1" >&2; exit 1; }
field() { [[ "$1" =~ (^| )$2=([^ ]+) ]] && echo "${BASH_REMATCH[2]}"; }
mapfile -t UI < <(grep '^UI ' "$LOG")
[ "${#UI[@]}" -eq 4 ] || fail "expected 4 UI lines, got ${#UI[@]}"
[ "$(field "${UI[0]}" town_sites)" -eq 0 ] || fail "sites shown before anything asked for them: ${UI[0]}"
[ "$(field "${UI[1]}" empire)" -eq 1 ] || fail "F6 did not open the empire panel: ${UI[1]}"
[ "$(field "${UI[1]}" town_sites)" -ge 1 ] || fail "the empire panel lists no town site: ${UI[1]}"
[ "$(field "${UI[2]}" empire)" -eq 0 ] || fail "the site's Look button did not close the panel: ${UI[2]}"
[ "$(field "${UI[2]}" town_sites)" -ge 1 ] || fail "placing a town hall marks no site: ${UI[2]}"
[ "$(field "${UI[2]}" town_site_goods)" != none ] || fail "the best site names no goods: ${UI[2]}"
[ "$(field "${UI[3]}" town_sites)" -eq 0 ] || fail "the sites stayed marked after the build tool was put away: ${UI[3]}"
[ "$(grep -c '^Saved screenshot' "$LOG")" -eq 2 ] || fail "missing screenshots"
echo "UI town site screenshot test OK: $OUT"
