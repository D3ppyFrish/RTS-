#!/usr/bin/env bash
# Scripted-input screenshot test for a house breaking in stages while it still stands (see CombatSystem.Frames.cs
# and PhysicsSystem.Frames.cs), in test mode. A town hall is battered from the west: the stretch of its west wall
# between the corner posts folds in with the roof it carried, and the hall stands; battered on, its roof falls in,
# and the shell stands; battered on, the shell caves in. Then a large house is burnt from the west: its timber west
# wall burns down where it stands with flames on it, then its thatch roof burns through, then the house burns down.
# Saves PNGs to OUT_DIR and fails if the UI state is not as expected.
# Usage: scripts/ui-collapse-stages-screenshots.sh [OUT_DIR]
set -euo pipefail
OUT="$(realpath -m "${1:-screenshots/collapse-stages}")"
mkdir -p "$OUT"
cd "$(dirname "$0")/.."
dotnet build game/Game.csproj -v q -nologo >/dev/null
[ -d game/.godot ] || godot --headless --path game --import >/dev/null 2>&1 || true

fail() { echo "UI collapse stages test failed: $1" >&2; exit 1; }
field() { [[ "$1" =~ (^| )$2=([^ ]+) ]] && echo "${BASH_REMATCH[2]}"; }

# N blows of 40 on the town hall from the west, one every 2 ticks.
blows() { for _ in $(seq "$1"); do printf 'damage 155,397 40 blow 140,397\nticks 2\n'; done; }
# N licks of fire of 30 on the large house from the west, one every 2 ticks.
burns() { for _ in $(seq "$1"); do printf 'damage 169,397 30 fire 154,397\nticks 2\n'; done; }

# Seed 1234, west start: the meadow south-east of the town hall (open grass at 150..186 x 393..425), seen from the
# south-west, so that the west walls show. The hall stands at 152..158 x 394..400; once it is down the large house
# is put up at 166..171 x 394..399. Each shot is taken paused, and the state printed after it.
STEPS="
wait 20
key f1
key f5
building town_hall 152,394
ticks 5
camera 155,397 50 32 10
wait 5
shot $OUT/ui-stages-whole.png
print
$(blows 14)
untilcollapse bay 1
ticks 6
key space
wait 3
shot $OUT/ui-stages-wall-folds.png
print
key space
ticks 60
$(blows 48)
untilcollapse roof 1
ticks 6
key space
wait 3
shot $OUT/ui-stages-roof-falls.png
print
key space
ticks 60
key space
wait 3
shot $OUT/ui-stages-shell.png
print
key space
$(blows 21)
untilcollapse wreck 1
ticks 12
key space
wait 3
shot $OUT/ui-stages-caves-in.png
print
key space
untilcollapse down
building large_house 166,394
ticks 5
camera 169,397 50 32 9
wait 3
$(burns 6)
untilcollapse bay 2
ticks 2
key space
wait 3
shot $OUT/ui-stages-wall-burns.png
print
key space
ticks 40
$(burns 24)
untilcollapse roof 2
ticks 2
key space
wait 3
shot $OUT/ui-stages-roof-burns.png
print
key space
$(burns 10)
untilcollapse wreck 1
untilcollapse down
ticks 30
camera 162,397 50 40 20
wait 5
shot $OUT/ui-stages-ruins.png
print
"
LOG="$OUT/ui-collapse-stages.log"
xvfb-run -a -s "-screen 0 1600x900x24" \
  godot --path game --rendering-driver opengl3 -- --test-mode --input="$STEPS" 2>&1 | grep -E "^(UI|Saved|Screenshot|Input script)" | tee "$LOG"

! grep -q '^Input script' "$LOG" || fail "a scripted step gave up waiting"
mapfile -t UI < <(grep '^UI ' "$LOG")
[ "${#UI[@]}" -eq 8 ] || fail "expected 8 UI lines, got ${#UI[@]}"
# How many buildings stand beside the town's own: one while the hall or the house is up, none once it is down.
TOWN=$(( $(field "${UI[0]}" buildings) - 1 ))
up() { echo $(( $(field "$1" buildings) - TOWN )); }
# Walls folded in and roofs fallen in on buildings that stood, parts of them that burned, so far.
stages() { echo "$(field "$1" bays_folded),$(field "$1" roofs_fell_in),$(field "$1" parts_burnt)"; }
# What stands opened now: walls breached, roofs down, and what the first such building's panel says.
opened() { echo "$(field "$1" walls_breached),$(field "$1" roofs_down),$(field "$1" panel_says)"; }

# Before: the hall stands whole.
[ "$TOWN" -ge 1 ] || fail "the town's own buildings are not there: ${UI[0]}"
[ "$(stages "${UI[0]}")" = 0,0,0 ] || fail "something gave way before any blow: ${UI[0]}"
[ "$(opened "${UI[0]}")" = 0,0,none ] || fail "something stands opened before any blow: ${UI[0]}"
[ "$(field "${UI[0]}" collapses)" = 0,0,0,0,0,0,0 ] || fail "something fell before any blow: ${UI[0]}"

