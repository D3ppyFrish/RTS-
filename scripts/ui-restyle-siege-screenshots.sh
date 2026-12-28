#!/usr/bin/env bash
# Look check for the siege engines (issue #303): the catapult, the battering ram and the siege tower, built beam by beam
# (scripts/restyle/machines.py), with their crews, in a row south of the west start between two of Sawyer's own models (the
# worker and the spearman) for scale, each side's row shot close up from three quarters: the Settlers' in blue, the
# Orcs' in their colour, so the owner's colour on the engines shows.
# Usage: scripts/ui-restyle-siege-screenshots.sh [OUT_DIR]
# CI: skip (close-up look check, run by hand when the looks change)
set -euo pipefail
OUT="$(realpath -m "${1:-screenshots/restyle-siege}")"
mkdir -p "$OUT"
cd "$(dirname "$0")/.."
dotnet build game/Game.csproj -v q -nologo >/dev/null
[ -d game/.godot ] || godot --headless --path game --import >/dev/null 2>&1 || true

fail() { echo "UI restyle test failed: $1" >&2; exit 1; }

log="$OUT/ui-restyle-siege.log"
xvfb-run -a -s "-screen 0 1600x900x24" \
  godot --path game --rendering-driver opengl3 -- --world=512x64x512 --factions=settlers,orcs --lineup \
  --lineup-units=worker,catapult,battering_ram,siege_tower,spearman --focus=114,276 --input="
wait 20
camera 113,267 30 22 6
wait 5
shot $OUT/restyle-siege-settlers.png
camera 113,285 210 22 6
wait 5
shot $OUT/restyle-siege-orcs.png
" 2>&1 | grep -E "^(Saved|Screenshot|Input script|Lineup)" | tee "$log"
! grep -q '^Input script' "$log" || fail "a scripted step failed: $(grep '^Input script' "$log")"
! grep -q '^Lineup: no room for settlers' "$log" || fail "a unit has no place: $(grep '^Lineup: no room' "$log")"
grep -q "^Lineup: 5 Settlers" "$log" || fail "expected 5 unit types in the row"
