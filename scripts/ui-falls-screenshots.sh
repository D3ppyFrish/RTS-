#!/usr/bin/env bash
# Look check for deaths and work: --falls stands the models of every unit type that can fight in rows of eight, dying
# over and over (rocked by a blow, then falling back, forwards, onto the side, or with the head struck off, in
# turn; riders go over sideways with their mounts); --poses ends with a row of workers hammering, chopping, hoeing and
# fishing. Close-ups of the first rows of the falls through a fall, then the workers. Saves PNGs to OUT_DIR and fails if
# no model was placed.
# Usage: scripts/ui-falls-screenshots.sh [OUT_DIR]
# CI: skip (close-up look checks, run by hand when the looks change)
set -euo pipefail
OUT="$(realpath -m "${1:-screenshots/falls}")"
mkdir -p "$OUT"
cd "$(dirname "$0")/.."
dotnet build game/Game.csproj -v q -nologo >/dev/null
[ -d game/.godot ] || godot --headless --path game --import >/dev/null 2>&1 || true

# Seed 1234 on the small map: open grass south of the west start. The falls' first row stands from x 100 to 112 at
# z 281; the poses' work row stands at x 103 to 109 a few rows further south (printed as "Poses work row at X,Z").
STEPS="
wait 20
key f5
camera 104,281 0 22 7
wait 4
"
for k in 1 2 3 4 5 6 7 8; do
  STEPS+="
wait 3
shot $OUT/falls-$k.png
"
done
LOG="$OUT/ui-falls.log"
xvfb-run -a -s "-screen 0 1600x900x24" \
  godot --path game --rendering-driver opengl3 -- --world=512x64x512 --units=0 --focus=100,276 --falls=106,281 --input="$STEPS" 2>&1 \
  | grep -E "^(Falls|Saved|Screenshot)" | tee "$LOG"
[ "$(grep -oE 'Falls: [0-9]+' "$LOG" | cut -d' ' -f2)" -gt 20 ] || { echo "UI falls test failed: too few models" >&2; exit 1; }

STEPS="
wait 20
key f5
camera 106,331 0 14 3
wait 4
"
for k in 1 2 3 4 5 6; do
  STEPS+="
wait 3
shot $OUT/work-$k.png
"
done
xvfb-run -a -s "-screen 0 1600x900x24" \
  godot --path game --rendering-driver opengl3 -- --world=512x64x512 --units=0 --focus=100,276 --poses=106,281 --input="$STEPS" 2>&1 \
  | grep -E "^(Poses work|Saved|Screenshot)" | tee -a "$LOG"
grep -q "Poses work row" "$LOG" || { echo "UI falls test failed: no work row" >&2; exit 1; }
echo "UI falls screenshots saved in $OUT"
