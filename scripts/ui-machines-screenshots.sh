#!/usr/bin/env bash
# Scripted-input screenshot test for the siege engines' moving parts and their crews (Detail/DetailedUnits.Machines.cs,
# DetailedUnits.Crew.cs, Sculpted.Machines.cs): scripts/restyle/machines.py builds the catapult, the battering ram and
# the siege tower out of parts that turn, slide and hang on one another, and the game rolls them on their wheels,
# throws and winds down the catapult's arm, swings the ram's log, winds up the tower's storeys and drops its bridge,
# with a crew of the owner's workers at each.
# First a real siege in test mode (seed 1234): an Orc stone wall with a gate in it across the open grass, a tower sent
# to the wall's foot, a catapult at the wall and a ram at the gate. Every one must be drawn with its parts and its
# crew, and the turns of a wheel, shots, blows, pulls at a windlass, storeys wound up and bridges dropped are counted.
# Out of the camera's view an engine is drawn in one piece with its crew standing at it, as more of the owner's plain
# workers. With the camera turned away from the engines and the town, the ten of them are more than the room made for
# the town's eight workers (four more are spawned for it), and all ten must still be drawn (see Grow in UnitRenderer.cs).
# Then all three are wrecked over and over in the lab (--lab=die), and must come apart. Last, with --crews=off nobody
# is at them, and with --machines=off they are drawn in one piece as before.
# Saves PNGs to OUT_DIR and fails if the UI state is not as expected.
# Usage: scripts/ui-machines-screenshots.sh [OUT_DIR]
set -euo pipefail
OUT="$(realpath -m "${1:-screenshots/machines}")"
mkdir -p "$OUT"
cd "$(dirname "$0")/.."
dotnet build game/Game.csproj -v q -nologo >/dev/null
[ -d game/.godot ] || godot --headless --path game --import >/dev/null 2>&1 || true

fail() { echo "UI machines test failed: $1" >&2; exit 1; }
field() { [[ "$1" =~ (^| )$2=([^ ]+) ]] && echo "${BASH_REMATCH[2]}"; }

