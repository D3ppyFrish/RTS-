#!/usr/bin/env bash
# Look check for the Deepfolk's restyled hive insects (issue #303): the skitterling, spitter and burrower, sculpted at
# the Meshy models' scale (scripts/restyle/deepfolk.py), in one row south of the west start beside the Deepfolk's
# worker (Sawyer's Meshy worker), shot close up.
# Usage: scripts/ui-restyle-deepfolk-screenshots.sh [OUT_DIR]
# CI: skip (close-up look check, run by hand when the looks change)
set -euo pipefail
OUT="$(realpath -m "${1:-screenshots/restyle-deepfolk}")"
mkdir -p "$OUT"
cd "$(dirname "$0")/.."
dotnet build game/Game.csproj -v q -nologo >/dev/null
[ -d game/.godot ] || godot --headless --path game --import >/dev/null 2>&1 || true

# Seed 1234, focus 114,276, player 0 the Deepfolk: the types stand at z=267 from x=104, every third column.
UNITS=worker,skitterling,spitter,burrower
STEPS="
wait 20
camera 111,267 0 12 6
wait 5
shot $OUT/restyle-deepfolk-1.png
camera 110,267 0 20 10
wait 5
shot $OUT/restyle-deepfolk-row.png
camera 111,267 60 12 6
wait 5
shot $OUT/restyle-deepfolk-side.png
"
LOG="$OUT/ui-restyle-deepfolk.log"
xvfb-run -a -s "-screen 0 1600x900x24" \
  godot --path game --rendering-driver opengl3 -- --world=512x64x512 --factions=deepfolk,settlers --lineup --lineup-units=$UNITS \
  --focus=114,276 --input="$STEPS" 2>&1 | grep -E "^(Saved|Screenshot|Input script|Lineup)" | tee "$LOG"

fail() { echo "UI restyle test failed: $1" >&2; exit 1; }
! grep -q '^Input script' "$LOG" || fail "a scripted step failed: $(grep '^Input script' "$LOG")"
! grep -q '^Lineup: no room for deepfolk' "$LOG" || fail "a unit has no place: $(grep '^Lineup: no room' "$LOG")"
grep -q '^Lineup: 4 Deepfolk' "$LOG" || fail "expected 4 Deepfolk types in the row"
