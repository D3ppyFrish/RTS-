#!/usr/bin/env bash
# Scripted-input screenshot test for buildings falling by the whole fight and not only by their last blow (see
# CombatSystem.HowItFalls), in test mode: four town halls and a stone tower are put up on the open grass by the
# start one after another, and every one of them is finished by the same blow from the west. The hall nobody
# touched before caves in from the west. The one battered from the east all the fight gives way on the east, where
# it is most broken. The one a ram cut from under on the east loses what stands of its east wall first, and its
# roof slides after it. The one fire took the most of burns down though a blow finished it. And the tower hacked at
# from the east goes over to the west, away from its broken side, all the way, though rubble of its own lies on it.
# Saves PNGs to OUT_DIR and fails if the UI state is not as expected.
# Usage: scripts/ui-collapse-fight-screenshots.sh [OUT_DIR]
set -euo pipefail
OUT="$(realpath -m "${1:-screenshots/collapse-fight}")"
mkdir -p "$OUT"
cd "$(dirname "$0")/.."
dotnet build game/Game.csproj -v q -nologo >/dev/null
[ -d game/.godot ] || godot --headless --path game --import >/dev/null 2>&1 || true

fail() { echo "UI collapse fight test failed: $1" >&2; exit 1; }
field() { [[ "$1" =~ (^| )$2=([^ ]+) ]] && echo "${BASH_REMATCH[2]}"; }
# The buildings brought down so far by how they fell: crumbled, caved in, blown apart, flattened, burnt, slumped, gone over.
fallen() { field "$1" collapses; }

# Seed 1234, west start: the meadow south-east of the town hall (open grass at 150..186 x 393..425), seen from the
# south, east to the right. Each building is put up only when its turn comes, so that nothing stands between it and
# the camera: three town halls in a row at z 394..400 (x 152..158, 163..169 and 174..180), a fourth at 152..158 x
# 408..414 and the stone tower at 172..176 x 410..414, with open grass west of it to lie down on. Every last blow
# comes from x 140, far to the west. Each shot is taken paused, and the state printed after it.
STEPS="
wait 20
key f1
key f5
building town_hall 152,394
ticks 5
camera 155,399 15 34 13
wait 5
shot $OUT/ui-fight-before.png
print
damage 155,397 10000000 blow 140,397
ticks 13
key space
wait 3
shot $OUT/ui-fight-untouched.png
print
key space
untilcollapse down
building town_hall 163,394
ticks 5
camera 166,399 15 34 13
wait 3
damage 166,397 400 blow 190,397
ticks 10
damage 166,397 400 blow 190,397
ticks 10
damage 166,397 400 blow 190,397
ticks 40
key space
wait 3
shot $OUT/ui-fight-battered.png
print
key space
damage 166,397 10000000 blow 140,397
ticks 13
key space
wait 3
shot $OUT/ui-fight-gives-way.png
print
key space
untilcollapse down
building town_hall 174,394
ticks 5
camera 177,399 15 34 13
wait 3
damage 177,397 300 undermine 200,397
ticks 40
key space
wait 3
shot $OUT/ui-fight-rammed.png
print
key space
damage 177,397 10000000 blow 140,397
ticks 10
key space
wait 3
shot $OUT/ui-fight-cut-from-under.png
print
key space
untilcollapse down
building town_hall 152,408
ticks 5
camera 155,413 15 34 13
wait 3
damage 155,411 900 fire 175,411
ticks 10
damage 155,411 900 fire 175,411
ticks 40
damage 155,411 10000000 blow 140,411
ticks 40
key space
wait 3
shot $OUT/ui-fight-burns.png
print
key space
untilcollapse down
building stone_tower 172,410
ticks 5
camera 169,409 15 34 17
wait 3
damage 174,412 400 blow 195,412
ticks 10
damage 174,412 400 blow 195,412
ticks 10
damage 174,412 400 blow 195,412
ticks 40
key space
wait 3
shot $OUT/ui-fight-tower-battered.png
print
key space
damage 174,412 10000000 blow 140,412
untilcollapse over
ticks 26
key space
wait 3
shot $OUT/ui-fight-tower.png
print
key space
untilcollapse down
ticks 30
camera 166,404 15 48 38
wait 5
shot $OUT/ui-fight-ruins.png
print
"
LOG="$OUT/ui-collapse-fight.log"
xvfb-run -a -s "-screen 0 1600x900x24" \
  godot --path game --rendering-driver opengl3 -- --test-mode --input="$STEPS" 2>&1 | grep -E "^(UI|Saved|Screenshot|Input script)" | tee "$LOG"

! grep -q '^Input script' "$LOG" || fail "a scripted step gave up waiting"
mapfile -t UI < <(grep '^UI ' "$LOG")
[ "${#UI[@]}" -eq 10 ] || fail "expected 10 UI lines, got ${#UI[@]}"
# How many buildings stand beside the town's own: one while each of the five is up, none once it is down.
TOWN=$(( $(field "${UI[0]}" buildings) - 1 ))
up() { echo $(( $(field "$1" buildings) - TOWN )); }
last() { field "$1" last_fall; }

