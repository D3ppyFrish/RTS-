#!/usr/bin/env bash
# Scripted-input screenshot test for what work throws up (CombatRenderer.Work.cs), in test mode: workers of yours
# are put to felling a birch, working a quarry, digging a pit and putting up a house, each watched close up, and
# every stroke they are seen to land is counted by what it landed on: wood, stone, earth, a building's timber.
# Every stroke of the axe also drives the cut in the birch's trunk deeper (TreeCuts.cs): the cuts are counted too,
# and the stump the birch leaves when it breaks off at its cut and goes over.
# The house finished stands for a moment in the dust of the last of the work. Saves PNGs to OUT_DIR and fails if
# the UI state is not as expected.
# Usage: scripts/ui-work-screenshots.sh [OUT_DIR]
set -euo pipefail
OUT="$(realpath -m "${1:-screenshots/work}")"
mkdir -p "$OUT"
cd "$(dirname "$0")/.."
dotnet build game/Game.csproj -v q -nologo >/dev/null
[ -d game/.godot ] || godot --headless --path game --import >/dev/null 2>&1 || true

fail() { echo "UI work test failed: $1" >&2; exit 1; }
field() { [[ "$1" =~ (^| )$2=([^ ]+) ]] && echo "${BASH_REMATCH[2]}"; }
# The strokes counted so far that landed on KIND in a "print" line's work_kinds ("Wood:3,Stone:2" or "none").
strokes() { [[ ",$(field "$1" work_kinds)," =~ ,$2:([0-9]+), ]] && echo "${BASH_REMATCH[1]}" || echo 0; }

# Seed 1234, west start: town hall at 128..134 x 381..387 and open grass south and east of it. Each crew is put
# down and picked out from further off (a click on each, the newest first), then watched from as close as the
# camera goes: strokes are only drawn, and so only counted, for units drawn in detail. The close view of the birch
# is set before the birch is planted, so that it looks at the ground and not at the crown. The house takes three
# workers some 90 to 110 ticks: it is looked at half way, and again 8 ticks after it stands, in its dust. The HUD
# and the test panel are hidden (--hud=off, F1), so the pictures are of the work.
STEPS="
wait 20
key f1
camera 139,404 0 50 14
wait 3
spawn worker 138,403 2
ticks 3
wait 2
clickunit 1
clickunit 2 shift
wait 1
print
camera 141,404 0 34 6
wait 3
tree 142,402 birch
wait 3
clickworld 142,84,402 right
wait 2
key escape
ticks 70
print
shot $OUT/ui-work-chop.png

camera 158,408 20 50 14
wait 3
building quarry 156,402
ticks 2
spawn worker 158,409 3
ticks 3
wait 2
clickunit 1
clickunit 2 shift
clickunit 3 shift
wait 1
print
clickworld 157,g,403 right
wait 2
key escape
ticks 44
camera 158,406 -30 30 6
ticks 40
print
shot $OUT/ui-work-quarry.png

camera 164,412 20 50 14
wait 3
spawn worker 164,415 3
ticks 3
wait 2
clickunit 1
clickunit 2 shift
clickunit 3 shift
wait 1
print
wait 1
key z
wait 2
mouseworld 162,g,409
down here
mouseworld 166,g,412
wait 3
up here
wait 2
key escape
key escape
ticks 14
camera 164,411 20 38 6
ticks 50
print
shot $OUT/ui-work-dig.png

camera 132,406 20 50 14
wait 3
spawn worker 132,408 3
ticks 3
wait 2
clickunit 1
clickunit 2 shift
clickunit 3 shift
wait 1
print
wait 1
key h
mouseworld 131,g,403
wait 3
clickworld 131,g,403
wait 2
key escape
key escape
ticks 8
camera 132,405 -45 30 6
ticks 45
print
shot $OUT/ui-work-build.png
untilbuilt
ticks 8
print
shot $OUT/ui-work-raised.png
"
LOG="$OUT/ui-work.log"
xvfb-run -a -s "-screen 0 1600x900x24" \
  godot --path game --rendering-driver opengl3 -- --test-mode --hud=off --input="$STEPS" 2>&1 \
  | grep -E "^(UI|Saved|Screenshot|Input script)" | tee "$LOG"

