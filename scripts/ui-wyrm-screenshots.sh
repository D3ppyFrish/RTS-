#!/usr/bin/env bash
# Scripted-input screenshot test for the cave wyrm on its bones (Detail/DetailedUnits.Serpents.cs,
# Sculpted.Serpents.cs): scripts/rig-serpent.py cuts the one model with no legs into a chest, six pieces of body back
# to the tail tip, three of neck, a head and a jaw, and the game winds it along the ground, carries its head on its
# neck, coils it to strike with its jaws and rolls it over dead.
# First a wyrm is put through everything in turn (--lab=reel): standing, winding along, blows, a flinch, rearing over
# its kill and its death. It must be on a serpent's twelve bones, and the frames it was drawn winding along, in a
# blow, with its jaws wide and dying are counted. Then one is put through a boss's three kinds of telegraphed move
# (--lab=moves: round itself, on a foe, thrown far), each wound up and landed, and those frames are counted. Then a
# real fight in test mode (seed 1234): a wild cave wyrm set down by knights on the open grass winds up its tail sweep
# as the match says it does (boss_windups), and is drawn doing it (serpent_moves). Last, with --serpents=off, it is
# drawn in one piece as before. Saves PNGs to OUT_DIR and fails if the UI state is not as expected.
# Usage: scripts/ui-wyrm-screenshots.sh [OUT_DIR]
set -euo pipefail
OUT="$(realpath -m "${1:-screenshots/wyrm}")"
mkdir -p "$OUT"
cd "$(dirname "$0")/.."
dotnet build game/Game.csproj -v q -nologo >/dev/null
[ -d game/.godot ] || godot --headless --path game --import >/dev/null 2>&1 || true

fail() { echo "UI wyrm test failed: $1" >&2; exit 1; }
field() { [[ "$1" =~ (^| )$2=([^ ]+) ]] && echo "${BASH_REMATCH[2]}"; }

run() { # run LOG MODE STEPS [EXTRA ARGS...]
  local log=$1 mode=$2 steps=$3
  shift 3
  xvfb-run -a -s "-screen 0 1600x900x24" \
    godot --path game --rendering-driver opengl3 -- --hud=off --plants=off --world=512x64x512 --units=0 --focus=100,276 \
      --lab=$mode:cave_wyrm --input="$steps" "$@" 2>&1 \
    | grep -E "^(UI|Saved|Screenshot|Input script|Lab)" | tee "$log"
  ! grep -q '^Input script' "$log" || fail "a scripted step failed: $(grep '^Input script' "$log")"
}

# A round of the reel is 12 seconds: standing, winding along, four blows (the last a finishing one), two flinches,
# rearing over its kill, and its death.
LOG="$OUT/ui-wyrm.log"
run "$LOG" reel "
wait 20
lab 60 16 4.5 0 0.5
ticks 60
print
shot $OUT/ui-wyrm-reel-1.png
ticks 200
print
shot $OUT/ui-wyrm-reel-2.png
"
mapfile -t UI < <(grep '^UI ' "$LOG")
[ "${#UI[@]}" -eq 2 ] || fail "expected 2 UI lines from the reel, got ${#UI[@]}"
[ "$(field "${UI[0]}" serpent_rigs)" = "1" ] || fail "expected 1 serpent rig read: ${UI[0]}"
[ "$(field "${UI[0]}" serpents)" = "1" ] || fail "the wyrm was not drawn on a serpent's bones: ${UI[0]}"
[ "$(field "${UI[0]}" serpent_bones)" = "12" ] || fail "expected twelve bones (chest, six of body, three of neck, head, jaw): ${UI[0]}"
[ "$(field "${UI[1]}" serpent_winds)" -gt 0 ] || fail "the wyrm was not drawn winding along: ${UI[1]}"
[ "$(field "${UI[1]}" serpent_blows)" -gt 0 ] || fail "the wyrm was not drawn striking: ${UI[1]}"
[ "$(field "${UI[1]}" serpent_gapes)" -gt 0 ] || fail "the wyrm was not drawn with its jaws wide: ${UI[1]}"
[ "$(field "${UI[1]}" serpent_falls)" -gt 0 ] || fail "the wyrm was not drawn dying: ${UI[1]}"
[ "$(field "${UI[1]}" serpent_moves)" = "0" ] || fail "a boss's move was drawn with none wound up: ${UI[1]}"
[ "$(grep -c '^Saved screenshot' "$LOG")" -eq 2 ] || fail "missing screenshots"

