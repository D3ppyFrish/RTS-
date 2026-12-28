#!/usr/bin/env bash
# Scripted-input screenshot test for the biggest buildings and how they come down, in test mode: a citadel (the last
# tier of the town hall: four corner towers and a great tower through its roof) and a fortress (the last tier of the
# barracks: a tower either side of its door) stand on the open grass by the start. The fortress is blown apart: it
# goes first itself and its two towers after it. One corner tower of the citadel has its top shot off while the
# citadel stands on. Then the citadel is brought down by a blow from the east: its corner towers go over one after
# another, its walls and roof cave in, and its great tower, left standing alone over the ruin, goes over last, whole
# (see PhysicsSystem.PlanStaged). Saves PNGs to OUT_DIR and fails if the UI state is not as expected.
# Usage: scripts/ui-citadel-screenshots.sh [OUT_DIR]
set -euo pipefail
OUT="$(realpath -m "${1:-screenshots/citadel}")"
mkdir -p "$OUT"
cd "$(dirname "$0")/.."
dotnet build game/Game.csproj -v q -nologo >/dev/null
[ -d game/.godot ] || godot --headless --path game --import >/dev/null 2>&1 || true

fail() { echo "UI citadel test failed: $1" >&2; exit 1; }
field() { [[ "$1" =~ (^| )$2=([^ ]+) ]] && echo "${BASH_REMATCH[2]}"; }
# The buildings brought down so far by how they fell: crumbled, caved in, blown apart, flattened, burnt, slumped, gone over.
fallen() { field "$1" collapses; }

# Seed 1234, west start: the meadow south-east of the town hall (open grass at 150..186 x 393..425), seen from the
# south-south-west. The citadel stands at 160..172 x 398..410, the fortress south-west of it at 148..157 x 413..421.
# Each shot is taken paused, and the state printed after it.
STEPS="
wait 20
camera 163,407 22 30 34
building citadel 160,398
building fortress 148,413
ticks 5
key f1
key f5
wait 5
shot $OUT/ui-citadel-before.png
print
camera 153,417 22 34 20
wait 3
damage 152,417 100000 blast 160,410
ticks 18
key space
wait 3
shot $OUT/ui-citadel-fortress-blown.png
print
key space
untilcollapse down
camera 162,400 22 30 24
wait 3
damage 160,398 7000 blow 154,392
untilcollapse over
ticks 14
key space
wait 3
shot $OUT/ui-citadel-top-shot-off.png
print
key space
untilcollapse down
ticks 10
print
camera 166,405 22 28 30
wait 3
damage 172,404 100000 blow 182,404
ticks 34
key space
wait 3
shot $OUT/ui-citadel-towers-going.png
print
key space
ticks 36
key space
wait 3
shot $OUT/ui-citadel-great-tower-alone.png
print
key space
ticks 34
key space
wait 3
shot $OUT/ui-citadel-great-tower-going.png
print
key space
untilcollapse down
ticks 30
key space
wait 3
shot $OUT/ui-citadel-ruin.png
print
"
LOG="$OUT/ui-citadel.log"
xvfb-run -a -s "-screen 0 1600x900x24" \
  godot --path game --rendering-driver opengl3 -- --test-mode --input="$STEPS" 2>&1 | grep -E "^(UI|Saved|Screenshot|Input script)" | tee "$LOG"

! grep -q '^Input script' "$LOG" || fail "a scripted step gave up waiting"
mapfile -t UI < <(grep '^UI ' "$LOG")
[ "${#UI[@]}" -eq 8 ] || fail "expected 8 UI lines, got ${#UI[@]}"
STOOD="$(field "${UI[0]}" buildings)"
standing() { echo $((STOOD - $(field "$1" buildings))); }

# Before: the citadel and the fortress stand (with the town's own hall), nothing is coming down.
[ "$STOOD" -ge 3 ] || fail "the citadel and the fortress were not both placed: ${UI[0]}"
[ "$(fallen "${UI[0]}")" = 0,0,0,0,0,0,0 ] || fail "something fell before any blow: ${UI[0]}"
[ "$(field "${UI[0]}" wrecks)" -eq 0 ] || fail "a wreck before any blow: ${UI[0]}"
[ "$(field "${UI[0]}" towers_fallen)" -eq 0 ] || fail "a tower went before any blow: ${UI[0]}"
[ "$(field "${UI[0]}" great_falls)" -eq 0 ] || fail "a great fall drawn before any blow: ${UI[0]}"

