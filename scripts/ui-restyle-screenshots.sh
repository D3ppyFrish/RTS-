#!/usr/bin/env bash
# Look check for the Settlers' restyled models (issue #303): stands each restyled unit next to Sawyer's Meshy model
# it was kitbashed from (scripts/restyle/build.py), in one row south of the west start, and shoots it close up.
# Usage: scripts/ui-restyle-screenshots.sh [OUT_DIR]
# CI: skip (close-up look check, run by hand when the looks change)
set -euo pipefail
OUT="$(realpath -m "${1:-screenshots/restyle}")"
mkdir -p "$OUT"
cd "$(dirname "$0")/.."
dotnet build game/Game.csproj -v q -nologo >/dev/null
[ -d game/.godot ] || godot --headless --path game --import >/dev/null 2>&1 || true

# Seed 1234, focus 100,276: the 18 types stand at z=267, x=73..124, every third column.
UNITS=militia,sapper,spearman,wolfheart,knight,marshal,longbowman,bowmaster,foreman,master_builder,worker,siege_engineer,demolisher,breachmaster,battle_mage,archmage,lancer,horselord
STEPS="
wait 20
camera 78,270 0 22 11
wait 5
shot $OUT/restyle-1.png
camera 90,270 0 22 11
wait 5
shot $OUT/restyle-2.png
camera 102,270 0 22 11
wait 5
shot $OUT/restyle-3.png
camera 119,270 0 22 11
wait 5
shot $OUT/restyle-4.png
"
LOG="$OUT/ui-restyle.log"
xvfb-run -a -s "-screen 0 1600x900x24" \
  godot --path game --rendering-driver opengl3 -- --world=512x64x512 --lineup --lineup-units=$UNITS --focus=100,276 \
  --input="$STEPS" 2>&1 | grep -E "^(Saved|Screenshot|Input script|Lineup)" | tee "$LOG"

fail() { echo "UI restyle test failed: $1" >&2; exit 1; }
! grep -q '^Input script' "$LOG" || fail "a scripted step failed: $(grep '^Input script' "$LOG")"
! grep -q '^Lineup: no room for settlers' "$LOG" || fail "a unit has no place: $(grep '^Lineup: no room' "$LOG")"
grep -q '^Lineup: 18 Settlers' "$LOG" || fail "expected 18 Settlers types in the row"
