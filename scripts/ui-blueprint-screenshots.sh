#!/usr/bin/env bash
# Scripted-input screenshot test for town blueprints: Shift+B opens the Blueprints panel, a ready-made walled gate is
# picked up and shown under the cursor as plans (violet, cyan where it could start now), Shift+T turns it, pointed at the
# town hall what does not fit shows red and is named in the tool hint, a click lays it down for the selected workers
# and they start it in its order; then the town hall is saved as a blueprint of your own with the save tool's box and
# the panel lists it. Saves PNGs to OUT_DIR and fails if the UI state is not as expected.
# Usage: scripts/ui-blueprint-screenshots.sh [OUT_DIR]
set -euo pipefail
OUT="$(realpath -m "${1:-screenshots/blueprints}")"
mkdir -p "$OUT"
cd "$(dirname "$0")/.."
dotnet build game/Game.csproj -v q -nologo >/dev/null
[ -d game/.godot ] || godot --headless --path game --import >/dev/null 2>&1 || true

# Seed 1234, west start: town hall at 128..134 x 381..387 holding 150 wood and 50 stone, the starting units in rows
# just south of it; open ground east of it, round 146 x 392. The first, smaller trees (--trees=1), as the plan test.
STEPS="
wait 20
camera 136,389 38 55 30
wait 5
down 520,260
mouse 800,450
mouse 1080,640
up 1080,640
wait 2
key shift+b
wait 3
print
shot $OUT/ui-blueprint-panel.png
clickui blueprint_place_0
mouseworld 146,g,393
wait 3
print
shot $OUT/ui-blueprint-cursor.png
key shift+t
mouseworld 146,g,393
wait 3
print
shot $OUT/ui-blueprint-turned.png
key shift+t
key shift+t
key shift+t
mouseworld 131,g,388
wait 3
print
shot $OUT/ui-blueprint-misfit.png
mouseworld 146,g,393
wait 3
clickworld 146,g,393
ticks 4
print
ticks 900
camera 146,393 30 50 22
wait 3
print
shot $OUT/ui-blueprint-building.png
camera 131,384 30 55 26
wait 3
key shift+b
wait 3
clickui blueprint_save
wait 2
dragworld 126,g,379 136,g,389
wait 3
print
shot $OUT/ui-blueprint-saved.png
"
LOG="$OUT/ui-blueprint.log"
xvfb-run -a -s "-screen 0 1600x900x24" \
  godot --path game --rendering-driver opengl3 -- --trees=1 --input="$STEPS" 2>&1 | grep -E "^(UI|Saved|Screenshot)" | tee "$LOG"

fail() { echo "UI blueprint test failed: $1" >&2; exit 1; }
field() { [[ "$1" =~ (^| )$2=([^ ]+) ]] && echo "${BASH_REMATCH[2]}"; }
mapfile -t UI < <(grep '^UI ' "$LOG")
[ "${#UI[@]}" -eq 7 ] || fail "expected 7 UI lines, got ${#UI[@]}"
[ "$(field "${UI[0]}" blueprints_panel)" -eq 1 ] || fail "blueprints panel not open: ${UI[0]}"
[ "$(field "${UI[1]}" blueprint_placing)" = Walled_gate ] && [ "$(field "${UI[1]}" blueprint_fit)" -eq 14 ] \
  && [ "$(field "${UI[1]}" blueprint_left_out)" -eq 0 ] || fail "walled gate does not fit open ground: ${UI[1]}"
[ "$(field "${UI[2]}" blueprint_turns)" -eq 1 ] && [ "$(field "${UI[2]}" blueprint_fit)" -eq 14 ] || fail "walled gate not turned: ${UI[2]}"
[ "$(field "${UI[3]}" blueprint_left_out)" -gt 0 ] && [ "$(field "${UI[3]}" blueprint_why)" != none ] \
  || fail "nothing left out over the town hall: ${UI[3]}"
[ "$(field "${UI[4]}" blueprint_orders)" -eq 1 ] && [ "$(field "${UI[4]}" tool)" = Select ] || fail "blueprint not laid: ${UI[4]}"
[ "$(field "${UI[5]}" blueprint_plans)" -lt 14 ] || fail "nothing of the blueprint started: ${UI[5]}"
[ "$(field "${UI[6]}" blueprints_saved)" -eq 1 ] && [ "$(field "${UI[6]}" blueprints_panel)" -eq 1 ] \
  && [ "$(field "${UI[6]}" blueprint_saved)" = Blueprint_1 ] || fail "town hall not saved as a blueprint: ${UI[6]}"
[ "$(grep -c '^Saved screenshot' "$LOG")" -eq 6 ] || fail "missing screenshots"
echo "UI blueprint screenshot test OK: $OUT"
