#!/usr/bin/env bash
# Scripted-input screenshot test for units caught in webs, roots, ice and quicksand (UnitRenderer.Snares.cs,
# Detail/DetailedUnits.Snares.cs, CombatRenderer.Snares.cs). In test mode as the Elves with every tech, giant spiders
# spit webs over archers, and druids' bolts root the spearmen that come at them: they are seen caught, heave at what
# holds them and tear loose, and it is heard. Then the same with --snares=off: they are caught by the rules just the same, but nothing
# of it shows. Then the lab's row (--lab=snare) shows one in a web, by roots, in quicksand and in the ice, and a rider in a
# web. Saves PNGs to OUT_DIR and fails if the counts are not as expected.
# Usage: scripts/ui-snare-screenshots.sh [OUT_DIR]
set -euo pipefail
OUT="$(realpath -m "${1:-screenshots/snare}")"
mkdir -p "$OUT"
cd "$(dirname "$0")/.."
dotnet build game/Game.csproj -v q -nologo >/dev/null
[ -d game/.godot ] || godot --headless --path game --import >/dev/null 2>&1 || true

fail() { echo "UI snare test failed: $1" >&2; exit 1; }
field() { [[ "$1" =~ (^| )$2=([^ ]+) ]] && echo "${BASH_REMATCH[2]}"; }

run() { # NAME ARGS... : the game played with the steps on stdin
  local log="$OUT/$1.log"; shift
  xvfb-run -a -s "-screen 0 1600x900x24" \
    godot --path game --rendering-driver opengl3 -- --hud=off "$@" --input="$(cat)" 2>&1 \
    | grep -E "^(UI|Saved|Screenshot|Input script)" | tee "$log" | cut -c1-200
  ! grep -q '^Input script' "$log" || fail "a scripted step failed: $(grep '^Input script' "$log")"
}

# Open grass south-east of the west town hall (152..176 x 393..412).
FIGHT="--test-mode --factions=elves,settlers --focus=164,402"
START="
wait 10
clickui test_tab_world
clickui test_techs_0
key f1
ticks 2
"
WEBS="spawn giant_spider 160,398 1
spawn giant_spider 160,402 1
spawn archer 168,396 1 1
spawn archer 168,401 1 1"
ROOTS="spawn druid 160,403 3
spawn spearman 171,403 4 1"
run web $FIGHT <<< "$START
$WEBS
untilsnared web 2 300
ticks 12
key space
looksnared 270 24 3
shot $OUT/ui-snare-web.png
key space
untilsnared free 1 600
ticks 4
print
"
run roots $FIGHT <<< "$START
$ROOTS
untilsnared roots 1 600
ticks 12
key space
looksnared 330 20 3
shot $OUT/ui-snare-roots.png
key space
untilsnared free 1 600
ticks 4
print
"
run off $FIGHT --snares=off <<< "$START
$WEBS
$ROOTS
ticks 90
print
"
run lab --world=512x64x512 --units=0 --focus=100,276 --lab=snare:knight,spearman,archer,knight,rider <<< "
wait 25
lab 25 14 4.5 1.5 0.5
shot $OUT/ui-snare-lab.png
lab 25 14 3 4 0.6
shot $OUT/ui-snare-rider.png
print
"

for held in web:WebCatch roots:RootGrip; do
  what="${held%:*}"; UI="$(grep '^UI ' "$OUT/$what.log")"
  [ "$(field "$UI" "caught_$what")" -ge 1 ] || fail "nobody is seen caught: caught_$what=$(field "$UI" "caught_$what")"
  [ "$(field "$UI" torn_free)" -ge 1 ] || fail "nobody tears loose ($what): torn_free=$(field "$UI" torn_free)"
  [ "$(field "$UI" heaves)" -ge 1 ] || fail "nobody fights what holds them ($what): heaves=$(field "$UI" heaves)"
  for heard in "${held#*:}" TearFree; do
    [[ "$(field "$UI" sound_kinds)" =~ $heard: ]] || fail "no $heard heard ($what): $(field "$UI" sound_kinds)"
  done
done
UI="$(grep '^UI ' "$OUT/off.log")"
[ "$(field "$UI" entanglements)" -ge 1 ] || fail "with --snares=off nobody is caught by the rules: entanglements=$(field "$UI" entanglements)"
[ "$(field "$UI" caught_web)$(field "$UI" caught_roots)" = 00 ] || fail "with --snares=off they are still seen caught: caught_roots=$(field "$UI" caught_roots)"
UI="$(grep '^UI ' "$OUT/lab.log")"
for kind in silk:2 roots:1 sand:1; do
  [ "$(field "$UI" "in_${kind%:*}")" -ge "${kind#*:}" ] || fail "the lab's row does not show those in ${kind%:*}: in_${kind%:*}=$(field "$UI" "in_${kind%:*}")"
done
[ "$(field "$UI" held_stiff)" -ge 1 ] || fail "nobody stands stiff in the ice: held_stiff=$(field "$UI" held_stiff)"
[ "$(cat "$OUT"/{web,roots,lab}.log | grep -c '^Saved screenshot')" -eq 4 ] || fail "missing screenshots"
echo "UI snare screenshot test OK: $OUT"
