#!/usr/bin/env bash
# Scripted-input screenshot test for the giant hornet on its bones (Detail/DetailedUnits.Hoverers.cs,
# Sculpted.Hoverers.cs): scripts/rig-hoverer.py cuts the one model that hangs in the air into a body, an abdomen in
# two pieces with the sting, a head, four wings and five legs with knees, and the game beats its wings, darts it
# from place to place in the air, hangs its legs under it, drives its sting in under it and drops it dead on its back.
# First a hornet is put through everything in turn (--lab=reel): hovering, flying along, blows, a flinch, climbing
# over its kill and its death. It must be on a hoverer's eighteen bones, and the wing beats begun and the frames it
# was drawn flying along, in a blow, dying and down on the ground are counted. Then a real fight in test mode (seed
# 1234): three hornets set on three spearmen on the open grass must be drawn on their bones and stinging. Then with --wings=off
# its wings are held still (no beats), and last, with --hoverers=off, it is drawn in one piece as before.
# Saves PNGs to OUT_DIR and fails if the UI state is not as expected.
# Usage: scripts/ui-hornet-screenshots.sh [OUT_DIR]
set -euo pipefail
OUT="$(realpath -m "${1:-screenshots/hornet}")"
mkdir -p "$OUT"
cd "$(dirname "$0")/.."
dotnet build game/Game.csproj -v q -nologo >/dev/null
[ -d game/.godot ] || godot --headless --path game --import >/dev/null 2>&1 || true

fail() { echo "UI hornet test failed: $1" >&2; exit 1; }
field() { [[ "$1" =~ (^| )$2=([^ ]+) ]] && echo "${BASH_REMATCH[2]}"; }

run() { # run LOG STEPS [EXTRA ARGS...]
  local log=$1 steps=$2
  shift 2
  xvfb-run -a -s "-screen 0 1600x900x24" \
    godot --path game --rendering-driver opengl3 -- --hud=off --plants=off --world=512x64x512 --units=0 --focus=100,276 \
      --lab=reel:giant_hornet --input="$steps" "$@" 2>&1 \
    | grep -E "^(UI|Saved|Screenshot|Input script|Lab)" | tee "$log"
  ! grep -q '^Input script' "$log" || fail "a scripted step failed: $(grep '^Input script' "$log")"
}

# A round of the reel is 12 seconds: hovering, flying along, four blows (the last a finishing one), two flinches,
# climbing over its kill, and its death.
LOG="$OUT/ui-hornet.log"
run "$LOG" "
wait 20
lab 80 10 1.2 0 0.3
ticks 60
print
shot $OUT/ui-hornet-reel-1.png
ticks 200
print
shot $OUT/ui-hornet-reel-2.png
"
mapfile -t UI < <(grep '^UI ' "$LOG")
[ "${#UI[@]}" -eq 2 ] || fail "expected 2 UI lines from the reel, got ${#UI[@]}"
[ "$(field "${UI[0]}" hoverer_rigs)" = "1" ] || fail "expected 1 hoverer rig read: ${UI[0]}"
[ "$(field "${UI[0]}" hoverers)" = "1" ] || fail "the hornet was not drawn on a hoverer's bones: ${UI[0]}"
[ "$(field "${UI[0]}" hoverer_bones)" = "18" ] || fail "expected eighteen bones (body, abdomen and sting, head, four wings, five legs of two): ${UI[0]}"
[ "$(field "${UI[0]}" hoverer_beats)" -gt 0 ] || fail "the hornet's wings were not drawn beating: ${UI[0]}"
[ "$(field "${UI[1]}" hoverer_flights)" -gt 0 ] || fail "the hornet was not drawn flying along: ${UI[1]}"
[ "$(field "${UI[1]}" hoverer_stabs)" -gt 0 ] || fail "the hornet was not drawn stinging: ${UI[1]}"
[ "$(field "${UI[1]}" hoverer_falls)" -gt 0 ] || fail "the hornet was not drawn dying: ${UI[1]}"
[ "$(field "${UI[1]}" hoverer_down)" -gt 0 ] || fail "the dead hornet was not drawn down on the ground: ${UI[1]}"
[ "$(grep -c '^Saved screenshot' "$LOG")" -eq 2 ] || fail "missing screenshots"

