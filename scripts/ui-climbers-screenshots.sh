#!/usr/bin/env bash
# Scripted-input screenshot test for how units climb and jump (UnitRenderer.Climbs.cs, Detail/DetailedUnits.Climb.cs):
# the rules put a unit from the foot of a ladder or a wall to its top at a stroke, and it is drawn going up hand over
# hand, over the edge, down again, and jumping off a ledge.
# In a real match (test mode) sappers raise a ladder against the cliff by the west beach (as in ui-ladder-screenshots.sh)
# and soldiers go up it one behind the other; archers climb to their posts on a wall and down off it; and spearmen and a
# wolf rider jump down off a ledge three blocks high. Then archers climb to their posts with --climbs=off: none of it.
# Saves PNGs to OUT_DIR and fails if the UI state is not as expected.
# Usage: scripts/ui-climbers-screenshots.sh [OUT_DIR]
set -euo pipefail
OUT="$(realpath -m "${1:-screenshots/climbers}")"
mkdir -p "$OUT"
cd "$(dirname "$0")/.."
dotnet build game/Game.csproj -v q -nologo >/dev/null
[ -d game/.godot ] || godot --headless --path game --import >/dev/null 2>&1 || true

fail() { echo "UI climbers test failed: $1" >&2; exit 1; }
field() { [[ "$1" =~ (^| )$2=([^ ]+) ]] && echo "${BASH_REMATCH[2]}"; }

run() { # run LOG STEPS ARG ...: runs the steps; their UI lines are left in UI
  local log="$1" steps="$2"
  shift 2
  xvfb-run -a -s "-screen 0 1600x900x24" \
    godot --path game --rendering-driver opengl3 -- --hud=off --test-mode --factions=settlers,orcs "$@" ${RTS_ARGS:-} --input="$steps" 2>&1 \
    | grep -E "^(UI|Saved|Screenshot|Input script)" | tee "$log"
  ! grep -q '^Input script' "$log" || fail "a scripted step failed: $(grep '^Input script' "$log")"
  mapfile -t UI < <(grep '^UI ' "$log")
  [ "${#UI[@]}" -eq "$(grep -c '^print$' <<< "$steps")" ] || fail "a UI line is missing in $log: got ${#UI[@]}"
}

# Archers sent up to their posts on a wall of their own, on the open grass south-east of the town hall.
POSTS="building stone_wall 160,398 0
building stone_wall 160,399 0
building stone_wall 160,400 0
building stone_wall 160,401 0
building stone_wall 160,402 0
spawn archer 155,399 3
ticks 20
camera 158,401 300 40 18
wait 3
dragworld 152,g,396 157,g,402
wait 2
clickworld 160,g,400 right
ticks 45
camera 159,400 60 18 9
wait 3
shot $OUT/ui-climbers-posts.png
ticks 80
print"

run "$OUT/ui-climbers-match.log" "
wait 20
key f1
spawn sapper 98,122 4 0
ticks 6
camera 100,124 20 50 26
wait 3
clickunit 1
clickunit 2 shift
clickunit 3 shift
wait 2
key shift+k
wait 2
dragworld 103,g,122 107,g,122
wait 3
ticks 200
spawn spearman 97,119 4 0
spawn archer 97,124 2 0
ticks 6
key escape
dragworld 92,g,116 102,g,127
wait 2
clickworld 110,g,122 right
ticks 32
camera 104,122 60 40 8
wait 3
shot $OUT/ui-climbers-ladder.png
print
ticks 90
print
$POSTS
camera 158,401 300 40 18
wait 2
clickworld 155,g,407 right
ticks 60
print
blocks 146,g0,395 152,g3,403 Stone
spawn spearman 149,398 2 0
spawn wolf_rider 149,401 1 0
ticks 10
camera 148,400 300 40 18
wait 3
clickunit 1
clickunit 2 shift
clickunit 3 shift
wait 1
clickworld 140,g,399 right
camera 145,399 60 14 7
ticks 11
wait 1
shot $OUT/ui-climbers-jump.png
ticks 40
print
"
[ "$(field "${UI[0]}" on_faces)" -ge 1 ] || fail "nobody is on the ladder: ${UI[0]}"
[ "$(field "${UI[1]}" ladder_climbs)" -ge 5 ] || fail "the soldiers did not go up the ladder: ${UI[1]}"
[ "$(field "${UI[1]}" most_on_faces)" -ge 2 ] || fail "they did not go up it one behind the other: ${UI[1]}"
[ "$(field "${UI[1]}" on_faces)" = "0" ] || fail "somebody is still on the ladder: ${UI[1]}"
[ "$(field "${UI[2]}" climbed_up)" -ge "$(($(field "${UI[1]}" climbed_up) + 1))" ] || fail "no archer climbed to its post: ${UI[2]}"
[ "$(field "${UI[2]}" ladder_climbs)" = "$(field "${UI[1]}" ladder_climbs)" ] || fail "a post was climbed to by a ladder: ${UI[2]}"
[ "$(field "${UI[3]}" climbed_down)" -ge "$(($(field "${UI[2]}" climbed_down) + 1))" ] || fail "no archer climbed down off the wall: ${UI[3]}"
[ "$(field "${UI[4]}" jumps_down)" -ge "$(($(field "${UI[3]}" jumps_down) + 2))" ] || fail "nobody jumped down off the ledge: ${UI[4]}"
late="$(field "${UI[4]}" climb_late)"
[ "${late%.*}" -lt 4 ] || fail "somebody was drawn on a face long after the rules had it over: ${UI[4]}"

run "$OUT/ui-climbers-off.log" "
wait 20
key f1
${POSTS/climbers-posts/climbers-off}
" --climbs=off
[ "$(field "${UI[0]}" on_walls)" -ge 1 ] || fail "no archer got to its post: ${UI[0]}"
[ "$(field "${UI[0]}" climbed_up)" = "0" ] && [ "$(field "${UI[0]}" most_on_faces)" = "0" ] || fail "units were drawn climbing with --climbs=off: ${UI[0]}"
echo "UI climbers screenshot test OK: $OUT"