# A boss's moves in turn, four seconds each: its tail swept round itself, its head brought down on a foe, shards
# thrown far.
LOG2="$OUT/ui-wyrm-moves.log"
run "$LOG2" moves "
wait 20
lab 60 16 4.5 0 0.5
ticks 100
print
shot $OUT/ui-wyrm-moves.png
"
mapfile -t UI < <(grep '^UI ' "$LOG2")
[ "${#UI[@]}" -eq 1 ] || fail "expected 1 UI line from the moves, got ${#UI[@]}"
[ "$(field "${UI[0]}" serpents)" = "1" ] || fail "the wyrm was not drawn on a serpent's bones: ${UI[0]}"
[ "$(field "${UI[0]}" serpent_moves)" -gt 0 ] || fail "the wyrm was not drawn winding up or landing a boss's move: ${UI[0]}"
[ "$(grep -c '^Saved screenshot' "$LOG2")" -eq 1 ] || fail "missing screenshots"

# A real fight: knights on the open grass south-east of the west start, holding their ground, and a wild cave wyrm
# seven columns south of them. Once it fights it winds up its tail sweep within seconds.
STEPS="
wait 20
camera 166,404 30 50 30
wait 5
spawn knight 164,402 8 0
spawn cave_wyrm 166,409 1 7
ticks 2
key escape
dragworld 160,g,398 168,g,405
key v
clickworld 166,g,409 right
camera 166,406 210 38 14
untilboss windup 1200
ticks 8
print
shot $OUT/ui-wyrm-windup.png
untilboss landed 200
ticks 4
print
shot $OUT/ui-wyrm-sweep.png
"
LOG3="$OUT/ui-wyrm-fight.log"
xvfb-run -a -s "-screen 0 1600x900x24" \
  godot --path game --rendering-driver opengl3 -- --test-mode ${RTS_ARGS:-} --input="$STEPS" 2>&1 \
  | grep -E "^(UI|Saved|Screenshot|Input script)" | tee "$LOG3"
! grep -q '^Input script' "$LOG3" || fail "a scripted step found nothing to click or waited in vain: $(grep '^Input script' "$LOG3")"
mapfile -t UI < <(grep '^UI ' "$LOG3")
[ "${#UI[@]}" -eq 2 ] || fail "expected 2 UI lines from the fight, got ${#UI[@]}"
[ "$(field "${UI[0]}" boss_windups)" -ge 1 ] || fail "the wyrm is not winding up a move: ${UI[0]}"
[ "$(field "${UI[0]}" serpents)" -ge 1 ] || fail "the wyrm was not drawn on its bones in the fight: ${UI[0]}"
[ "$(field "${UI[0]}" serpent_moves)" -gt 0 ] || fail "the wyrm was not drawn winding up the move the match says it is: ${UI[0]}"
[ "$(field "${UI[1]}" boss_moves)" -ge 1 ] || fail "the wyrm's move did not land: ${UI[1]}"
[ "$(field "${UI[1]}" serpent_moves)" -gt "$(field "${UI[0]}" serpent_moves)" ] || fail "the wyrm was not drawn landing its move: ${UI[1]}"
[ "$(grep -c '^Saved screenshot' "$LOG3")" -eq 2 ] || fail "missing screenshots"

# With --serpents=off it is given no bones: it is drawn in one piece, as before.
LOG4="$OUT/ui-wyrm-off.log"
run "$LOG4" reel "
wait 20
lab 60 16 4.5 0 0.5
ticks 20
print
shot $OUT/ui-wyrm-off.png
" --serpents=off
mapfile -t UI < <(grep '^UI ' "$LOG4")
[ "${#UI[@]}" -eq 1 ] || fail "expected 1 UI line with the bones off, got ${#UI[@]}"
[ "$(field "${UI[0]}" serpent_rigs)" = "0" ] || fail "a serpent rig was read with --serpents=off: ${UI[0]}"
[ "$(field "${UI[0]}" serpents)" = "0" ] || fail "the wyrm was drawn on its bones with --serpents=off: ${UI[0]}"
[ "$(grep -c '^Saved screenshot' "$LOG4")" -eq 1 ] || fail "missing screenshots"
echo "UI wyrm screenshot test OK: $OUT"
