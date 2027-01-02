#!/usr/bin/env bash
# Scripted-input screenshot test for workers at their trades, in test mode with goods in store: two farmers up and down
# the rows of their field (FieldRenderer.cs: wheat mown, rows hoed), craftsmen of the town at the benches of a sawmill,
# a mason's yard and a smelter at work (TownLife.Crafts.cs), fishers at the water's edge, quarrymen at the stone and
# foresters digging and planting where their lodge's next saplings go (FieldRenderer.Posts.cs). Each with its own tool
# in hand and its own motion (DetailedUnits.Trades.cs), all counted. Then the same field, sawmill, hut and lodge with
# --trades=off --fields=off --posts=off, where nobody takes up a tool and everybody stays where the rules have them.
# Saves PNGs to OUT_DIR and fails if the UI state is not as expected.
# Usage: scripts/ui-trades-screenshots.sh [OUT_DIR]
set -euo pipefail
OUT="$(realpath -m "${1:-screenshots/trades}")"
mkdir -p "$OUT"
cd "$(dirname "$0")/.."
dotnet build game/Game.csproj -v q -nologo >/dev/null
[ -d game/.godot ] || godot --headless --path game --import >/dev/null 2>&1 || true

fail() { echo "UI trades test failed: $1" >&2; exit 1; }
field() { [[ "$1" =~ (^| )$2=([^ ]+) ]] && echo "${BASH_REMATCH[2]}"; }
# How often KIND stands counted in LIST, a field of a "print" line ("Rod:3,Spade:2" or "none").
count() { [[ ",$(field "$1" "$2")," =~ ,$3:([0-9]+), ]] && echo "${BASH_REMATCH[1]}" || echo 0; }

# Seed 1234, west start: town hall at 128..134 x 381..387, open grass south and east of it, the sea to the west. Everyone
# is watched from close up: tools and strokes are only drawn, and so only counted, for units drawn in detail.
FARM="
camera 158,387 25 34 8
wait 3
building farm 155,384
ticks 3
spawn worker 157,392 2
ticks 2
work farm 2
ticks 40
ripen
ticks 150
"
SAWMILL="
camera 145,388 0 40 14
wait 3
building sawmill 139,380
ticks 3
spawn worker 142,386 1
ticks 2
work sawmill 1
"
HUT="
camera 87,386 60 30 10
wait 3
building fishing_hut 82,383
building fishing_hut 82,384
building fishing_hut 83,384
ticks 3
spawn worker 88,386 2
ticks 2
work fishing_hut 2
"
LODGE="
camera 124,406 20 34 10
wait 3
building forester_lodge 120,400
ticks 3
spawn worker 126,402 2
ticks 2
work forester_lodge 2
"
STEPS="
wait 20
key f1
print
$FARM
print
shot $OUT/ui-trades-farm.png
$SAWMILL
building mason_yard 146,380
building smelter 136,390
ticks 3
spawn worker 148,386 1
ticks 2
work mason_yard 1
ticks 2
spawn worker 141,396 1
ticks 2
work smelter 1
untilwork Saw 1 500
untilwork Chisel 1 500
lookwork Saw 10 18 6
ticks 30
print
shot $OUT/ui-trades-bench.png
$HUT
untilwork Fish 2 400
lookwork Fish 150 20 7
ticks 120
shot $OUT/ui-trades-fishers.png
ticks 130
print
camera 142,408 20 34 10
wait 3
building quarry 140,401
ticks 3
spawn worker 146,408 2
ticks 2
work quarry 2
untilwork Pick 2 400
lookwork Pick 40 20 7
ticks 60
print
shot $OUT/ui-trades-quarry.png
$LODGE
untilwork Dig 2 400
lookwork Dig 60 20 7
ticks 60
shot $OUT/ui-trades-forester-dig.png
untilwork Plant 1 400
lookwork Plant 60 20 7
ticks 70
print
shot $OUT/ui-trades-forester-plant.png
ticks 150
print
"
LOG="$OUT/ui-trades.log"
xvfb-run -a -s "-screen 0 1600x900x24" \
  godot --path game --rendering-driver opengl3 -- --test-mode --hud=off --goods=90 --input="$STEPS" 2>&1 \
  | grep -E "^(UI|Saved|Screenshot|Input script)" | tee "$LOG" | cut -c1-400

