#!/usr/bin/env bash
# Scripted-input screenshot test for how units come (game/scripts/UnitRenderer.Arrivals.cs): nobody is there from one
# moment to the next. In test mode as the Settlers: a barracks of yours trains four spearmen, who walk out through its
# door, which swings open for them and falls shut behind the last (DoorRenderer.cs); six skeletons and a treant come up
# out of the ground; four spearmen with the experience for it are made knights and change in a band of light; and the
# knights are sent aboard a ship by the bank, jump on deck one after the other, and off it on the far side. Then the
# same with --arrivals=off: every one of them is just there. Saves PNGs to OUT_DIR and fails if the UI state is not as
# expected.
# Usage: scripts/ui-arrivals-screenshots.sh [OUT_DIR]
set -euo pipefail
OUT="$(realpath -m "${1:-screenshots/arrivals}")"
mkdir -p "$OUT"
cd "$(dirname "$0")/.."
dotnet build game/Game.csproj -v q -nologo >/dev/null
[ -d game/.godot ] || godot --headless --path game --import >/dev/null 2>&1 || true

fail() { echo "UI arrivals test failed: $1" >&2; exit 1; }
field() { [[ "$1" =~ (^| )$2=([^ ]+) ]] && echo "${BASH_REMATCH[2]}"; }

run() { # run LOG STEPS ARG ...: runs the steps; their UI lines are left in UI
  local log="$1" steps="$2"
  shift 2
  xvfb-run -a -s "-screen 0 1600x900x24" \
    godot --path game --rendering-driver opengl3 -- --test-mode --factions=settlers,orcs --xp=150 "$@" ${RTS_ARGS:-} --input="$steps" 2>&1 \
    | grep -E "^(UI|Saved|Screenshot|Input script)" | tee "$log"
  ! grep -q '^Input script' "$log" || fail "a scripted step failed: $(grep '^Input script' "$log")"
  mapfile -t UI < <(grep '^UI ' "$log")
  [ "${#UI[@]}" -eq "$(grep -c '^print$' <<< "$steps")" ] || fail "a UI line is missing in $log: got ${#UI[@]}"
}

# Seed 1234, west start: open grass south-east of the town hall. The barracks' corner is at 152,396, so its door is at
# 155 x 401, and those it trains stand before it at z = 401. The 24 starting units stand in rows from 126,388, four of them
# spearmen with the experience to become knights. At z = 270 the deep river is open water from x = 403, its west bank by
# x = 400 (as in ui-ship-screenshots.sh); the goblins' wolf den on that bank is erased first. $1 is put into the
# pictures' names.
steps() {
  echo "wait 20
clickui test_tab_world
clickui test_goods_0
clickui test_tab_cheats
clickui test_cheat_instanttrain_0
building barracks 152,396
building house 140,404
building house 140,410
ticks 4
camera 165,400 330 40 18
wait 3
clickworld 154,g,398
wait 2
camera 154.3,401.5 20 22 5.5
wait 2
clickui train_spearman
clickui train_spearman
clickui train_spearman
clickui train_spearman
ticks 12
shot $OUT/ui-arrivals-door$1.png
print
ticks 60
print
key escape
spawn skeleton 166,402 6
spawn treant 170,401 1
camera 167,402 20 30 9
ticks 26
shot $OUT/ui-arrivals-graves$1.png
ticks 50
print
camera 131,389 45 55 22
wait 5
down 520,260
mouse 800,450
mouse 1080,640
up 1080,640
wait 2
clickui evolve_knight
camera 129,389 20 35 9
ticks 13
shot $OUT/ui-arrivals-evolve$1.png
ticks 40
print
key escape
clickui test_tab_place
clickui test_cat_erase
spin test_size 8
clickui test_place
camera 401,270 24 40 14
wait 3
clickworld 399,g,268
key escape
spawn spearman 398,273 4
spawn ship 404,271
ticks 10
board 0"
  [ -n "$1" ] || echo "untilcoming aboard 2"
  [ -n "$1" ] || echo "ticks 5"
  [ -n "$1" ] || echo "shot $OUT/ui-arrivals-aboard.png"
  echo "ticks 160
print
clickunit
wait 2
clickui ship_unload"
  [ -n "$1" ] || echo "untilcoming ashore 2"
  [ -n "$1" ] || echo "ticks 5"
  [ -n "$1" ] || echo "shot $OUT/ui-arrivals-ashore.png"
  echo "ticks 160
print"
}

show() {
  local f u
  for u in "${UI[@]}"; do
    for f in walked_out doors_opened doors_shut doors_open out_of_graves trees_woken graves_drawn evolved_drawn evolve_lights jumped_aboard jumped_ashore; do echo -n "$f=$(field "$u" $f) "; done
    echo
  done
}

run "$OUT/ui-arrivals.log" "$(steps "")"
show
[ "$(field "${UI[0]}" doors_open)" -eq 1 ] || fail "the barracks' door does not stand open for those walking out: ${UI[0]}"
[ "$(field "${UI[1]}" walked_out)" -eq 4 ] && [ "$(field "${UI[1]}" doors_shut)" -ge 1 ] && [ "$(field "${UI[1]}" doors_open)" -eq 0 ] \
  || fail "the four spearmen did not walk out of a door that fell shut behind them: ${UI[1]}"
[ "$(field "${UI[2]}" out_of_graves)" -eq 6 ] && [ "$(field "${UI[2]}" trees_woken)" -eq 1 ] && [ "$(field "${UI[2]}" graves_drawn)" -eq 7 ] \
  || fail "the skeletons and the treant did not come up out of the ground: ${UI[2]}"
[ "$(field "${UI[3]}" evolved_drawn)" -eq 4 ] && [ "$(field "${UI[3]}" evolve_lights)" -eq 4 ] || fail "the four new knights did not change in the light: ${UI[3]}"
[ "$(field "${UI[4]}" jumped_aboard)" -eq 4 ] || fail "the four spearmen did not jump aboard: ${UI[4]}"
[ "$(field "${UI[5]}" jumped_ashore)" -eq 4 ] || fail "the four spearmen did not jump ashore: ${UI[5]}"
[ "$(grep -c '^Saved screenshot' "$OUT/ui-arrivals.log")" -eq 5 ] || fail "missing screenshots"

run "$OUT/ui-arrivals-off.log" "$(steps "-off")" --arrivals=off
show
[ "$(field "${UI[5]}" walked_out)" -eq 0 ] && [ "$(field "${UI[5]}" doors_opened)" -eq 0 ] && [ "$(field "${UI[5]}" graves_drawn)" -eq 0 ] \
  && [ "$(field "${UI[5]}" evolved_drawn)" -eq 0 ] && [ "$(field "${UI[5]}" jumped_aboard)" -eq 0 ] && [ "$(field "${UI[5]}" jumped_ashore)" -eq 0 ] \
  || fail "arrivals drawn with --arrivals=off: ${UI[5]}"
echo "UI arrivals screenshot test OK: $OUT"
