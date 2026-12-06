#!/usr/bin/env bash
# Look check for the Reptilians' restyled models (issue #303): the worker, sapper, scale guard, blowpiper and marsh shaman,
# each one of Sawyer's Meshy Settlers made a lizard, and the raptor rider on a swamp raptor sculpted at the Meshy models'
# scale (scripts/restyle/reptilians.py), in one row south of the west start, shot close up.
# Usage: scripts/ui-restyle-reptilians-screenshots.sh [OUT_DIR]
# CI: skip (close-up look check, run by hand when the looks change)
set -euo pipefail
OUT="$(realpath -m "${1:-screenshots/restyle-reptilians}")"
mkdir -p "$OUT"
cd "$(dirname "$0")/.."
dotnet build game/Game.csproj -v q -nologo >/dev/null
[ -d game/.godot ] || godot --headless --path game --import >/dev/null 2>&1 || true

# Seed 1234, focus 114,276, player 0 the Reptilians: the 6 types stand at z=267, x=104..119, every third column.
UNITS=worker,sapper,scale_guard,blowpiper,marsh_shaman,raptor_rider
STEPS="
wait 20
camera 107,267 0 20 9
wait 5
shot $OUT/restyle-reptilians-1.png
camera 116,264 0 24 11
wait 5
shot $OUT/restyle-reptilians-2.png
camera 112,267 0 28 16
wait 5
shot $OUT/restyle-reptilians-row.png
"
LOG="$OUT/ui-restyle-reptilians.log"
xvfb-run -a -s "-screen 0 1600x900x24" \
  godot --path game --rendering-driver opengl3 -- --world=512x64x512 --factions=reptilians,settlers --lineup --lineup-units=$UNITS \
  --focus=114,276 --input="$STEPS" 2>&1 | grep -E "^(Saved|Screenshot|Input script|Lineup)" | tee "$LOG"

fail() { echo "UI restyle test failed: $1" >&2; exit 1; }
! grep -q '^Input script' "$LOG" || fail "a scripted step failed: $(grep '^Input script' "$LOG")"
! grep -q '^Lineup: no room for reptilians' "$LOG" || fail "a unit has no place: $(grep '^Lineup: no room' "$LOG")"
grep -q '^Lineup: 6 Reptilians' "$LOG" || fail "expected 6 Reptilians types in the row"