# Before: the first hall stands whole, nothing has fallen.
[ "$TOWN" -ge 1 ] || fail "the town's own buildings are not there: ${UI[0]}"
[ "$(fallen "${UI[0]}")" = 0,0,0,0,0,0,0 ] || fail "something fell before any blow: ${UI[0]}"
[ "$(last "${UI[0]}")" = none ] || fail "a fall before any blow: ${UI[0]}"

# The hall nobody touched before: it caves in from the west, where its one blow came from.
[ "$(last "${UI[1]}")" = town_hall:CavedIn:Blow:west ] || fail "the untouched hall did not cave in from the west: ${UI[1]}"
[ "$(fallen "${UI[1]}")" = 0,1,0,0,0,0,0 ] || fail "the untouched hall is not the one thing down: ${UI[1]}"
[ "$(field "${UI[1]}" wrecks)" -eq 1 ] || fail "the untouched hall is not coming down: ${UI[1]}"
[ "$(up "${UI[1]}")" -eq 0 ] || fail "the untouched hall still stands as a building: ${UI[1]}"

# The hall battered from the east: it stands, broken on that side; then the same blow from the west, and it gives
# way on the east.
[ "$(up "${UI[2]}")" -eq 1 ] || fail "the battered hall fell to the battering: ${UI[2]}"
[ "$(fallen "${UI[2]}")" = 0,1,0,0,0,0,0 ] || fail "something fell to the battering: ${UI[2]}"
[ "$(last "${UI[3]}")" = town_hall:CavedIn:Blow:east ] || fail "the battered hall did not give way on its broken side: ${UI[3]}"
[ "$(fallen "${UI[3]}")" = 0,2,0,0,0,0,0 ] || fail "the battered hall did not cave in: ${UI[3]}"

# The hall a ram cut from under on the east: it stands, some of its east wall gone; then the same blow, and it is cut
# from under on the east: what stands of that wall is folding in at once, before the roof has started.
[ "$(up "${UI[4]}")" -eq 1 ] || fail "the rammed hall fell to the ram: ${UI[4]}"
[ "$(last "${UI[5]}")" = town_hall:CavedIn:Undermine:east ] || fail "the rammed hall was not cut from under on the east: ${UI[5]}"
[ "$(fallen "${UI[5]}")" = 0,3,0,0,0,0,0 ] || fail "the rammed hall did not cave in: ${UI[5]}"
[ "$(field "${UI[5]}" going_over)" -ge 1 ] || fail "no wall of the rammed hall is folding in yet: ${UI[5]}"

# The hall fire took the most of: it burns down, though a blow finished it.
[ "$(last "${UI[6]}")" = town_hall:Burnt:Fire:east ] || fail "the burnt hall did not burn down: ${UI[6]}"
[ "$(fallen "${UI[6]}")" = 0,3,0,0,1,0,0 ] || fail "the burnt hall is not the one thing burnt: ${UI[6]}"
[ "$(field "${UI[6]}" wrecks)" -eq 1 ] || fail "the burnt hall is not burning down: ${UI[6]}"

# The tower hacked at from the east: it stands, rubble of its own lying on it. Then the same blow, and it goes over
# to the west, away from its broken side, though the blow came from there.
[ "$(up "${UI[7]}")" -eq 1 ] || fail "the tower fell to the hacking: ${UI[7]}"
[ "$(last "${UI[8]}")" = stone_tower:Toppled:Blow:east:to_west ] || fail "the tower did not go over away from its broken side: ${UI[8]}"
[ "$(fallen "${UI[8]}")" = 0,3,0,0,1,0,1 ] || fail "the tower is not going over: ${UI[8]}"
[ "$(field "${UI[8]}" going_over)" -eq 1 ] || fail "the tower is not going over: ${UI[8]}"

# After: all five down, every fall drawn, and the tower went all the way over: its own rubble did not stop it.
[ "$(fallen "${UI[9]}")" = 0,3,0,0,1,0,1 ] || fail "something else fell: ${UI[9]}"
[ "$(up "${UI[9]}")" -eq 0 ] || fail "not all five buildings are gone: ${UI[9]}"
[ "$(field "${UI[9]}" wrecks)" -eq 0 ] || fail "a wreck is still coming down: ${UI[9]}"
[ "$(field "${UI[9]}" falling)" -eq 0 ] || fail "pieces are still falling: ${UI[9]}"
[ "$(field "${UI[9]}" falls)" -eq 5 ] || fail "not every fall was drawn: ${UI[9]}"
[ "$(field "${UI[9]}" went_over)" -eq 1 ] || fail "the tower did not go all the way over: ${UI[9]}"
[ "$(field "${UI[9]}" stopped_short)" -eq 0 ] || fail "the tower broke up on the way over: ${UI[9]}"
[ "$(field "${UI[9]}" cinders)" -ge 1 ] || fail "nothing of the burnt hall burned away: ${UI[9]}"
[ "$(grep -c '^Saved screenshot' "$LOG")" -eq 10 ] || fail "missing screenshots"
echo "UI collapse fight screenshot test OK: $OUT"
