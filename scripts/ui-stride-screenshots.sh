#!/usr/bin/env bash
# Scripted-input screenshot test for the Elves' Woodland stride. In test mode as the Elves with every tech, by day: a row
# of trees is grown on open grass and glade wardens stand by it, none striding while they stand. They are sent off along
# the trees and stride through the woods (the unit panel says so). Saves PNGs to OUT_DIR and fails if the UI state is not
# as expected.
# Usage: scripts/ui-stride-screenshots.sh [OUT_DIR]
set -euo pipefail
OUT="$(realpath -m "${1:-screenshots/stride}")"
mkdir -p "$OUT"
cd "$(dirname "$0")/.."
dotnet build game/Game.csproj -v q -nologo >/dev/null
[ -d game/.godot ] || godot --headless --path game --import >/dev/null 2>&1 || true

fail() { echo "UI stride test failed: $1" >&2; exit 1; }
field() { [[ "$1" =~ (^| )$2=([^ ]+) ]] && echo "${BASH_REMATCH[2]}"; }

# Open grass south-east of the west town hall (152..176 x 393..412): trees along z = 395 (scaled trunks, 393..395), the wardens walk z = 398.
STEPS="
wait 20
clickui test_tab_world
clickui test_techs_0
ticks 4
tree 160,395
tree 167,395
tree 174,395
spawn glade_warden 153,398 4
ticks 20
camera 163,401 0 55 18
wait 3
key f1
wait 2
dragworld 150,g,396 156,g,401
wait 2
print
shot $OUT/ui-stride-standing.png
clickworld 178,g,398 right
ticks 30
wait 2
print
shot $OUT/ui-stride-moving.png
"
LOG="$OUT/ui-stride.log"
xvfb-run -a -s "-screen 0 1600x900x24" \
  godot --path game --rendering-driver opengl3 -- --test-mode --factions=elves,settlers --input="$STEPS" 2>&1 \
  | grep -E "^(UI|Saved|Screenshot|Input script)" | tee "$LOG"

! grep -q '^Input script' "$LOG" || fail "a scripted step failed: $(grep '^Input script' "$LOG")"
mapfile -t UI < <(grep '^UI ' "$LOG")
[ "${#UI[@]}" -eq 2 ] || fail "expected 2 UI lines, got ${#UI[@]}"
[ "$(field "${UI[0]}" selected)" -ge 1 ] || fail "no wardens selected: ${UI[0]}"
[ "$(field "${UI[0]}" striding)" -eq 0 ] || fail "standing wardens are striding: ${UI[0]}"
[ "$(field "${UI[1]}" striding)" -ge 1 ] || fail "no warden strides by the trees: ${UI[1]}"
[ "$(grep -c '^Saved screenshot' "$LOG")" -eq 2 ] || fail "missing screenshots"
echo "UI stride screenshot test OK: $OUT"
