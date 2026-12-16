#!/usr/bin/env bash
# Look check for the restyled last block-look units: the delver, the caravan mule, the pack pony and the ox cart, sculpted at the Meshy
# models' scale (scripts/restyle/haulers.py), in a row south of the west start between two of Sawyer's own models (the
# worker and the spearman) for scale, each side's row shot close up from three quarters: the Settlers' in blue, the
# Orcs' in their colour, so the owner's colour on bags, cloth and cover shows.
# Usage: scripts/ui-restyle-haulers-screenshots.sh [OUT_DIR]
# CI: skip (close-up look check, run by hand when the looks change)
set -euo pipefail
OUT="$(realpath -m "${1:-screenshots/restyle-haulers}")"
mkdir -p "$OUT"
cd "$(dirname "$0")/.."
dotnet build game/Game.csproj -v q -nologo >/dev/null
[ -d game/.godot ] || godot --headless --path game --import >/dev/null 2>&1 || true

fail() { echo "UI restyle test failed: $1" >&2; exit 1; }

log="$OUT/ui-restyle-haulers.log"
xvfb-run -a -s "-screen 0 1600x900x24" \
  godot --path game --rendering-driver opengl3 -- --world=512x64x512 --factions=settlers,orcs --lineup \
  --lineup-units=worker,delver,caravan,pack_pony,cart,spearman --focus=114,276 --input="
wait 20
camera 113,267 30 22 6
wait 5
shot $OUT/restyle-haulers-settlers.png
camera 113,285 210 22 6
wait 5
shot $OUT/restyle-haulers-orcs.png
" 2>&1 | grep -E "^(Saved|Screenshot|Input script|Lineup)" | tee "$log"
! grep -q '^Input script' "$log" || fail "a scripted step failed: $(grep '^Input script' "$log")"
! grep -q '^Lineup: no room for settlers' "$log" || fail "a unit has no place: $(grep '^Lineup: no room' "$log")"
grep -q "^Lineup: 6 Settlers" "$log" || fail "expected 6 unit types in the row"
