#!/usr/bin/env bash
# Look check for attack motions and shield blocks (issue #352): --poses stands every unit type whose model has
# arms of its own in rows of ten, striking over and over (bows drawn and loosed, swords wound up and brought down,
# spears thrust, spells cast), those with a shield raising it and having it knocked back by a blow between their
# own. Close-ups of the first two rows at three moments of the blow. Saves PNGs to OUT_DIR and fails if no model was cut into limbs.
# Usage: scripts/ui-strike-screenshots.sh [OUT_DIR]
# CI: skip (close-up look checks, run by hand when the looks change)
set -euo pipefail
OUT="$(realpath -m "${1:-screenshots/strike}")"
mkdir -p "$OUT"
cd "$(dirname "$0")/.."
dotnet build game/Game.csproj -v q -nologo >/dev/null
[ -d game/.godot ] || godot --headless --path game --import >/dev/null 2>&1 || true

# Seed 1234 on the small map: open grass south of the west start. The poses' rows stand from x 99 to 114 at
# z 281, 289, 297 and on; the camera looks north at each half of the first two rows.
STEPS="
wait 20
key f5
"
for spot in 101,274 105,274 112,274 101,282 108,282 112,282; do
  for k in 1 2 3; do
    STEPS+="
camera $spot 0 12 4
wait 6
shot $OUT/poses-${spot/,/-}-$k.png
"
  done
done
LOG="$OUT/ui-strike.log"
xvfb-run -a -s "-screen 0 1600x900x24" \
  godot --path game --rendering-driver opengl3 -- --world=512x64x512 --units=0 --focus=100,276 --poses=106,281 --input="$STEPS" 2>&1 \
  | grep -E "^(Poses|Saved|Screenshot)" | tee "$LOG"
grep -q "cut into limbs" "$LOG" || { echo "UI strike test failed: no poses" >&2; exit 1; }
[ "$(grep -oE '[0-9]+ cut into limbs' "$LOG" | cut -d' ' -f1)" -gt 20 ] || { echo "UI strike test failed: too few models cut into limbs" >&2; exit 1; }
echo "UI strike screenshots saved in $OUT"
