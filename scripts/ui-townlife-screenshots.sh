#!/usr/bin/env bash
# Screenshot test for town life (game/scripts/TownLife.cs, the look only): in test mode a small town is put down
# east of the Settlers' town hall (three houses, a large house, a market, a well, a campfire, a storehouse and a
# sawmill), the workers are set to work on their own so goods pile up, and the town is photographed by day (folk
# strolling, hens and a dog, goods heaped outside the sawmill and storehouse), in a raid (enemy spearmen at the
# market: folk run indoors), after it (the raiders cut down: folk out cheering at the hall and market) and at night
# (most indoors, a few round the fire). Every run checks the match's checksum before and after town life's frame
# (--town-life-check) and fails if it ever changed: it changes nothing in the rules. A last run turns it off. Saves PNGs to OUT_DIR and fails if the town
# does not behave as expected.
# Usage: scripts/ui-townlife-screenshots.sh [OUT_DIR]
set -euo pipefail
OUT="$(realpath -m "${1:-screenshots/townlife}")"
mkdir -p "$OUT"
cd "$(dirname "$0")/.."
dotnet build game/Game.csproj -v q -nologo >/dev/null
[ -d game/.godot ] || godot --headless --path game --import >/dev/null 2>&1 || true

fail() { echo "UI town life test failed: $1" >&2; exit 1; }
field() { [[ "$1" =~ (^| )$2=([^ ]+) ]] && echo "${BASH_REMATCH[2]}"; }

# Seed 1234 in test mode: the Settlers' town hall stands round 131,384 with open grass east of it, and a wolf den
# north-east that spearmen clear first (the workers' first trip there would be a real raid).
TOWN="
wait 20
clickui test_tab_world
building house 140,377
building house 146,377
building house 152,377
building large_house 140,398
building market 146,388
building well 153,388
building campfire 152,394
building storehouse 158,377
building sawmill 154,399
spawn spearman 166,379 10
clickui test_goods_0
key f1
clickui auto_button
mouse 800,600
key plus*4
ticks 2400
key minus*3
wait 30
print
key f5"

run() { # $1: name, $2: extra args, $3: steps
  local log="$OUT/$1.log"
  xvfb-run -a -s "-screen 0 1600x900x24" \
    godot --path game --rendering-driver opengl3 -- --test-mode --town-life-check $2 ${RTS_ARGS:-} --input="$3" 2>&1 \
    | grep -E "^(UI|Saved|Screenshot|Input script)" | tee "$log" | cut -c1-120
  ! grep -q '^Input script' "$log" || fail "a scripted step failed: $(grep '^Input script' "$log")"
}

# By day, then a raid and the cheering after it.
run day "--time-of-day=10" "$TOWN
camera 148,390 20 45 18
wait 5
shot $OUT/ui-townlife-day.png
camera 157,384 210 35 11
wait 5
shot $OUT/ui-townlife-close.png
spawn spearman 149,386 4 1
ticks 20
wait 40
print
camera 148,390 20 45 18
wait 5
shot $OUT/ui-townlife-raid.png
spawn spearman 147,386 10
ticks 400
wait 60
print
camera 140,388 20 40 14
wait 5
shot $OUT/ui-townlife-cheer.png
print"
LOG="$OUT/day.log"
mapfile -t UIS < <(grep '^UI ' "$LOG")
[ "${#UIS[@]}" -ge 4 ] || fail "missing print lines"
DAY="${UIS[0]}"; RAID="${UIS[1]}"; AFTER="${UIS[2]}"
[ "$(field "$DAY" life_towns)" -ge 1 ] || fail "no town found: $DAY"
[ "$(field "$DAY" folk_out)" -ge 6 ] || fail "too few folk out by day: folk_out=$(field "$DAY" folk_out)"
[ "$(field "$DAY" town_animals)" -ge 2 ] || fail "no animals: town_animals=$(field "$DAY" town_animals)"
[ "$(field "$DAY" goods_piles)" -ge 1 ] || fail "no goods piled up: goods_piles=$(field "$DAY" goods_piles)"
[ "$(field "$RAID" towns_raided)" -ge 1 ] || fail "the raid was not noticed: $(field "$RAID" towns_raided)"
[ "$(field "$RAID" folk_out)" -lt "$(field "$DAY" folk_out)" ] || fail "folk did not run indoors: folk_out=$(field "$RAID" folk_out)"
[ "$(field "$AFTER" towns_cheering)" -ge 1 ] || fail "nobody cheered after the raid: $(field "$AFTER" towns_cheering) raided=$(field "$AFTER" towns_raided)"
for L in "$DAY" "$AFTER"; do
  [ "$(field "$L" life_checks)" -ge 5 ] && [ "$(field "$L" life_changed)" -eq 0 ] \
    || fail "town life changed the match: checks=$(field "$L" life_checks) changed=$(field "$L" life_changed)"
done
MS="$(field "$DAY" town_life_ms)"
awk -v ms="$MS" 'BEGIN { exit !(ms < 1.5) }' || fail "town life costs too much: $MS ms a frame"

# At night: most go home, a few stay out by the fire.
run night "--time-of-day=23" "$TOWN
camera 148,390 20 45 18
wait 5
shot $OUT/ui-townlife-night.png"
NIGHT="$(grep '^UI ' "$OUT/night.log" | head -1)"
[ "$(field "$NIGHT" folk_inside)" -gt "$(field "$NIGHT" folk_out)" ] \
  || fail "folk did not go home at night: out=$(field "$NIGHT" folk_out) inside=$(field "$NIGHT" folk_inside)"

# Off: nobody out, nothing piled.
run off "--time-of-day=10 --town-life=off" "wait 20
clickui test_tab_world
building house 140,377
building market 146,388
wait 10
print"
OFF="$(grep '^UI ' "$OUT/off.log" | head -1)"
[ "$(field "$OFF" folk_out)" -eq 0 ] && [ "$(field "$OFF" town_animals)" -eq 0 ] || fail "town life did not turn off: $(field "$OFF" folk_out)"

[ "$(grep -c '^Saved screenshot' "$OUT/day.log")" -eq 4 ] || fail "missing screenshots"
echo "UI town life screenshot test OK: $OUT (day folk=$(field "$DAY" folk_out) animals=$(field "$DAY" town_animals) goods=$(field "$DAY" goods_piles), $MS ms a frame)"