# The fortress blown apart: it went first itself, and its two towers are going over after it; a great building's fall
# is drawn with its billows of dust and shakes the camera for as long as it lasts.
[ "$(fallen "${UI[1]}")" = 0,0,1,0,0,0,0 ] || fail "the fortress was not blown apart: ${UI[1]}"
[ "$(standing "${UI[1]}")" -eq 1 ] || fail "the fortress still counts as a building, or more than it fell: ${UI[1]}"
[ "$(field "${UI[1]}" wrecks)" -eq 1 ] || fail "no wreck of the fortress: ${UI[1]}"
[ "$(field "${UI[1]}" towers_fallen)" -eq 2 ] || fail "the fortress's two towers are not both going: ${UI[1]}"
[ "$(field "${UI[1]}" going_over)" -eq 2 ] || fail "its two towers are not going over whole: ${UI[1]}"
[ "$(field "${UI[1]}" tops_shot_off)" -eq 0 ] || fail "a top was shot off by the blast: ${UI[1]}"
[ "$(field "${UI[1]}" great_falls)" -eq 1 ] || fail "the fortress's fall is not drawn as a great one: ${UI[1]}"
[ "$(field "${UI[1]}" fall_rumbles)" -ge 1 ] || fail "the fortress's fall did not rumble: ${UI[1]}"
[ "$(field "${UI[1]}" tips)" -ge 2 ] || fail "its towers are not drawn going over: ${UI[1]}"
[ "$(field "${UI[1]}" broken_models)" -ge 1 ] || fail "what stands of the fortress is not drawn from its model: ${UI[1]}"

# One corner tower of the citadel has had its top shot off: the top is going over as one piece and the citadel stands.
[ "$(fallen "${UI[2]}")" = 0,0,1,0,0,0,0 ] || fail "the citadel fell to the blows at its tower: ${UI[2]}"
[ "$(standing "${UI[2]}")" -eq 1 ] || fail "the citadel does not stand: ${UI[2]}"
[ "$(field "${UI[2]}" tops_shot_off)" -eq 1 ] || fail "no tower's top was shot off: ${UI[2]}"
[ "$(field "${UI[2]}" tops_fallen)" -eq 1 ] || fail "the top did not go over: ${UI[2]}"
[ "$(field "${UI[2]}" going_over)" -eq 1 ] || fail "the top is not going over as one piece: ${UI[2]}"
[ "$(field "${UI[2]}" wrecks)" -eq 0 ] || fail "the citadel is a wreck, or the fortress still is: ${UI[2]}"
[ "$(field "${UI[2]}" towers_fallen)" -eq 2 ] || fail "a whole tower of the citadel went: ${UI[2]}"
[ "$(field "${UI[2]}" toppled)" -eq 2 ] || fail "the fortress's two towers did not land: ${UI[2]}"
[ "$(field "${UI[2]}" broken_models)" -ge 1 ] || fail "the citadel short of a tower's top is not drawn from its model: ${UI[2]}"

# The top has landed and lies as rubble; the citadel stands on.
[ "$(standing "${UI[3]}")" -eq 1 ] || fail "the citadel does not stand: ${UI[3]}"
[ "$(field "${UI[3]}" going_over)" -eq 0 ] || fail "the top is still going over: ${UI[3]}"
[ "$(field "${UI[3]}" falling)" -eq 0 ] || fail "pieces are still falling: ${UI[3]}"
[ "$(field "${UI[3]}" toppled)" -eq 3 ] || fail "the top did not break up where it landed: ${UI[3]}"