# A real fight in test mode (seed 1234): three hornets of yours set down on the open grass south-east of the west
# start, three columns from three enemy spearmen, go for them at once. They are set down once the game is up, so the
# fight is drawn from its first blow however long that took: each stings every 0.8 seconds for as long as it lives.
STEPS="
wait 20
camera 165,399 20 30 5
wait 5
spawn giant_hornet 163,402 3
spawn spearman 166,402 3 1
ticks 6
print
shot $OUT/ui-hornet-fight.png
ticks 40
print
"
LOG2="$OUT/ui-hornet-fight.log"
xvfb-run -a -s "-screen 0 1600x900x24" \
  godot --path game --rendering-driver opengl3 -- --test-mode --hud=off ${RTS_ARGS:-} --input="$STEPS" 2>&1 \
  | grep -E "^(UI|Saved|Screenshot|Input script)" | tee "$LOG2"
! grep -q '^Input script' "$LOG2" || fail "a scripted step failed: $(grep '^Input script' "$LOG2")"
mapfile -t UI < <(grep '^UI ' "$LOG2")
[ "${#UI[@]}" -eq 2 ] || fail "expected 2 UI lines from the fight, got ${#UI[@]}"
[ "$(field "${UI[0]}" hoverers)" = "3" ] || fail "the three hornets were not drawn on their bones in the fight: ${UI[0]}"
[ "$(field "${UI[1]}" hoverer_stabs)" -gt 0 ] || fail "no hornet was drawn stinging in the fight: ${UI[1]}"
[ "$(grep -c '^Saved screenshot' "$LOG2")" -eq 1 ] || fail "missing screenshots"

# With --wings=off its wings are held still: it is on its bones, and no beat begins.
LOG3="$OUT/ui-hornet-still.log"
run "$LOG3" "
wait 20
lab 80 10 1.2 0 0.3
ticks 40
print
shot $OUT/ui-hornet-still.png
" --wings=off
mapfile -t UI < <(grep '^UI ' "$LOG3")
[ "${#UI[@]}" -eq 1 ] || fail "expected 1 UI line with the wings held still, got ${#UI[@]}"
[ "$(field "${UI[0]}" hoverers)" = "1" ] || fail "the hornet was not drawn on its bones with --wings=off: ${UI[0]}"
[ "$(field "${UI[0]}" hoverer_beats)" = "0" ] || fail "its wings beat with --wings=off: ${UI[0]}"
[ "$(grep -c '^Saved screenshot' "$LOG3")" -eq 1 ] || fail "missing screenshots"

# With --hoverers=off it is given no bones: it is drawn in one piece, as before.
LOG4="$OUT/ui-hornet-off.log"
run "$LOG4" "
wait 20
lab 80 10 1.2 0 0.3
ticks 20
print
shot $OUT/ui-hornet-off.png
" --hoverers=off
mapfile -t UI < <(grep '^UI ' "$LOG4")
[ "${#UI[@]}" -eq 1 ] || fail "expected 1 UI line with the bones off, got ${#UI[@]}"
[ "$(field "${UI[0]}" hoverer_rigs)" = "0" ] || fail "a hoverer rig was read with --hoverers=off: ${UI[0]}"
[ "$(field "${UI[0]}" hoverers)" = "0" ] || fail "the hornet was drawn on its bones with --hoverers=off: ${UI[0]}"
[ "$(grep -c '^Saved screenshot' "$LOG4")" -eq 1 ] || fail "missing screenshots"
echo "UI hornet screenshot test OK: $OUT"
