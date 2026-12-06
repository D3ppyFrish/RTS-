#!/usr/bin/env bash
# Look check for Clan Kage's restyled models (issue #303): the worker, sapper, kunoichi, shinobi, shuriken thrower,
# shadow caster and master ninja, each one of Sawyer's Meshy Settlers made a ratfolk ninja (scripts/restyle/kage.py),
# in one row south of the west start, shot close up.
# Usage: scripts/ui-restyle-kage-screenshots.sh [OUT_DIR]
# CI: skip (close-up look check, run by hand when the looks change)
set -euo pipefail
OUT="$(realpath -m "${1:-screenshots/restyle-kage}")"
mkdir -p "$OUT"
cd "$(dirname "$0")/.."
dotnet build game/Game.csproj -v q -nologo >/dev/null
[ -d game/.godot ] || godot --headless --path game --import >/dev/null 2>&1 || true

# Seed 1234, focus 114,276, player 0 Clan Kage: the 7 types stand at z=267, x=104..119, every third column.
UNITS=worker,sapper,kunoichi,shinobi,shuriken_thrower,shadow_caster,master_ninja
STEPS="
wait 20
camera 107,267 0 20 9
wait 5
shot $OUT/restyle-kage-1.png
camera 116,264 0 24 11
wait 5
shot $OUT/restyle-kage-2.png
camera 113,262 0 26 16
wait 5
shot $OUT/restyle-kage-row.png
"
LOG="$OUT/ui-restyle-kage.log"
xvfb-run -a -s "-screen 0 1600x900x24" \
  godot --path game --rendering-driver opengl3 -- --world=512x64x512 --factions=kage,settlers --lineup --lineup-units=$UNITS \
  --focus=114,276 --input="$STEPS" 2>&1 | grep -E "^(Saved|Screenshot|Input script|Lineup)" | tee "$LOG"

fail() { echo "UI restyle test failed: $1" >&2; exit 1; }
! grep -q '^Input script' "$LOG" || fail "a scripted step failed: $(grep '^Input script' "$LOG")"
! grep -q '^Lineup: no room for kage' "$LOG" || fail "a unit has no place: $(grep '^Lineup: no room' "$LOG")"
grep -q '^Lineup: 7 Clan Kage' "$LOG" || fail "expected 7 Clan Kage types in the row"