# The citadel brought down by a blow from the east: its corner towers are going over one after another (the three it
# has left: the fourth is a stump), the great tower stands.
[ "$(fallen "${UI[4]}")" = 0,1,1,0,0,0,0 ] || fail "the citadel did not cave in: ${UI[4]}"
[ "$(standing "${UI[4]}")" -eq 2 ] || fail "the citadel still counts as a building: ${UI[4]}"
[ "$(field "${UI[4]}" wrecks)" -eq 1 ] || fail "no wreck of the citadel: ${UI[4]}"
[ "$(field "${UI[4]}" towers_fallen)" -eq 5 ] || fail "its three corner towers are not all going, or its great tower is: ${UI[4]}"
[ "$(field "${UI[4]}" going_over)" -ge 1 ] || fail "nothing of it is going over: ${UI[4]}"
[ "$(field "${UI[4]}" great_falls)" -eq 2 ] || fail "the citadel's fall is not drawn as a great one: ${UI[4]}"

# Its walls and roof are down and the great tower stands alone over them, only now beginning to go.
[ "$(field "${UI[5]}" wrecks)" -eq 1 ] || fail "the citadel's wreck is gone already: ${UI[5]}"
[ "$(field "${UI[5]}" towers_fallen)" -eq 6 ] || fail "the great tower has not begun to go: ${UI[5]}"
[ "$(field "${UI[5]}" going_over)" -eq 1 ] || fail "the great tower is not the one thing still going over: ${UI[5]}"
[ "$(field "${UI[5]}" toppled)" -ge 5 ] || fail "the corner towers have not landed: ${UI[5]}"

# The great tower going over whole.
[ "$(field "${UI[6]}" wrecks)" -eq 1 ] || fail "the citadel's wreck is gone already: ${UI[6]}"
[ "$(field "${UI[6]}" going_over)" -eq 1 ] || fail "the great tower is not going over: ${UI[6]}"
[ "$(field "${UI[6]}" falling)" -eq 0 ] || fail "the walls are still coming down round the great tower: ${UI[6]}"
[ "$(field "${UI[6]}" toppled)" -eq "$(field "${UI[5]}" toppled)" ] || fail "the great tower has landed already: ${UI[6]}"

# After: both are heaps, and every fall was drawn.
[ "$(fallen "${UI[7]}")" = 0,1,1,0,0,0,0 ] || fail "something else fell: ${UI[7]}"
[ "$(standing "${UI[7]}")" -eq 2 ] || fail "not both buildings are gone: ${UI[7]}"
[ "$(field "${UI[7]}" wrecks)" -eq 0 ] || fail "a wreck is still coming down: ${UI[7]}"
[ "$(field "${UI[7]}" falling)" -eq 0 ] || fail "pieces are still falling: ${UI[7]}"
[ "$(field "${UI[7]}" going_over)" -eq 0 ] || fail "something is still going over: ${UI[7]}"
[ "$(field "${UI[7]}" towers_fallen)" -eq 6 ] || fail "not six towers fell: ${UI[7]}"
[ "$(field "${UI[7]}" toppled)" -gt "$(field "${UI[6]}" toppled)" ] || fail "the great tower did not land: ${UI[7]}"
[ "$(field "${UI[7]}" tops_shot_off)" -eq 1 ] || fail "more tops were shot off: ${UI[7]}"
[ "$(field "${UI[7]}" falls)" -eq 2 ] || fail "not both falls were drawn: ${UI[7]}"
[ "$(field "${UI[7]}" great_falls)" -eq 2 ] || fail "not both falls were drawn as great ones: ${UI[7]}"
[ "$(field "${UI[7]}" fall_rumbles)" -gt "$(field "${UI[3]}" fall_rumbles)" ] || fail "the citadel's fall did not rumble: ${UI[7]}"
[ "$(field "${UI[7]}" tips)" -ge 6 ] || fail "the towers were not drawn going over: ${UI[7]}"
[ "$(field "${UI[7]}" thuds)" -ge 100 ] || fail "few landings drawn: ${UI[7]}"
[ "$(field "${UI[7]}" broken_models)" -eq 0 ] || fail "a broken model is still drawn: ${UI[7]}"
[ "$(grep -c '^Saved screenshot' "$LOG")" -eq 7 ] || fail "missing screenshots"
echo "UI citadel screenshot test OK: $OUT"
