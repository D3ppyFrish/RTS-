#!/usr/bin/env bash
# Scripted-input screenshot test for governor modes and zones (issue #343, rules in #326): the town hall is
# selected and its governor set to Zones (the Zones button; the focus starts on Growth). The Paint zones buttons
# drag out a homes zone east of the hall, a keep-clear zone south of it and a farms zone south-east, and the
# zones show on the ground while the hall is selected. With no other orders the governor builds its houses and
# farms only inside those zones (the player researches farming from the tech tree, as the governor recommends). Then Ctrl+Shift+U steps the focus to Army and Shift+U steps the mode on to On,
# then Off. Saves PNGs to OUT_DIR and fails if the UI state is not as expected.
# Usage: scripts/ui-zones-screenshots.sh [OUT_DIR]
set -euo pipefail
OUT="$(realpath -m "${1:-screenshots/zones}")"
mkdir -p "$OUT"
cd "$(dirname "$0")/.."
dotnet build game/Game.csproj -v q -nologo >/dev/null
[ -d game/.godot ] || godot --headless --path game --import >/dev/null 2>&1 || true

# Seed 1234, west start: town hall at 128..134 x 381..387, starting units in rows just south of it, and open
# ground at 136..147 x 390..397. --goods=300 pays for the houses and farms without waiting on the gatherers, and
# leaves little enough food that the governor wants a farm (it builds one once food is under 100).
STEPS="
wait 20
camera 108,388 40 55 32
wait 5
clickworld 131,g,384
wait 3
clickui governor_zones
wait 2
print
clickui zone_homes
mouseworld 136,g,376
down here
mouseworld 146,g,386
wait 2
up here
ticks 2
clickui zone_keep_clear
mouseworld 128,g,389
down here
mouseworld 134,g,393
wait 2
up here
ticks 2
clickui zone_farms
mouseworld 136,g,390
down here
mouseworld 147,g,399
wait 3
print
shot $OUT/ui-zones-paint.png
up here
ticks 2
key escape
wait 2
print
mouse 800,500
key k
wait 3
clickui tech_farming
ticks 2
key k
wait 2
key plus*2
ticks 3000
ticks 3000
camera 124,388 40 55 32
wait 5
clickworld 131,g,384
wait 3
mouse 800,500
wait 2
print
shot $OUT/ui-zones-built.png
key ctrl+shift+u
ticks 2
print
key shift+u
ticks 2
print
key shift+u
ticks 2
print
"
LOG="$OUT/ui-zones.log"
xvfb-run -a -s "-screen 0 1600x900x24" \
  godot --path game --rendering-driver opengl3 -- --goods=300 --input="$STEPS" 2>&1 | grep -E "^(UI|Saved|Screenshot|Input script)" | tee "$LOG"

fail() { echo "UI zones test failed: $1" >&2; exit 1; }
field() { [[ "$1" =~ (^| )$2=([^ ]+) ]] && echo "${BASH_REMATCH[2]}"; }
! grep -q '^Input script' "$LOG" || fail "a scripted step found nothing to click"
mapfile -t UI < <(grep '^UI ' "$LOG")
[ "${#UI[@]}" -eq 7 ] || fail "expected 7 UI lines, got ${#UI[@]}"
[ "$(field "${UI[0]}" building)" = town_hall ] || fail "the town hall is not selected: ${UI[0]}"
[ "$(field "${UI[0]}" governor_mode)" = zones ] && [ "$(field "${UI[0]}" governor)" = growth ] \
  || fail "the Zones button did not give the hall a Growth governor in Zones mode: ${UI[0]}"
[ "$(field "${UI[1]}" tool)" = Zone ] && [ "$(field "${UI[1]}" paint_zone)" = farms ] || fail "no farms zone tool: ${UI[1]}"
[ "$(field "${UI[1]}" zone_preview)" -eq 120 ] || fail "the farms zone being dragged out is not 12 x 10: ${UI[1]}"
[ "$(field "${UI[1]}" zones)" -eq 2 ] && [ "$(field "${UI[1]}" zone_kinds)" = homes,keep-clear ] || fail "the homes and keep-clear zones were not painted: ${UI[1]}"
[ "$(field "${UI[2]}" tool)" = Select ] && [ "$(field "${UI[2]}" zones)" -eq 3 ] || fail "the farms zone was not painted, or Esc did not stop the tool: ${UI[2]}"
before="$(field "${UI[2]}" outside_zones)"
[ "$(field "${UI[3]}" in_zones)" -ge 2 ] || fail "the governor built nothing in its zones: ${UI[3]}"
[ "$(field "${UI[3]}" farms)" -ge 1 ] && [ "$(field "${UI[3]}" houses)" -ge 1 ] || fail "no farm or house was built: ${UI[3]}"
[ "$(field "${UI[3]}" outside_zones)" -eq "$before" ] || fail "the governor built outside its zones ($before before): ${UI[3]}"
[ "$(field "${UI[4]}" governor)" = army ] && [ "$(field "${UI[4]}" governor_mode)" = zones ] || fail "Ctrl+Shift+U did not step the focus to army: ${UI[4]}"
[ "$(field "${UI[5]}" governor_mode)" = on ] && [ "$(field "${UI[5]}" governor)" = army ] || fail "Shift+U did not step the mode to on: ${UI[5]}"
[ "$(field "${UI[6]}" governor_mode)" = off ] && [ "$(field "${UI[6]}" governor)" = none ] || fail "Shift+U did not step the mode to off: ${UI[6]}"
[ "$(grep -c '^Saved screenshot' "$LOG")" -eq 2 ] || fail "missing screenshots"
echo "UI zones screenshot test OK: $OUT"
