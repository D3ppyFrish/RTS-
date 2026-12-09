#!/usr/bin/env bash
# Scripted-input screenshot test for the empire panel (issue #328): a match started automated (a Growth governor in
# the first town hall) in test mode with instant building. A second town hall is put down with the build tool (N)
# on the open grass south-east of the first; once finished it gets a Growth governor of its own. F6 opens the empire
# panel listing both towns; its Defence button changes the second town's focus, and Go to closes the panel, looks at
# that town and selects its hall. Saves PNGs to OUT_DIR and fails if the UI state is not as expected.
# Usage: scripts/ui-empire-screenshots.sh [OUT_DIR]
set -euo pipefail
OUT="$(realpath -m "${1:-screenshots/empire}")"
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
key f1
wait 2
camera 163,403 45 55 34
wait 5
key n
mouseworld 163,g,403
wait 2
clickworld 163,g,403
wait 2
key escape
ticks 60
print
key f6
wait 3
mouse 1500,850
wait 2
print
shot $OUT/ui-empire-panel.png
clickui empire_focus_2_defence
ticks 2
wait 2
print
clickui empire_goto_2
wait 3
mouse 1500,850
wait 2
print
shot $OUT/ui-empire-goto.png
"
LOG="$OUT/ui-empire.log"
xvfb-run -a -s "-screen 0 1600x900x24" \
  godot --path game --rendering-driver opengl3 -- --test-mode --automation=on --goods=2000 --input="$STEPS" 2>&1 \
  | grep -E "^(UI|Saved|Screenshot)" | tee "$LOG"

fail() { echo "UI empire test failed: $1" >&2; exit 1; }
field() { [[ "$1" =~ (^| )$2=([^ ]+) ]] && echo "${BASH_REMATCH[2]}"; }
mapfile -t UI < <(grep '^UI ' "$LOG")
[ "${#UI[@]}" -eq 4 ] || fail "expected 4 UI lines, got ${#UI[@]}"
[ "$(field "${UI[0]}" towns)" -eq 2 ] || fail "the second town hall was not built: ${UI[0]}"
[ "$(field "${UI[0]}" town_foci)" = growth,growth ] || fail "the new town hall has no governor of its own: ${UI[0]}"
[ "$(field "${UI[1]}" empire)" -eq 1 ] || fail "F6 did not open the empire panel: ${UI[1]}"
[ "$(field "${UI[2]}" town_foci)" = growth,defence ] || fail "the panel's Defence button did not change the second town: ${UI[2]}"
[ "$(field "${UI[3]}" empire)" -eq 0 ] || fail "Go to did not close the panel: ${UI[3]}"
[ "$(field "${UI[3]}" building)" = town_hall ] || fail "Go to did not select the hall: ${UI[3]}"
[ "$(grep -c '^Saved screenshot' "$LOG")" -eq 2 ] || fail "missing screenshots"
echo "UI empire screenshot test OK: $OUT"
