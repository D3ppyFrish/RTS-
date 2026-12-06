#!/usr/bin/env bash
# Look check for the Orcs' beast mounts restyled (issue #303): the wolf rider, the tusker and the giant rider, the
# Orcs' restyled spearman seated on a wolf, a war boar and Sawyer's stone giant (scripts/restyle/mounts.py), in one
# row south of the west start, shot close up and beside the Orcs' restyled foot troops.
# Usage: scripts/ui-restyle-mounts-screenshots.sh [OUT_DIR]
# CI: skip (close-up look check, run by hand when the looks change)
set -euo pipefail
OUT="$(realpath -m "${1:-screenshots/restyle-mounts}")"
mkdir -p "$OUT"
cd "$(dirname "$0")/.."
dotnet build game/Game.csproj -v q -nologo >/dev/null
[ -d game/.godot ] || godot --headless --path game --import >/dev/null 2>&1 || true

# Seed 1234, focus 114,276, player 0 the Orcs: the types stand at z=267 from x=104, every third column.
UNITS=spearman,wolf_rider,tusker,giant_rider,archer
STEPS="
wait 20
camera 108,267 0 20 9
wait 5
shot $OUT/restyle-mounts-1.png
camera 113,267 0 22 12
wait 5
shot $OUT/restyle-mounts-2.png
camera 110,267 0 30 18
wait 5
shot $OUT/restyle-mounts-row.png
camera 108,267 60 18 8
wait 5
shot $OUT/restyle-mounts-side.png
camera 113,267 -45 22 16
wait 5
shot $OUT/restyle-mounts-giant-side.png
"
LOG="$OUT/ui-restyle-mounts.log"
xvfb-run -a -s "-screen 0 1600x900x24" \
  godot --path game --rendering-driver opengl3 -- --world=512x64x512 --factions=orcs,settlers --lineup --lineup-units=$UNITS \
  --focus=114,276 --input="$STEPS" 2>&1 | grep -E "^(Saved|Screenshot|Input script|Lineup)" | tee "$LOG"

fail() { echo "UI restyle test failed: $1" >&2; exit 1; }
! grep -q '^Input script' "$LOG" || fail "a scripted step failed: $(grep '^Input script' "$LOG")"
! grep -q '^Lineup: no room for orcs' "$LOG" || fail "a unit has no place: $(grep '^Lineup: no room' "$LOG")"
grep -q '^Lineup: 5 Orcs' "$LOG" || fail "expected 5 Orcs types in the row"
