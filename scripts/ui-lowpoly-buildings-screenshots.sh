#!/usr/bin/env bash
# Close-up look check for low-poly buildings (game/scripts/LowPolyBuildings.cs): in test mode a row of houses, a
# large house, a storehouse and a barracks are put down finished on open grass south-east of the town hall, and
# photographed by day and by night (lit windows) from two sides. A second match puts the defences down there
# (LowPolyBuildings.Walls.cs): a stone wall with its gate and a stone tower, a wooden wall turning a corner with its
# gate, a watchtower, a barrier with its gate, a smelter and a house, photographed from three sides. LOOK=voxel takes
# the same shots with the old fine-voxel buildings, for comparing. A third (trades) puts down a market, smelter,
# sawmill, mason's yard, barracks, field hospital and forester's and hunter's lodges to see each one's dressing
# (BuildingDressing.cs), and has the workers start a house to see its scaffolding. SCENES picks the scenes. Saves PNGs to OUT_DIR and fails if the buildings
# are not all there.
# Usage: [LOOK=voxel] [SCENES="town walls trades"] scripts/ui-lowpoly-buildings-screenshots.sh [OUT_DIR]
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

# The steps of a scene ($1: town or walls) at TIME. Seed 1234: open grass south-east of the town hall at
# 152..176 x 393..412.
steps() {
  echo "wait 20"
  echo "clickui test_tab_world"
  if [ "$1" = trades ]; then
    echo "building market 153,394"
    echo "building smelter 160,394"
    echo "building sawmill 165,394"
    echo "building mason_yard 171,394"
    echo "building barracks 153,402"
    echo "building field_hospital 161,402"
    echo "building forester_lodge 167,402"
    echo "building hunting_lodge 172,402"
    echo "site house 160,408"
  elif [ "$1" = town ]; then
    echo "building house 153,394"
    echo "building house 159,394"
    echo "building large_house 165,393"
    echo "building storehouse 153,402"
    echo "building barracks 160,402"
  else
    for X in 153 154 155 157 158; do echo "building stone_wall $X,396"; done
    echo "building stone_gate 156,396"
    echo "building stone_tower 159,394"
    for X in 153 154 155 157; do echo "building wooden_wall $X,402"; done
    echo "building wooden_gate 156,402"
    echo "building wooden_wall 157,403"
    echo "building wooden_wall 157,404"
    echo "building watchtower 160,402"
    for X in 153 154 155 157; do echo "building barrier $X,408"; done
    echo "building barrier_gate 156,408"
    echo "building smelter 166,404"
    echo "building house 166,396"
  fi
  if [ "$1" = trades ]; then echo "ticks 650"; else echo "ticks 40"; fi
  echo "print"
  echo "key f1"
  echo "key f5"
  if [ "$1" = trades ]; then
    echo "camera 163,402 10 40 22"; echo "wait 5"; echo "shot $OUT/$LOOK-$TIME-trades.png"
    echo "camera 159,398 5 50 11"; echo "wait 5"; echo "shot $OUT/$LOOK-$TIME-trades-row1.png"
    echo "camera 170,398 5 50 11"; echo "wait 5"; echo "shot $OUT/$LOOK-$TIME-trades-row1b.png"
    echo "camera 158,405 5 28 11"; echo "wait 5"; echo "shot $OUT/$LOOK-$TIME-trades-row2.png"
    echo "camera 170,405 5 28 11"; echo "wait 5"; echo "shot $OUT/$LOOK-$TIME-trades-row2b.png"
    echo "camera 162,410 30 30 9"; echo "wait 5"; echo "shot $OUT/$LOOK-$TIME-site.png"
  elif [ "$1" = town ]; then
    echo "camera 162,400 20 35 14"; echo "wait 5"; echo "shot $OUT/$LOOK-$TIME-town.png"
    echo "camera 158,398 160 30 8"; echo "wait 5"; echo "shot $OUT/$LOOK-$TIME-houses.png"
  else
    echo "camera 158,401 20 35 16"; echo "wait 5"; echo "shot $OUT/$LOOK-$TIME-walls.png"
    echo "camera 158,401 200 30 16"; echo "wait 5"; echo "shot $OUT/$LOOK-$TIME-walls-back.png"
    echo "camera 156,402 0 25 9"; echo "wait 5"; echo "shot $OUT/$LOOK-$TIME-gates.png"
  fi
}

for SCENE in ${SCENES:-town walls trades}; do
  for TIME in day night; do
    HOUR=10; [ "$TIME" = night ] && HOUR=22
    SHOTS=2; [ "$SCENE" = walls ] && SHOTS=3; [ "$SCENE" = trades ] && SHOTS=6
    STEPS="$(steps $SCENE)"
    LOG="$OUT/$LOOK-$TIME-$SCENE.log"
    xvfb-run -a -s "-screen 0 1600x900x24" \
      godot --path game --rendering-driver opengl3 -- --test-mode --time-of-day=$HOUR --buildings=$LOOK ${RTS_ARGS:-} --input="$STEPS" 2>&1 \
      | grep -E "^(UI|Saved|Screenshot|Input script)" | tee "$LOG" | cut -c1-120
    ! grep -q '^Input script' "$LOG" || fail "a scripted step failed: $(grep '^Input script' "$LOG")"
    UI="$(grep '^UI ' "$LOG" | head -1)"
    if [ "$SCENE" = trades ]; then
      [ "$LOOK" = voxel ] || [ "$(field "$UI" dressed)" -ge 8 ] || fail "the buildings are not all dressed: dressed=$(field "$UI" dressed)"
    elif [ "$SCENE" = town ]; then
      [ "$(field "$UI" houses)" -ge 3 ] || fail "the houses are not all there: houses=$(field "$UI" houses)"
    else
      [ "$(field "$UI" walls)" -ge 5 ] && [ "$(field "$UI" gates)" -ge 2 ] \
        || fail "the walls are not all there: walls=$(field "$UI" walls) gates=$(field "$UI" gates)"
    fi
    [ "$(grep -c '^Saved screenshot' "$LOG")" -eq $SHOTS ] || fail "missing screenshots"
  done
done
echo "UI low-poly buildings screenshot test OK: $OUT"
