#!/usr/bin/env bash
# Scripted-input screenshot test for what soldiers do between fights, in test mode: two spearmen and two knights set a
# rival's houses alight with torches lit on the way and thrown at the roofs, a knight, an archer and a worker go over an
# old ruin and hold up what was in it, those hurt in a fight with militia go down on a knee and bind their wounds, and
# the starting units stand easy, one talking, one whetting a blade (UnitRenderer.Chores.cs, DetailedUnits.Chores.cs,
# CombatRenderer.Chores.cs). All of it counted, then the same with --chores=off, where nobody does any of it.
# Saves PNGs to OUT_DIR and fails if the UI state is not as expected.
# Usage: scripts/ui-chores-screenshots.sh [OUT_DIR]
set -euo pipefail
OUT="$(realpath -m "${1:-screenshots/chores}")"
mkdir -p "$OUT"
cd "$(dirname "$0")/.."
dotnet build game/Game.csproj -v q -nologo >/dev/null
[ -d game/.godot ] || godot --headless --path game --import >/dev/null 2>&1 || true

fail() { echo "UI chores test failed: $1" >&2; exit 1; }
field() { [[ "$1" =~ (^| )$2=([^ ]+) ]] && echo "${BASH_REMATCH[2]}"; }

run() { # NAME ARGS... : the game played with the steps on stdin
  local log="$OUT/$1.log"; shift
  xvfb-run -a -s "-screen 0 1600x900x24" \
    godot --path game --rendering-driver opengl3 -- --test-mode --goods=90 --hud=off ${RTS_ARGS:-} "$@" --input="$(cat)" 2>&1 \
    | grep -E "^(UI|Saved|Screenshot|Input script|lookchore)" | tee "$log" | cut -c1-200
  ! grep -qE '^(Input script|lookchore)' "$log" || fail "a scripted step failed: $(grep -E '^(Input script|lookchore)' "$log")"
}

# Seed 1234, west start: town hall at 128..134 x 381..387 with the starting units in rows just south of it, open grass
# east of it; the ruin nearest it is round 176,539. Everyone is watched from close up: what they do is only drawn, and so
# only counted, for units drawn in detail.
SETUP="
key f1
building house 156,396 1
building house 160,401 1
spawn spearman 147,397 2
spawn knight 147,400 2
spawn knight 172,544 1
spawn archer 176,545 1
spawn worker 179,543 1
ticks 5
camera 176,542 20 50 24
wait 3
dragworld 168,g,541 183,g,549
wait 2
clickworld 176,g,539 right
ticks 2
camera 156,398 20 50 24
wait 3
dragworld 144,g,394 150,g,403
wait 2
clickworld 157,g,397 right
ticks 2
"
FIGHT="
spawn knight 148,410 1
spawn sash_blade 145,413 1
spawn militia 150,410 2 1
spawn militia 147,413 1 1
camera 148,411 30 24 7
"

run chores <<< "
$SETUP
untilchore torches 2 400
wait 5
lookchore torch 75 18 7
shot $OUT/ui-chores-torches.png
untilchore thrown 2 200
ticks 12
shot $OUT/ui-chores-thrown.png
print
camera 176,540 20 30 9
untilchore searching 2 600
ticks 6
lookchore search 200 30 7
shot $OUT/ui-chores-search.png
untilchore found 1 900
ticks 16
lookchore found 200 24 6
shot $OUT/ui-chores-found.png
$FIGHT
untilchore binding 1 1800
ticks 30
lookchore bind 30 14 6
shot $OUT/ui-chores-bind.png
untilchore bound 1 300
camera 131,390 20 24 9
untilchore ease 3 900
ticks 20
lookchore ease 20 16 7
shot $OUT/ui-chores-ease.png
print
"
run none --chores=off <<< "
$SETUP
ticks 200
print
$FIGHT
ticks 500
print
"

mapfile -t UI < <(grep '^UI ' "$OUT/chores.log")
atleast() { # LINE FIELD LEAST MESSAGE
  [ "$(field "$1" "$2")" -ge "$3" ] || fail "$4: $2=$(field "$1" "$2")"
}
atleast "${UI[0]}" torches_in_hand 2 "nobody lit a torch on the way to the houses"
atleast "${UI[0]}" torches_thrown 2 "no torches were thrown at the houses"
atleast "${UI[0]}" torches_lit 1 "the rules set no house alight"
atleast "${UI[1]}" torches_landed 2 "the torches thrown never came down"
atleast "${UI[1]}" ruins_searched_by 2 "they do not go over the ruin"
atleast "${UI[1]}" stones_turned 1 "no stone is turned in the ruin"
atleast "${UI[1]}" finds_held_up 1 "what was in the ruin is not held up"
atleast "${UI[1]}" wounds_bound 1 "no wound is bound after the fight"
atleast "${UI[1]}" bandaged 1 "no linen shows on a bound wound"
atleast "${UI[1]}" at_ease 3 "the starting units do not stand easy"
atleast "${UI[1]}" pastimes 3 "nobody passes the time"
while read -r line; do
  for c in torches_in_hand torches_thrown ruins_searched_by finds_held_up wounds_bound bandaged at_ease pastimes torches_drawn; do
    [ "$(field "$line" $c)" -eq 0 ] || fail "with --chores=off they are at it still: $c=$(field "$line" $c)"
  done
done < <(grep '^UI ' "$OUT/none.log")
[ "$(grep '^UI ' "$OUT/none.log" | tail -1 | grep -o ' torches_lit=[0-9]*' | cut -d= -f2)" -ge 1 ] || fail "with --chores=off the rules should still set the houses alight"
[ "$(cat "$OUT"/*.log | grep -c '^Saved screenshot')" -eq 6 ] || fail "missing screenshots"
echo "UI chores screenshot test OK: $OUT"