# The west wall folds in, and the hall stands: one wall breached, its roof up, the wall still going over.
[ "$(stages "${UI[1]}")" = 1,0,0 ] || fail "the hall's west wall did not fold in, and nothing else: ${UI[1]}"
[ "$(opened "${UI[1]}")" = 1,0,A_wall_is_breached ] || fail "the hall's panel does not say a wall is breached: ${UI[1]}"
[ "$(up "${UI[1]}")" -eq 1 ] || fail "the hall fell when its wall folded in: ${UI[1]}"
[ "$(field "${UI[1]}" gave_way)" -eq 1 ] || fail "the wall folding in was not drawn: ${UI[1]}"
[ "$(field "${UI[1]}" going_over)" -ge 1 ] || fail "no wall is folding in: ${UI[1]}"
[ "$(field "${UI[1]}" collapses)" = 0,0,0,0,0,0,0 ] || fail "something fell with the wall: ${UI[1]}"

# Battered on, its roof falls in, and the shell stands: the roof is coming down in pieces.
[ "$(stages "${UI[2]}")" = 1,1,0 ] || fail "the hall's roof did not fall in: ${UI[2]}"
[ "$(opened "${UI[2]}")" = 1,1,Its_roof_has_fallen_in_and_a_wall_is_breached ] || fail "the hall's panel does not say its roof has fallen in: ${UI[2]}"
[ "$(up "${UI[2]}")" -eq 1 ] || fail "the hall fell when its roof fell in: ${UI[2]}"
[ "$(field "${UI[2]}" gave_way)" -eq 2 ] || fail "the roof falling in was not drawn: ${UI[2]}"
[ "$(field "${UI[2]}" falling)" -ge 1 ] || fail "nothing of the roof is falling: ${UI[2]}"

# The shell: all of the roof is down inside the walls, and the hall still stands.
[ "$(up "${UI[3]}")" -eq 1 ] || fail "the shell does not stand: ${UI[3]}"
[ "$(field "${UI[3]}" falling)" -eq 0 ] || fail "pieces of the roof are still falling: ${UI[3]}"
[ "$(field "${UI[3]}" collapses)" = 0,0,0,0,0,0,0 ] || fail "something fell while the shell stood: ${UI[3]}"

# Battered on, the shell caves in from the west.
[ "$(field "${UI[4]}" last_fall)" = town_hall:CavedIn:Blow:west ] || fail "the shell did not cave in from the west: ${UI[4]}"
[ "$(field "${UI[4]}" collapses)" = 0,1,0,0,0,0,0 ] || fail "the hall is not the one thing down: ${UI[4]}"
[ "$(field "${UI[4]}" wrecks)" -eq 1 ] || fail "the hall is not coming down: ${UI[4]}"
[ "$(up "${UI[4]}")" -eq 0 ] || fail "the hall still stands as a building: ${UI[4]}"
[ "$(stages "${UI[4]}")" = 1,1,0 ] || fail "more of the hall gave way than one wall and the roof: ${UI[4]}"

# The large house in the fire: its timber west wall burns down where it stands, flames on it.
[ "$(stages "${UI[5]}")" = 2,1,1 ] || fail "the house's west wall did not burn: ${UI[5]}"
[ "$(opened "${UI[5]}")" = 1,0,A_wall_is_breached ] || fail "the house's panel does not say a wall is breached: ${UI[5]}"
[ "$(up "${UI[5]}")" -eq 1 ] || fail "the house fell when its wall burned: ${UI[5]}"
[ "$(field "${UI[5]}" parts_alight)" -eq 1 ] || fail "the burning wall was not drawn alight: ${UI[5]}"
[ "$(field "${UI[5]}" part_flames)" -ge 1 ] || fail "no flame stands on the burning wall: ${UI[5]}"

# Its thatch roof burns through, flames on it, and the house stands.
[ "$(stages "${UI[6]}")" = 2,2,2 ] || fail "the house's roof did not burn through: ${UI[6]}"
[ "$(opened "${UI[6]}")" = 1,1,Its_roof_has_fallen_in_and_a_wall_is_breached ] || fail "the house's panel does not say its roof has fallen in: ${UI[6]}"
[ "$(up "${UI[6]}")" -eq 1 ] || fail "the house fell when its roof burned: ${UI[6]}"
[ "$(field "${UI[6]}" parts_alight)" -eq 2 ] || fail "the burning roof was not drawn alight: ${UI[6]}"
[ "$(field "${UI[6]}" part_flames)" -ge 1 ] || fail "no flame stands on the burning roof: ${UI[6]}"

# After: the house has burnt down, another wall of it burning on the way; everything lies still.
[ "$(field "${UI[7]}" last_fall)" = large_house:Burnt:Fire:west ] || fail "the house did not burn down: ${UI[7]}"
[ "$(field "${UI[7]}" collapses)" = 0,1,0,0,1,0,0 ] || fail "the hall and the house are not the two things down: ${UI[7]}"
[ "$(stages "${UI[7]}")" = 3,2,3 ] || fail "a second wall of the house did not burn: ${UI[7]}"
[ "$(opened "${UI[7]}")" = 0,0,none ] || fail "something still stands opened: ${UI[7]}"
[ "$(up "${UI[7]}")" -eq 0 ] || fail "not both buildings are gone: ${UI[7]}"
[ "$(field "${UI[7]}" wrecks)" -eq 0 ] || fail "a wreck is still coming down: ${UI[7]}"
[ "$(field "${UI[7]}" falling)" -eq 0 ] || fail "pieces are still falling: ${UI[7]}"
[ "$(field "${UI[7]}" falls)" -eq 2 ] || fail "not every fall was drawn: ${UI[7]}"
[ "$(field "${UI[7]}" cinders)" -ge 1 ] || fail "nothing of the house burned away: ${UI[7]}"
[ "$(grep -c '^Saved screenshot' "$LOG")" -eq 8 ] || fail "missing screenshots"
echo "UI collapse stages screenshot test OK: $OUT"
