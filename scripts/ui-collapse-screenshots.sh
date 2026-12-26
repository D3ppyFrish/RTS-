#!/usr/bin/env bash
# Scripted-input screenshot test for buildings coming down, in test mode: six buildings stand on the open grass by
# the start and test mode brings five of them down, each a different way (see PhysicsSystem.BringDown). A stone
# tower struck from the west goes over to the east, onto the house in its way, which is flattened under it, while
# the spearmen standing there step out of its lane; a house hacked at caves in, roof first and the walls after it;
# a large house burns down from the roof; a storehouse is blown apart; and a town hall is flattened by a great
# weight. Saves PNGs to OUT_DIR and fails if the UI state is not as expected.
# Usage: scripts/ui-collapse-screenshots.sh [OUT_DIR]
set -euo pipefail
OUT="$(realpath -m "${1:-screenshots/collapse}")"
mkdir -p "$OUT"
cd "$(dirname "$0")/.."
dotnet build game/Game.csproj -v q -nologo >/dev/null
[ -d game/.godot ] || godot --headless --path game --import >/dev/null 2>&1 || true

fail() { echo "UI collapse test failed: $1" >&2; exit 1; }
field() { [[ "$1" =~ (^| )$2=([^ ]+) ]] && echo "${BASH_REMATCH[2]}"; }
# The buildings brought down so far by how they fell: crumbled, caved in, blown apart, flattened, burnt, slumped, gone over.
fallen() { field "$1" collapses; }

# Seed 1234, west start: the meadow south-east of the town hall (open grass at 150..186 x 393..425), seen from the
# south. In front the stone tower at 152..156 x 406..410, the house it will lie on east of it at 160..163, three
# spearmen between the two, and a house further east; behind them a large house, a town hall and a storehouse.
# Each shot is taken paused, close on what is coming down, and the state printed after it.
STEPS="
wait 20
building stone_tower 152,406
building house 160,407
building house 175,407
building large_house 152,394
building town_hall 162,393
building storehouse 175,394
spawn spearman 158,408 3
ticks 5
key f1
key f5
camera 165,403 15 48 36
wait 5
shot $OUT/ui-collapse-before.png
print
camera 160,408 15 36 22
wait 3
damage 154,408 100000 blow 148,408
untilcollapse over
ticks 22
key space
wait 3
shot $OUT/ui-collapse-tower-going.png
print
key space
untilcollapse fallen 2
ticks 3
key space
wait 3
shot $OUT/ui-collapse-tower-lands.png
print
key space
untilcollapse down
camera 176,409 15 38 13
wait 3
damage 176,408 100000 blow 171,408
ticks 14
key space
wait 3
shot $OUT/ui-collapse-cave-in.png
print
key space
untilcollapse down
camera 155,397 15 38 17
wait 3
damage 154,396 100000 fire 154,396
ticks 30
key space
wait 3
shot $OUT/ui-collapse-burning.png
print
key space
untilcollapse down
camera 178,397 15 38 17
wait 3
damage 177,396 100000 blast 171,396
ticks 7
key space
wait 3
shot $OUT/ui-collapse-blast.png
print
key space
untilcollapse down
camera 165,397 15 40 20
wait 3
damage 165,396 100000 crush 165,396
ticks 3
key space
wait 3
shot $OUT/ui-collapse-flattened.png
print
key space
untilcollapse down
ticks 30
camera 165,403 15 48 36
wait 5
shot $OUT/ui-collapse-ruins.png
print
"
LOG="$OUT/ui-collapse.log"
xvfb-run -a -s "-screen 0 1600x900x24" \
  godot --path game --rendering-driver opengl3 -- --test-mode --input="$STEPS" 2>&1 | grep -E "^(UI|Saved|Screenshot|Input script)" | tee "$LOG"

! grep -q '^Input script' "$LOG" || fail "a scripted step gave up waiting"
mapfile -t UI < <(grep '^UI ' "$LOG")
[ "${#UI[@]}" -eq 8 ] || fail "expected 8 UI lines, got ${#UI[@]}"
STOOD="$(field "${UI[0]}" buildings)"
standing() { echo $((STOOD - $(field "$1" buildings))); }

# Before: the six buildings stand (with the town's own), nothing is coming down.
[ "$STOOD" -ge 7 ] || fail "the six buildings were not all placed: ${UI[0]}"
[ "$(fallen "${UI[0]}")" = 0,0,0,0,0,0,0 ] || fail "something fell before any blow: ${UI[0]}"
[ "$(field "${UI[0]}" wrecks)" -eq 0 ] || fail "a wreck before any blow: ${UI[0]}"
[ "$(field "${UI[0]}" falling)" -eq 0 ] || fail "something falling before any blow: ${UI[0]}"

