#!/usr/bin/env bash
# Scripted-input screenshot test for the Gravebound, the undead host. First the start screen: the Gravebound picked
# (nine factions to choose from) and the match started with them. Then in test mode as the Gravebound: a close-up of a skeleton, a bone archer, a grave rider, a gravecaller and the lich, then
# Settler spearmen killed among skeletons: their souls fill the Gravebound's pool (shown as mana); last their crypts, chapel, ossuary and
# sepulchre (the town hall, house, barracks and storehouse in their own graveyard look); and their power, The Dead Walk:
# ten skeletons climb out of the ground, and sink back into it when their time is up. Saves PNGs to OUT_DIR
# and fails if the UI state is not as expected.
# Usage: scripts/ui-gravebound-screenshots.sh [OUT_DIR]
set -euo pipefail
OUT="$(realpath -m "${1:-screenshots/gravebound}")"
mkdir -p "$OUT"
cd "$(dirname "$0")/.."
dotnet build game/Game.csproj -v q -nologo >/dev/null
[ -d game/.godot ] || godot --headless --path game --import >/dev/null 2>&1 || true

fail() { echo "UI Gravebound test failed: $1" >&2; exit 1; }
field() { [[ "$1" =~ (^| )$2=([^ ]+) ]] && echo "${BASH_REMATCH[2]}"; }

START="
wait 10
clickui start_gravebound
wait 3
print
shot $OUT/ui-gravebound-start-screen.png
clickui start_button
waitmatch
wait 10
camera 131,391 25 40 13
wait 5
print
shot $OUT/ui-gravebound-start.png
"
LOG="$OUT/ui-gravebound-start.log"
xvfb-run -a -s "-screen 0 1600x900x24" \
  godot --path game --rendering-driver opengl3 -- --menu --seed=1234 --input="$START" 2>&1 \
  | grep -E "^(UI|Saved|Screenshot|Input script)" | tee "$LOG"
! grep -q '^Input script' "$LOG" || fail "a scripted step failed: $(grep '^Input script' "$LOG")"
mapfile -t UI < <(grep '^UI ' "$LOG")
[ "${#UI[@]}" -eq 2 ] || fail "expected 2 UI lines on the start screen run, got ${#UI[@]}"
[ "$(field "${UI[0]}" faction)" = gravebound ] || fail "the Gravebound were not picked: ${UI[0]}"
[ "$(field "${UI[1]}" screen)" = match ] || fail "the match did not start: ${UI[1]}"
[ "$(field "${UI[1]}" faction)" = gravebound ] || fail "you are not playing the Gravebound: ${UI[1]}"

# Seed 1234: the west start (player 0) has its town hall at 128..134 x 381..387; open grass south-east of it.
STEPS="
wait 20
clickui test_tab_world
spawn skeleton 155,398 1
spawn bone_archer 157,398 1
spawn grave_rider 159,398 1
spawn gravecaller 161,398 1
spawn lich 163,398 1
ticks 70
key F1
camera 159,398 15 14 4
wait 5
print
shot $OUT/ui-gravebound-close.png
camera 159,398 25 40 12
wait 5
shot $OUT/ui-gravebound-zoom.png
spawn skeleton 155,406 6
spawn spearman 158,406 4 1
ticks 400
camera 157,406 25 40 12
wait 5
print
shot $OUT/ui-gravebound-souls.png
building town_hall 146,414
building house 156,416
building barracks 163,414
building storehouse 172,415
ticks 2
camera 161,417 20 38 22
wait 5
shot $OUT/ui-gravebound-town.png
key F1
clickui test_tab_cheats
clickui test_power_0
ticks 2
camera 167,401 330 40 18
wait 3
print
clickui power_button
wait 1
clickworld 167,g,401
key F1
camera 167,401 335 26 9
ticks 118
print
shot $OUT/ui-gravebound-dead-walk.png
ticks 600
untilcoming back 1
ticks 9
shot $OUT/ui-gravebound-dead-back.png
print
"
LOG="$OUT/ui-gravebound.log"
xvfb-run -a -s "-screen 0 1600x900x24" \
  godot --path game --rendering-driver opengl3 -- --test-mode --factions=gravebound,settlers --input="$STEPS" 2>&1 \
  | grep -E "^(UI|Saved|Screenshot|Input script)" | tee "$LOG"

! grep -q '^Input script' "$LOG" || fail "a scripted step failed: $(grep '^Input script' "$LOG")"
mapfile -t UI < <(grep '^UI ' "$LOG")
[ "${#UI[@]}" -eq 5 ] || fail "expected 5 UI lines, got ${#UI[@]}"
[ "$(field "${UI[0]}" faction)" = gravebound ] || fail "you are not playing the Gravebound: ${UI[0]}"
[ "$(field "${UI[1]}" souls_reaped)" -ge 4 ] || fail "the dying gave no souls: ${UI[1]}"
[ "$(($(field "${UI[3]}" out_of_graves) - $(field "${UI[2]}" out_of_graves)))" -eq 10 ] \
  || fail "the ten called up by The Dead Walk were not drawn climbing out of the ground: ${UI[3]}"
[ "$(field "${UI[4]}" went_back)" -eq 10 ] || fail "the ten did not sink back into the ground as their time was up: ${UI[4]}"
echo "UI Gravebound test passed"