! grep -q '^Input script' "$LOG" || fail "a scripted step failed: $(grep '^Input script' "$LOG")"
mapfile -t UI < <(grep '^UI ' "$LOG")
[ "${#UI[@]}" -eq 7 ] || fail "expected 7 UI lines, got ${#UI[@]}"
SAY() { echo "${1:0:60}... $(grep -oE "(tools_taken|labours|clods_thrown|saplings_set|fish_landed|fields|field_hands|most_field_hands|rows_mown|rows_hoed|wheat_cut|at_posts|most_at_posts|posts_taken|holes_dug|craftsmen|at_bench|came_to_work|saplings)=[^ ]*" <<<"$1" | tr '\n' ' ')"; }
[ "$(field "${UI[0]}" tools_taken)" = none ] || fail "tools taken up before any work: $(SAY "${UI[0]}")"
[ "$(field "${UI[1]}" fields)" -eq 1 ] || fail "the farm has no crops: $(SAY "${UI[1]}")"
[ "$(field "${UI[1]}" most_field_hands)" -eq 2 ] || fail "the two farmers were not both out on their rows: $(SAY "${UI[1]}")"
[ "$(field "${UI[1]}" wheat_cut)" -ge 4 ] || fail "no wheat was cut: $(SAY "${UI[1]}")"
[ "$(count "${UI[1]}" tools_taken Scythe)" -ge 1 ] || fail "nobody took up a scythe: $(SAY "${UI[1]}")"
[ "$(count "${UI[1]}" labours Mow)" -ge 1 ] || fail "no stroke of the scythe: $(SAY "${UI[1]}")"
[ "$(field "${UI[2]}" came_to_work)" -ge 2 ] || fail "no craftsmen came out to the benches: $(SAY "${UI[2]}")"
[ "$(field "${UI[2]}" at_bench)" -ge 2 ] || fail "the craftsmen are not at their benches: $(SAY "${UI[2]}")"
[ "$(count "${UI[2]}" labours Saw)" -ge 1 ] || fail "no stroke of the saw: $(SAY "${UI[2]}")"
[ "$(field "${UI[3]}" most_at_posts)" -ge 2 ] || fail "the fishers did not go down to the water: $(SAY "${UI[3]}")"
[ "$(count "${UI[3]}" tools_taken Rod)" -ge 2 ] || fail "the fishers have no rods: $(SAY "${UI[3]}")"
[ "$(field "${UI[3]}" fish_landed)" -ge 1 ] || fail "no fish was landed: $(SAY "${UI[3]}")"
[ "$(field "${UI[4]}" posts_taken)" -ge 4 ] || fail "the quarrymen did not go to the stone: $(SAY "${UI[4]}")"
[ "$(count "${UI[4]}" labours Pick)" -ge 1 ] || fail "no stroke of the pick: $(SAY "${UI[4]}")"
[ "$(count "${UI[5]}" labours Dig)" -ge 1 ] || fail "no stroke of the foresters' spades: $(SAY "${UI[5]}")"
[ "$(field "${UI[5]}" holes_dug)" -ge 1 ] || fail "no hole was dug for a sapling: $(SAY "${UI[5]}")"
[ "$(field "${UI[5]}" saplings_set)" -ge 1 ] || fail "no sapling was set: $(SAY "${UI[5]}")"
[ "$(field "${UI[6]}" saplings)" -ge 1 ] || fail "the lodge planted no sapling: $(SAY "${UI[6]}")"
[ "$(grep -c '^Saved screenshot' "$LOG")" -eq 6 ] || fail "missing screenshots"

# The old ways: workers with what their models hold, farms of bare soil, and nobody off the spot the rules have them on.
STEPS="
wait 20
key f1
$FARM
$SAWMILL
$HUT
ticks 100
$LODGE
ticks 150
print
"
LOG="$OUT/ui-trades-off.log"
xvfb-run -a -s "-screen 0 1600x900x24" \
  godot --path game --rendering-driver opengl3 -- --test-mode --hud=off --goods=90 --trades=off --fields=off --posts=off --input="$STEPS" 2>&1 \
  | grep -E "^(UI|Input script)" | tee "$LOG" | cut -c1-400
! grep -q '^Input script' "$LOG" || fail "a scripted step failed with --trades=off: $(grep '^Input script' "$LOG")"
OFF="$(grep '^UI ' "$LOG" | tail -1)"
[ "$(field "$OFF" tools_taken)" = none ] || fail "tools taken up with --trades=off: $(SAY "$OFF")"
[ "$(field "$OFF" craftsmen)" -eq 0 ] && [ "$(field "$OFF" came_to_work)" -eq 0 ] || fail "craftsmen at the benches with --trades=off: $(SAY "$OFF")"
[ "$(field "$OFF" fields)" -eq 0 ] && [ "$(field "$OFF" most_field_hands)" -eq 0 ] || fail "crops or farmers out with --fields=off: $(SAY "$OFF")"
[ "$(field "$OFF" posts_taken)" -eq 0 ] || fail "workers at posts with --posts=off: $(SAY "$OFF")"
echo "UI trades screenshot test OK: $OUT"
