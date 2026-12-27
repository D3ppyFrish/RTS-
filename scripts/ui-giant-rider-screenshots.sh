#!/usr/bin/env bash
# Scripted-input screenshot test for the giant rider on its bones (Detail/DetailedUnits.Astride.cs,
# Sculpted.Rigged.cs): an orc astride a stone giant's neck. scripts/rig-lowpoly.py (the rider hint) takes the orc off
# the giant's shoulders, rigs the giant under him as a person and gives the orc three bones of his own on the
# giant's chest: his body with his legs, his head and his axe arm. The game walks and fights the giant as it does
# any person, and the orc rides it: rocking with its stride, bringing his axe down as its fist lands, down with it
# when it falls.
# First a giant rider is put through everything in turn (--lab=reel): standing, walking, four blows, two flinches,
# its fist raised over its kill and its death. It must be on the bones of its rig file with its rider astride, and
# the blows the rider brings his axe down with and his going down with his mount are counted. Then a real fight in
# test mode (seed 1234): two giant riders set on four enemy spearmen must be drawn with their riders on bones and
# chopping. Last, with --astride=off, the rider is held as the model has him: the giant is on its bones, and no
# rider is counted.
# Saves PNGs to OUT_DIR and fails if the UI state is not as expected.
# Usage: scripts/ui-giant-rider-screenshots.sh [OUT_DIR]
set -euo pipefail
OUT="$(realpath -m "${1:-screenshots/giant-rider}")"
mkdir -p "$OUT"
cd "$(dirname "$0")/.."
dotnet build game/Game.csproj -v q -nologo >/dev/null
[ -d game/.godot ] || godot --headless --path game --import >/dev/null 2>&1 || true

fail() { echo "UI giant rider test failed: $1" >&2; exit 1; }
field() { [[ "$1" =~ (^| )$2=([^ ]+) ]] && echo "${BASH_REMATCH[2]}"; }

run() { # run LOG STEPS [EXTRA ARGS...]
  local log=$1 steps=$2
  shift 2
  xvfb-run -a -s "-screen 0 1600x900x24" \
    godot --path game --rendering-driver opengl3 -- --hud=off --plants=off --world=512x64x512 --units=0 --focus=100,276 \
      --lab=reel:giant_rider --input="$steps" "$@" 2>&1 \
    | grep -E "^(UI|Saved|Screenshot|Input script|Lab)" | tee "$log"
  ! grep -q '^Input script' "$log" || fail "a scripted step failed: $(grep '^Input script' "$log")"
}

# A round of the reel is 12 seconds: the blows fall from the fifth second to the eighth and the death from the
# ninth, so thirteen seconds on a round has gone by whenever the game came up. The lab keeps the time of the frames
# drawn, not of the match's ticks, so which moment each shot catches depends on the machine.
LOG="$OUT/ui-giant-rider.log"
run "$LOG" "
wait 20
lab -55 8 7 0 1.8
ticks 40
print
shot $OUT/ui-giant-rider-reel-1.png
ticks 120
shot $OUT/ui-giant-rider-reel-2.png
ticks 140
print
shot $OUT/ui-giant-rider-reel-3.png
"
grep -q '^Lab on bones: giant_rider$' "$LOG" || fail "the giant rider is not on the bones of its rig file: $(grep '^Lab on bones' "$LOG")"
mapfile -t UI < <(grep '^UI ' "$LOG")
[ "${#UI[@]}" -eq 2 ] || fail "expected 2 UI lines from the reel, got ${#UI[@]}"
[ "$(field "${UI[0]}" astride)" = "1" ] || fail "the rider was not drawn astride on his bones: ${UI[0]}"
[ "$(field "${UI[1]}" astride_blows)" -gt 0 ] || fail "the rider was not drawn bringing his axe down: ${UI[1]}"
[ "$(field "${UI[1]}" astride_slumps)" -gt 0 ] || fail "the rider was not drawn going down with his mount: ${UI[1]}"
[ "$(grep -c '^Saved screenshot' "$LOG")" -eq 3 ] || fail "missing screenshots"

# A real fight in test mode (seed 1234): two giant riders of yours set down on the open grass south-east of the west
# start, three columns from four enemy spearmen, go for them at once. They are set down once the game is up, so the
# fight is drawn from its first blow however long that took: each strikes every 1.75 seconds.
STEPS="
wait 20
camera 165,402 20 25 14
wait 5
spawn giant_rider 163,402 2
spawn spearman 166,402 4 1
ticks 6
print
ticks 54
shot $OUT/ui-giant-rider-fight.png
ticks 60
print
"
LOG2="$OUT/ui-giant-rider-fight.log"
xvfb-run -a -s "-screen 0 1600x900x24" \
  godot --path game --rendering-driver opengl3 -- --test-mode --hud=off ${RTS_ARGS:-} --input="$STEPS" 2>&1 \
  | grep -E "^(UI|Saved|Screenshot|Input script)" | tee "$LOG2"
! grep -q '^Input script' "$LOG2" || fail "a scripted step failed: $(grep '^Input script' "$LOG2")"
mapfile -t UI < <(grep '^UI ' "$LOG2")
[ "${#UI[@]}" -eq 2 ] || fail "expected 2 UI lines from the fight, got ${#UI[@]}"
[ "$(field "${UI[0]}" astride)" = "2" ] || fail "the two riders were not drawn astride on their bones in the fight: ${UI[0]}"
[ "$(field "${UI[1]}" astride_blows)" -gt 0 ] || fail "no rider was drawn bringing his axe down in the fight: ${UI[1]}"
[ "$(grep -c '^Saved screenshot' "$LOG2")" -eq 1 ] || fail "missing screenshots"

# With --astride=off the rider is held as the model has him: the giant under him is on its bones all the same.
LOG3="$OUT/ui-giant-rider-off.log"
run "$LOG3" "
wait 20
lab -55 8 7 0 1.8
ticks 120
print
shot $OUT/ui-giant-rider-off.png
" --astride=off
grep -q '^Lab on bones: giant_rider$' "$LOG3" || fail "the giant is not on its bones with --astride=off: $(grep '^Lab on bones' "$LOG3")"
mapfile -t UI < <(grep '^UI ' "$LOG3")
[ "${#UI[@]}" -eq 1 ] || fail "expected 1 UI line with --astride=off, got ${#UI[@]}"
[ "$(field "${UI[0]}" astride)" = "0" ] || fail "a rider was counted astride with --astride=off: ${UI[0]}"
[ "$(field "${UI[0]}" astride_blows)" = "0" ] || fail "a rider's blow was counted with --astride=off: ${UI[0]}"
[ "$(grep -c '^Saved screenshot' "$LOG3")" -eq 1 ] || fail "missing screenshots"
echo "UI giant rider screenshot test OK: $OUT"