# The tower is going over as one piece, and the spearmen in its lane have stepped out of it.
[ "$(fallen "${UI[1]}")" = 0,0,0,0,0,0,1 ] || fail "the tower is not the one thing brought down: ${UI[1]}"
[ "$(standing "${UI[1]}")" -eq 1 ] || fail "the tower still counts as a building, or more than it fell: ${UI[1]}"
[ "$(field "${UI[1]}" going_over)" -eq 1 ] || fail "the tower is not going over: ${UI[1]}"
[ "$(field "${UI[1]}" wrecks)" -eq 1 ] || fail "no wreck of the tower: ${UI[1]}"
[ "$(field "${UI[1]}" toppled)" -eq 0 ] || fail "the tower has landed already: ${UI[1]}"
[ "$(field "${UI[1]}" tower_dodges)" -ge 3 ] || fail "the three spearmen did not step out of its lane: ${UI[1]}"
[ "$(field "${UI[1]}" tips)" -ge 1 ] || fail "the tower is not drawn going over: ${UI[1]}"

# It came down on the house, which is flattened under it.
[ "$(fallen "${UI[2]}")" = 0,0,0,1,0,0,1 ] || fail "the house under the tower was not flattened: ${UI[2]}"
[ "$(field "${UI[2]}" toppled)" -eq 1 ] || fail "the tower did not break up where it landed: ${UI[2]}"
[ "$(field "${UI[2]}" going_over)" -eq 0 ] || fail "the tower is still going over: ${UI[2]}"
[ "$(field "${UI[2]}" debris_hits)" -ge 1 ] || fail "the tower's masonry did not land on the house: ${UI[2]}"
[ "$(field "${UI[2]}" crashes)" -ge 1 ] || fail "no crash drawn where the tower landed: ${UI[2]}"
[ "$(field "${UI[2]}" jolt)" != 0.00 ] || fail "the tower's landing did not shake the camera: ${UI[2]}"

# The house hacked at: its roof is going in and its walls are folding in after it.
[ "$(fallen "${UI[3]}")" = 0,1,0,1,0,0,1 ] || fail "the house did not cave in: ${UI[3]}"
[ "$(field "${UI[3]}" wrecks)" -eq 1 ] || fail "the house is not coming down: ${UI[3]}"
[ "$(field "${UI[3]}" going_over)" -ge 1 ] || fail "no wall of the house is folding in: ${UI[3]}"

# The large house on fire: burning down from the roof.
[ "$(fallen "${UI[4]}")" = 0,1,0,1,1,0,1 ] || fail "the large house is not burning down: ${UI[4]}"
[ "$(field "${UI[4]}" wrecks)" -eq 1 ] || fail "the large house is not coming down: ${UI[4]}"
[ "$(field "${UI[4]}" cinders)" -ge 1 ] || fail "nothing of it has burned away: ${UI[4]}"
[ "$(field "${UI[4]}" building_fires)" -ge 1 ] || fail "no flames drawn on it: ${UI[4]}"
[ "$(field "${UI[4]}" building_smokes)" -ge 1 ] || fail "no smoke drawn over it: ${UI[4]}"

# The storehouse blown apart: its pieces are in the air.
[ "$(fallen "${UI[5]}")" = 0,1,1,1,1,0,1 ] || fail "the storehouse was not blown apart: ${UI[5]}"
[ "$(field "${UI[5]}" falling)" -ge 1 ] || fail "the storehouse's pieces are not flying: ${UI[5]}"

# The town hall flattened.
[ "$(fallen "${UI[6]}")" = 0,1,1,2,1,0,1 ] || fail "the town hall was not flattened: ${UI[6]}"

# After: all six down, as heaps; every fall was drawn.
[ "$(fallen "${UI[7]}")" = 0,1,1,2,1,0,1 ] || fail "something else fell: ${UI[7]}"
[ "$(standing "${UI[7]}")" -eq 6 ] || fail "not all six buildings are gone: ${UI[7]}"
[ "$(field "${UI[7]}" wrecks)" -eq 0 ] || fail "a wreck is still coming down: ${UI[7]}"
[ "$(field "${UI[7]}" falling)" -eq 0 ] || fail "pieces are still falling: ${UI[7]}"
[ "$(field "${UI[7]}" going_over)" -eq 0 ] || fail "something is still going over: ${UI[7]}"
[ "$(field "${UI[7]}" falls)" -eq 6 ] || fail "not every fall was drawn: ${UI[7]}"
[ "$(field "${UI[7]}" thuds)" -ge 10 ] || fail "few landings drawn: ${UI[7]}"
[ "$(field "${UI[7]}" tips)" -ge 2 ] || fail "no wall drawn folding in: ${UI[7]}"
[ "$(grep -c '^Saved screenshot' "$LOG")" -eq 8 ] || fail "missing screenshots"
echo "UI collapse screenshot test OK: $OUT"
