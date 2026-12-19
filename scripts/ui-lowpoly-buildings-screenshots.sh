#!/usr/bin/env bash
# Close-up look check for low-poly buildings (game/scripts/LowPolyBuildings.cs): in test mode a row of houses, a
# large house, a storehouse and a barracks are put down finished on open grass south-east of the town hall, and
# photographed by day and by night (lit windows) from two sides. LOOK=voxel takes the same shots with the old
# fine-voxel buildings, for comparing. Saves PNGs to OUT_DIR and fails if the buildings are not all there.
# Usage: [LOOK=voxel] scripts/ui-lowpoly-buildings-screenshots.sh [OUT_DIR]
# CI: skip (close-up look checks, run by hand when the looks change)
set -euo pipefail
OUT="$(realpath -m "${1:-screenshots/lowpoly-buildings}")"
mkdir -p "$OUT"
cd "$(dirname "$0")/.."
dotnet build game/Game.csproj -v q -nologo >/dev/null
[ -d game/.godot ] || godot --headless --path game --import >/dev/null 2>&1 || true

fail() { echo "UI low-poly buildings test failed: $1" >&2; exit 1; }
field() { [[ "$1" =~ (^| )$2=([^ ]+) ]] && echo "${BASH_REMATCH[2]}"; }
LOOK="${LOOK:-lowpoly}"

# Seed 1234: open grass south-east of the town hall at 152..176 x 393..412.
for TIME in day night; do
  HOUR=10; [ "$TIME" = night ] && HOUR=22
  STEPS="
wait 20
clickui test_tab_world
building house 153,394
building house 159,394
building large_house 165,393
building storehouse 153,402
building barracks 160,402
ticks 40
print
key f1
key f5
camera 162,400 20 35 14
wait 5
shot $OUT/$LOOK-$TIME-town.png
camera 158,398 160 30 8
wait 5
shot $OUT/$LOOK-$TIME-houses.png
"
  LOG="$OUT/$LOOK-$TIME.log"
  xvfb-run -a -s "-screen 0 1600x900x24" \
    godot --path game --rendering-driver opengl3 -- --test-mode --time-of-day=$HOUR --buildings=$LOOK ${RTS_ARGS:-} --input="$STEPS" 2>&1 \
    | grep -E "^(UI|Saved|Screenshot|Input script)" | tee "$LOG" | cut -c1-120
  ! grep -q '^Input script' "$LOG" || fail "a scripted step failed: $(grep '^Input script' "$LOG")"
  UI="$(grep '^UI ' "$LOG" | head -1)"
  [ "$(field "$UI" houses)" -ge 3 ] || fail "the houses are not all there: houses=$(field "$UI" houses)"
  [ "$(grep -c '^Saved screenshot' "$LOG")" -eq 2 ] || fail "missing screenshots"
done
echo "UI low-poly buildings screenshot test OK: $OUT"
