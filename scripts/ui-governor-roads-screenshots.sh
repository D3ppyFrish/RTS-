#!/usr/bin/env bash
# Scripted-input screenshot test for governors laying roads: a match started automated (a Growth governor in the
# first town hall) in test mode with instant building and training and every tech (Roads among them). A second town
# hall is put down with the build tool (N) on the open grass south-east of the first; once finished it gets a governor
# of its own. With stone to spare the governors join the two halls with a link road, and pave the way to any storehouse
# they put up. Saves PNGs to OUT_DIR and fails if the UI state is not as expected.
# Usage: scripts/ui-governor-roads-screenshots.sh [OUT_DIR]
set -euo pipefail
OUT="$(realpath -m "${1:-screenshots/governor-roads}")"
mkdir -p "$OUT"
cd "$(dirname "$0")/.."
dotnet build game/Game.csproj -v q -nologo >/dev/null
[ -d game/.godot ] || godot --headless --path game --import >/dev/null 2>&1 || true

# Seed 1234, west start: town hall at 128..134 x 381..387; open grass at 152..176 x 393..412.
STEPS="
wait 20
clickui test_tab_cheats
wait 2
clickui test_cheat_instantbuild_0
wait 2
clickui test_cheat_instanttrain_0
wait 2
clickui test_tab_world
wait 2
clickui test_techs_0
ticks 4
key f1
wait 2
print
camera 163,403 45 55 34
wait 5
key n
mouseworld 163,g,403
wait 2
clickworld 163,g,403
wait 2
key escape
ticks 1600
camera 150,394 45 55 44
wait 10
mouse 1500,850
wait 2
print
shot $OUT/ui-governor-roads.png
camera 158,398 40 35 22
wait 10
shot $OUT/ui-governor-roads-close.png
"
LOG="$OUT/ui-governor-roads.log"
xvfb-run -a -s "-screen 0 1600x900x24" \
  godot --path game --rendering-driver opengl3 -- --test-mode --automation=on --goods=2000 --input="$STEPS" 2>&1 \
  | grep -E "^(UI|Saved|Screenshot)" | tee "$LOG"

fail() { echo "UI governor roads test failed: $1" >&2; exit 1; }
field() { [[ "$1" =~ (^| )$2=([^ ]+) ]] && echo "${BASH_REMATCH[2]}"; }
mapfile -t UI < <(grep '^UI ' "$LOG")
[ "${#UI[@]}" -eq 2 ] || fail "expected 2 UI lines, got ${#UI[@]}"
[ "$(field "${UI[0]}" town_roads)" -eq 0 ] || fail "roads before the governors laid any: ${UI[0]}"
[ "$(field "${UI[1]}" towns)" -eq 2 ] || fail "the second town hall was not built: ${UI[1]}"
[ "$(field "${UI[1]}" town_roads)" -ge 15 ] || fail "the governors laid no link road: ${UI[1]}"
[ "$(grep -c '^Saved screenshot' "$LOG")" -eq 2 ] || fail "missing screenshots"
echo "UI governor roads screenshot test OK: $OUT"
