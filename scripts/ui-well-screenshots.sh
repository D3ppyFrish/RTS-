#!/usr/bin/env bash
# Scripted-input screenshot test for wells, in test mode (a clear, dry day). The grove of the fire test is put down
# on open grass south-east of the town hall, with a house of yours against its east end and a well of yours just
# south-east of the grove; a worker of yours, with the set-fire tool (Ctrl+I), sets the westmost tree alight, out of
# the well's reach. The fire runs east through the grove until it reaches the well's, where the bucket chain puts it
# out, so the trees by the well and the house still stand. Saves
# PNGs to OUT_DIR and fails if the UI state is not as expected.
# Usage: scripts/ui-well-screenshots.sh [OUT_DIR]
set -euo pipefail
OUT="$(realpath -m "${1:-screenshots/well}")"
mkdir -p "$OUT"
cd "$(dirname "$0")/.."
dotnet build game/Game.csproj -v q -nologo >/dev/null
[ -d game/.godot ] || godot --headless --path game --import >/dev/null 2>&1 || true

fail() { echo "UI well test failed: $1" >&2; exit 1; }
field() { [[ "$1" =~ (^| )$2=([^ ]+) ]] && echo "${BASH_REMATCH[2]}"; }

# Seed 1234, west start: as in ui-fire-screenshots.sh, big trees at 156..172 along 398 and 160..168 along 406, the
# house's corner at 179,394, the worker at 150,398; the well's corner at 175,404 (10 columns' reach from its middle,
# so the trees at 168 and 172 are in it and those at 156 to 164 are not).
STEPS="
wait 20
clickui test_tab_place
clickui test_cat_tree
select test_item broad
clickui test_place
clickworld 156,g,398
wait 3
clickworld 164,g,398
wait 3
clickworld 172,g,398
wait 3
clickworld 160,g,406
wait 3
clickworld 168,g,406
wait 3
ticks 3
key escape
building house 179,394
building well 175,404
spawn worker 150,398
ticks 5
camera 170,403 16 40 30
wait 5
shot $OUT/ui-well.png
camera 164,402 20 50 30
wait 3
dragworld 148,g,396 151,g,400
wait 2
key ctrl+i
wait 2
clickworld 156,g,400
wait 3
ticks 3
print
ticks 360
camera 166,403 22 45 30
wait 5
print
shot $OUT/ui-well-dousing.png
ticks 3000
wait 5
print
shot $OUT/ui-well-saved.png
"
LOG="$OUT/ui-well.log"
xvfb-run -a -s "-screen 0 1600x900x24" \
  godot --path game --rendering-driver opengl3 -- --test-mode --input="$STEPS" 2>&1 \
  | grep -E "^(UI|Saved|Screenshot|Input script)" | tee "$LOG"

! grep -q '^Input script' "$LOG" || fail "a scripted step found nothing to click"
mapfile -t UI < <(grep '^UI ' "$LOG")
[ "${#UI[@]}" -eq 3 ] || fail "expected 3 UI lines, got ${#UI[@]}"
[ "$(field "${UI[0]}" kindling)" -eq 1 ] || fail "the worker is not setting the tree alight: ${UI[0]}"
[ "$(field "${UI[1]}" burning)" -ge 10 ] || fail "the fire is not burning: ${UI[1]}"
[ "$(field "${UI[2]}" burning)" -eq 0 ] || fail "the fire is still burning: ${UI[2]}"
[ "$(field "${UI[2]}" well_doused)" -ge 3 ] || fail "the well's bucket chain put little out: ${UI[2]}"
[ "$(field "${UI[2]}" charred)" -ge 1 ] || fail "nothing burned down out of the well's reach: ${UI[2]}"
[ "$(grep -c '^Saved screenshot' "$LOG")" -eq 3 ] || fail "missing screenshots"
echo "UI well screenshot test OK: $OUT"