# Open grass south-east of the west town hall (152..176 x 393..412): the wall runs along x = 170 from z = 392 to 408,
# its gate at 399.
WALL=""
for z in $(seq 392 398) $(seq 400 408); do WALL+="building stone_wall 170,$z 1"$'\n'; done
send() { # send X,Z TOX,TOZ: select what stands round X,Z and right-click TOX,TOZ, both in view
  local x=${1%,*} z=${1#*,}
  echo "camera $(((x + ${2%,*}) / 2)),$z 20 50 18
wait 3
dragworld $((x - 3)),g,$((z - 2)) $((x + 3)),g,$((z + 2))
wait 2
clickworld ${2%,*},g,${2#*,} right
wait 2"
}
STEPS="
wait 20
clickui test_tab_world
${WALL}building stone_gate 170,399 1
spawn catapult 158,405
spawn battering_ram 161,399
spawn siege_tower 166,394
spawn worker 153,410 4
ticks 10
key f1
$(send 166,394 169,394)
$(send 158,405 170,406)
$(send 161,399 170,399)
camera 164,399 20 42 15
ticks 110
print
shot $OUT/ui-machines-siege.png
camera 167,399 14 24 7
wait 3
shot $OUT/ui-machines-ram.png
camera 158,405 215 30 8
wait 3
shot $OUT/ui-machines-catapult.png
camera 168,395 160 30 10
ticks 200
print
shot $OUT/ui-machines-tower.png
camera 230,399 20 42 15
wait 3
print
shot $OUT/ui-machines-away.png
"
LOG="$OUT/ui-machines.log"
xvfb-run -a -s "-screen 0 1600x900x24" \
  godot --path game --rendering-driver opengl3 -- --test-mode --hud=off --factions=settlers,orcs ${RTS_ARGS:-} --input="$STEPS" 2>&1 \
  | grep -E "^(UI|Saved|Screenshot|Input script)" | tee "$LOG"
! grep -q '^Input script' "$LOG" || fail "a scripted step failed: $(grep '^Input script' "$LOG")"
mapfile -t UI < <(grep '^UI ' "$LOG")
[ "${#UI[@]}" -eq 3 ] || fail "expected 3 UI lines from the siege, got ${#UI[@]}"
[ "$(field "${UI[0]}" machine_rigs)" = "7" ] || fail "expected the parts of 7 machines read (the three siege engines, the cart, a pack, what workers carry and the tools of their trades): ${UI[0]}"
[ "$(field "${UI[0]}" machines)" = "3" ] || fail "the three engines were not drawn with their parts: ${UI[0]}"
[ "$(field "${UI[0]}" machine_crew)" = "10" ] || fail "expected a crew of ten (two, four and four): ${UI[0]}"
[ "$(field "${UI[0]}" wheel_turns)" -gt 0 ] || fail "no wheel turned as they rolled up: ${UI[0]}"
[ "$(field "${UI[1]}" arm_shots)" -gt 0 ] || fail "the catapult's arm was not drawn letting fly: ${UI[1]}"
[ "$(field "${UI[1]}" winding_pulls)" -gt 0 ] || fail "nobody was drawn winding: ${UI[1]}"
[ "$(field "${UI[1]}" log_blows)" -gt 0 ] || fail "the ram's log was not drawn striking the gate: ${UI[1]}"
[ "$(field "${UI[1]}" siege_towers_down)" = "1" ] || fail "the siege tower did not let its bridge down: ${UI[1]}"
[ "$(field "${UI[1]}" storeys_raised)" -gt 0 ] || fail "the tower's storeys were not drawn winding up: ${UI[1]}"
[ "$(field "${UI[1]}" bridges_dropped)" -gt 0 ] || fail "the tower's bridge was not drawn dropping: ${UI[1]}"
[ "$(field "${UI[2]}" machines)" = "0" ] || fail "an engine out of view was still drawn with its parts: ${UI[2]}"
[ "$(field "${UI[2]}" far_crew)" = "10" ] || fail "the crew of ten were not drawn standing at their engines out of view: ${UI[2]}"
[ "$(grep -c '^Saved screenshot' "$LOG")" -eq 5 ] || fail "missing screenshots"

lab() { # lab LOG STEPS [EXTRA ARGS...]: the three in a row, destroyed again and again
  local log=$1 steps=$2
  shift 2
  xvfb-run -a -s "-screen 0 1600x900x24" \
    godot --path game --rendering-driver opengl3 -- --hud=off --plants=off --world=512x64x512 --units=0 --focus=100,276 \
      --lab=die:catapult,battering_ram,siege_tower --lab-gap=5 --input="$steps" "$@" 2>&1 \
    | grep -E "^(UI|Saved|Screenshot|Input script|Lab)" | tee "$log"
  ! grep -q '^Input script' "$log" || fail "a scripted step failed: $(grep '^Input script' "$log")"
  mapfile -t UI < <(grep '^UI ' "$log")
  [ "${#UI[@]}" -eq 1 ] || fail "expected 1 UI line in $log, got ${#UI[@]}"
  [ "$(grep -c '^Saved screenshot' "$log")" -eq 1 ] || fail "missing the screenshot of $log"
}

lab "$OUT/ui-machines-wrecks.log" "
wait 20
lab 30 25 9 1
ticks 60
shot $OUT/ui-machines-wrecks.png
print
"
[ "$(field "${UI[0]}" machines)" = "3" ] || fail "the three engines were not drawn with their parts in the lab: ${UI[0]}"
[ "$(field "${UI[0]}" machine_wrecks)" -ge 3 ] || fail "they did not come apart when destroyed: ${UI[0]}"

lab "$OUT/ui-machines-nobody.log" "
wait 20
lab 30 25 9 1
ticks 10
shot $OUT/ui-machines-nobody.png
print
" --crews=off
[ "$(field "${UI[0]}" machines)" = "3" ] || fail "the engines were not drawn with their parts with --crews=off: ${UI[0]}"
[ "$(field "${UI[0]}" machine_crew)" = "0" ] || fail "somebody is at them with --crews=off: ${UI[0]}"

lab "$OUT/ui-machines-off.log" "
wait 20
lab 30 25 9 1
ticks 10
shot $OUT/ui-machines-off.png
print
" --machines=off
[ "$(field "${UI[0]}" machine_rigs)" = "0" ] || fail "a machine's parts were read with --machines=off: ${UI[0]}"
[ "$(field "${UI[0]}" machines)" = "0" ] || fail "an engine was drawn with its parts with --machines=off: ${UI[0]}"
echo "UI machines screenshot test OK: $OUT"
