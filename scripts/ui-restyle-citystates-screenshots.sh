#!/usr/bin/env bash
# Look check for the city-states' restyled troops (issue #303): the goblin cutthroat, slinger and keg bomber, the
# ogre brute and hurler, the troll, the kobold digger and spear, the merfolk trident and harpooner and the centaur
# archer and lancer, each one of Sawyer's Meshy Settlers (or his horse rider) made over (scripts/restyle/citystates.py),
# in one row south of the west start, shot close up.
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
