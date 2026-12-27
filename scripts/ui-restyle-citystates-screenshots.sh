#!/usr/bin/env bash
# Look check for the city-states' restyled troops (issue #303): the goblin cutthroat, slinger and keg bomber, the
# ogre brute and hurler, the troll, the kobold digger and spear, the merfolk trident and harpooner and the centaur
# archer and lancer, in one row south of the west start, shot close up. The centaurs are Sawyer's horse rider made
# over (scripts/restyle/citystates.py); the goblins, ogres, kobolds, troll and merfolk the rigged Meshy Orcs,
# Reptilians and Elves reshaped (scripts/restyle/reshape.py). Then those ten strike and fall in the lab, and must be
# drawn on the bones of their rig files.
# Usage: scripts/ui-restyle-citystates-screenshots.sh [OUT_DIR]
# CI: skip (close-up look check, run by hand when the looks change)
set -euo pipefail
OUT="$(realpath -m "${1:-screenshots/restyle-citystates}")"
mkdir -p "$OUT"
cd "$(dirname "$0")/.."
dotnet build game/Game.csproj -v q -nologo >/dev/null
[ -d game/.godot ] || godot --headless --path game --import >/dev/null 2>&1 || true

# Seed 1234, focus 114,276, player 0 the Settlers: the 12 types stand at z=267, x=96..129, every third column.
UNITS=goblin_cutthroat,goblin_slinger,goblin_bomber,kobold_digger,kobold_spear,merfolk_trident,merfolk_harpooner,ogre_brute,ogre_hurler,troll,centaur_archer,centaur_lancer
STEPS="
wait 20
camera 101,267 0 20 9
wait 5
shot $OUT/restyle-citystates-1.png
camera 112,266 0 22 10
wait 5
shot $OUT/restyle-citystates-2.png
camera 123,265 0 24 12
wait 5
shot $OUT/restyle-citystates-3.png
camera 113,262 0 30 20
wait 5
shot $OUT/restyle-citystates-row.png
"
LOG="$OUT/ui-restyle-citystates.log"
xvfb-run -a -s "-screen 0 1600x900x24" \
  godot --path game --rendering-driver opengl3 -- --world=512x64x512 --factions=settlers,orcs --lineup --lineup-units=$UNITS \
  --focus=114,276 --input="$STEPS" 2>&1 | grep -E "^(Saved|Screenshot|Input script|Lineup)" | tee "$LOG"

fail() { echo "UI restyle test failed: $1" >&2; exit 1; }
! grep -q '^Input script' "$LOG" || fail "a scripted step failed: $(grep '^Input script' "$LOG")"
! grep -q '^Lineup: no room for settlers' "$LOG" || fail "a unit has no place: $(grep '^Lineup: no room' "$LOG")"
grep -q '^Lineup: 12 Settlers' "$LOG" || fail "expected 12 city-state troop types in the row"

# The ten reshaped troops in the lab: striking in turn, then falling, each on its own bones.
RIGGED=goblin_cutthroat,goblin_slinger,goblin_bomber,ogre_brute,ogre_hurler,kobold_digger,kobold_spear,troll,merfolk_trident,merfolk_harpooner
for MODE in strike die; do
  STEPS="
wait 20
lab 0 10 14 4.5
ticks 40
shot $OUT/restyle-citystates-$MODE.png
"
  LOG2="$OUT/ui-restyle-citystates-$MODE.log"
  xvfb-run -a -s "-screen 0 1600x900x24" \
    godot --path game --rendering-driver opengl3 -- --hud=off --plants=off --world=512x64x512 --units=0 --focus=100,276 \
    --lab=$MODE:$RIGGED --lab-gap=3 --input="$STEPS" 2>&1 | grep -E "^(Saved|Screenshot|Input script|Lab)" | tee "$LOG2"
  ! grep -q '^Input script' "$LOG2" || fail "a scripted step failed: $(grep '^Input script' "$LOG2")"
  grep -q "^Lab on bones: $RIGGED\$" "$LOG2" || fail "not every goblin, ogre, kobold, troll and merfolk is on bones: $(grep '^Lab on bones' "$LOG2")"
  grep -q '^Saved screenshot' "$LOG2" || fail "missing the $MODE screenshot"
done