! grep -q '^Input script' "$LOG" || fail "a scripted step failed: $(grep '^Input script' "$LOG")"
mapfile -t UI < <(grep '^UI ' "$LOG")
[ "${#UI[@]}" -eq 9 ] || fail "expected 9 UI lines, got ${#UI[@]}"
[ "$(field "${UI[0]}" selected_workers)" -eq 2 ] || fail "the two woodcutters are not selected: ${UI[0]}"
[ "$(field "${UI[0]}" work_strokes)" -eq 0 ] || fail "strokes counted before any work: ${UI[0]}"
[ "$(strokes "${UI[1]}" Wood)" -ge 2 ] || fail "no strokes of the axe in the birch: ${UI[1]}"
[ "$(field "${UI[0]}" tree_cuts)" -eq 0 ] || fail "a tree is cut before any work: ${UI[0]}"
[ "$(field "${UI[1]}" tree_cuts)" -eq 1 ] || fail "the birch has no cut in its trunk: ${UI[1]}"
[ "$(field "${UI[1]}" cuts_begun)" -ge 1 ] && [ "$(field "${UI[1]}" cuts_begun)" -le 2 ] || fail "the two woodcutters did not begin a cut each, or one between them: ${UI[1]}"
[ "$(field "${UI[1]}" cuts_deepened)" -ge 3 ] || fail "the strokes of the axe did not drive the cut deeper: ${UI[1]}"
[ "$(field "${UI[3]}" tree_cuts)" -eq 0 ] || fail "the felled birch's cut was not forgotten: ${UI[3]}"
[ "$(field "${UI[0]}" stumps)" -eq 0 ] || fail "a stump before any tree is felled: ${UI[0]}"
[ "$(field "${UI[3]}" stumps)" -eq 1 ] || fail "the felled birch did not break at its cut and leave a stump: ${UI[3]}"
[ "$(field "${UI[3]}" stumps_standing)" -eq 0 ] || fail "the birch's stump still stands under its logs: ${UI[3]}"
[ "$(field "${UI[2]}" selected_workers)" -eq 3 ] || fail "the three quarrymen are not selected: ${UI[2]}"
[ "$(strokes "${UI[3]}" Stone)" -ge 2 ] || fail "no strokes of the pick at the quarry: ${UI[3]}"
[ "$(field "${UI[4]}" selected_workers)" -eq 3 ] || fail "the three diggers are not selected: ${UI[4]}"
[ "$(strokes "${UI[5]}" Earth)" -ge 2 ] || fail "no strokes of the spade in the pit: ${UI[5]}"
[ "$(field "${UI[6]}" selected_workers)" -eq 3 ] || fail "the three builders are not selected: ${UI[6]}"
[ "$(strokes "${UI[7]}" Timber)" -ge 2 ] || fail "no strokes of the hammer at the house: ${UI[7]}"
[ "$(field "${UI[7]}" raised)" -eq 0 ] || fail "the house was finished before it could be watched: ${UI[7]}"
[ "$(field "${UI[8]}" raised)" -eq 1 ] || fail "the finished house raised no dust: ${UI[8]}"
[ "$(field "${UI[8]}" sites)" -eq 0 ] || fail "the house was never finished: ${UI[8]}"
[ "$(field "${UI[8]}" effects_alive)" -ge 1 ] || fail "the dust round the finished house is not being drawn: ${UI[8]}"
TOTAL=0
for kind in Wood Stone Earth Plant Ice Timber Masonry; do TOTAL=$((TOTAL + $(strokes "${UI[8]}" "$kind"))); done
[ "$(field "${UI[8]}" work_strokes)" -eq "$TOTAL" ] || fail "strokes do not add up to their kinds: ${UI[8]}"
[ "$(grep -c '^Saved screenshot' "$LOG")" -eq 5 ] || fail "missing screenshots"
echo "UI work screenshot test OK: $OUT"
