#!/usr/bin/env bash
# Look check for the Dwarves' restyled models (issue #303): Sawyer's Meshy miner dwarf (their worker) and the units
# kitbashed from him (scripts/restyle/build.py) in one row, next to the spearman and archer of Sawyer's that the
# Dwarves share, south of the west start, shot close up.
# Usage: scripts/ui-restyle-dwarves-screenshots.sh [OUT_DIR]
# CI: skip (close-up look check, run by hand when the looks change)
set -euo pipefail
OUT="$(realpath -m "${1:-screenshots/restyle-dwarves}")"
mkdir -p "$OUT"
cd "$(dirname "$0")/.."
dotnet build game/Game.csproj -v q -nologo >/dev/null
[ -d game/.godot ] || godot --headless --path game --import >/dev/null 2>&1 || true

# Seed 1234, focus 114,276, player 0 the Dwarves: the 7 types stand at z=267, x=104..122, every third column.
UNITS=worker,sapper,ironshield,crossbowman,runesmith,spearman,archer
STEPS="
wait 20
camera 108,267 0 20 9
wait 5
shot $OUT/restyle-dwarves-1.png
camera 119,267 0 20 9
wait 5
shot $OUT/restyle-dwarves-2.png
camera 113,267 0 26 16
wait 5
shot $OUT/restyle-dwarves-row.png
"
LOG="$OUT/ui-restyle-dwarves.log"
xvfb-run -a -s "-screen 0 1600x900x24" \
  godot --path game --rendering-driver opengl3 -- --world=512x64x512 --factions=dwarves,settlers --lineup --lineup-units=$UNITS \
  --focus=114,276 --input="$STEPS" 2>&1 | grep -E "^(Saved|Screenshot|Input script|Lineup)" | tee "$LOG"

fail() { echo "UI restyle test failed: $1" >&2; exit 1; }
! grep -q '^Input script' "$LOG" || fail "a scripted step failed: $(grep '^Input script' "$LOG")"
! grep -q '^Lineup: no room for dwarves' "$LOG" || fail "a unit has no place: $(grep '^Lineup: no room' "$LOG")"
grep -q '^Lineup: 7 Dwarves' "$LOG" || fail "expected 7 Dwarves types in the row"
