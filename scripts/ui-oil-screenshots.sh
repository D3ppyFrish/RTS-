#!/usr/bin/env bash
# Scripted-input screenshot test for boiling oil and walls showing their damage, in test mode: the Orcs' stone wall runs
# north and south with a stone gate in the middle and their archers and spearmen on top; your spearmen, a battering ram
# and siege engineers are sent at the gate. The defenders tip pots of boiling oil onto the crowd and the ram at its foot
# (it lies there burning, and your spearmen scramble out of it), and as the fire pots and the ram knock blocks out of
# the wall it cracks in stages, throwing chips and dust.
# Saves PNGs to OUT_DIR and fails if the UI state is not as expected.
# Usage: scripts/ui-oil-screenshots.sh [OUT_DIR]
set -euo pipefail
OUT="$(realpath -m "${1:-screenshots/oil}")"
mkdir -p "$OUT"
cd "$(dirname "$0")/.."
dotnet build game/Game.csproj -v q -nologo >/dev/null
[ -d game/.godot ] || godot --headless --path game --import >/dev/null 2>&1 || true

fail() { echo "UI boiling oil test failed: $1" >&2; exit 1; }
field() { [[ "$1" =~ (^| )$2=([^ ]+) ]] && echo "${BASH_REMATCH[2]}"; }

# Seed 1234, west start: open grass south-east of the town hall (152..176 x 393..412). The Orcs' stone wall runs along z
# at x = 166 from z = 394 to 406, the gate at (166, 400); their archers and spearmen are put down on top of it (a unit put
# down on a wall's column stands on its top). Your spearmen, a battering ram and siege engineers are put down west of it,
# box-selected and sent at the gate. The shot of the oil is taken paused as soon as two pools of it burn at once.
WALL=""
for z in $(seq 394 406); do [ "$z" -eq 400 ] || WALL+="building stone_wall 166,$z 1"$'\n'; done
STEPS="
wait 20
clickui test_tab_world
building stone_gate 166,400 1
${WALL}ticks 10
spawn archer 166,397 1 1
spawn archer 166,403 1 1
spawn spearman 166,399 1 1
spawn spearman 166,401 1 1
ticks 10
camera 162,400 270 40 20
wait 3
print
spawn spearman 158,398 4
spawn spearman 158,402 4
spawn battering_ram 157,400
spawn siege_engineer 154,397 3
spawn siege_engineer 154,403 3
ticks 20
dragworld 152,g,394 161,g,406
wait 2
clickworld 166,g,400 right
key f1
camera 165,400 90 32 13
untiloil 2
ticks 12
key space
wait 4
print
shot $OUT/ui-oil-burning.png
key space
ticks 300
camera 166,400 90 28 12
wait 4
print
shot $OUT/ui-oil-wall-cracked.png
ticks 600
camera 164,400 255 30 15
wait 4
print
shot $OUT/ui-oil-breach.png
"
LOG="$OUT/ui-oil.log"
xvfb-run -a -s "-screen 0 1600x900x24" \
  godot --path game --rendering-driver opengl3 -- --test-mode --factions=settlers,orcs --input="$STEPS" ${RTS_ARGS:-} 2>&1 \
  | grep -E "^(UI|Saved|Screenshot|Input script)" | tee "$LOG"

! grep -q '^Input script' "$LOG" || fail "a scripted step failed: $(grep '^Input script' "$LOG")"
mapfile -t UI < <(grep '^UI ' "$LOG")
[ "${#UI[@]}" -eq 4 ] || fail "expected 4 UI lines, got ${#UI[@]}"
[ "$(field "${UI[0]}" oil_poured)" -eq 0 ] || fail "oil poured before anyone came: ${UI[0]}"
[ "$(field "${UI[1]}" oil_pools)" -ge 2 ] || fail "no oil burning at the foot of the wall: ${UI[1]}"
[ "$(field "${UI[2]}" oil_burns)" -ge 1 ] || fail "the oil hurt nobody: ${UI[2]}"
# Which blocks the fire pots and the ram knock out, and so when the gate falls, is down to the match's random draws:
# a wall may show its damage while the oil burns or once the fight has gone on, so either print will do.
[ "$(field "${UI[1]}" cracked_walls)" -ge 1 ] || [ "$(field "${UI[2]}" cracked_walls)" -ge 1 ] || fail "no wall shows its damage: ${UI[1]} ${UI[2]}"
[ "$(field "${UI[3]}" oil_poured)" -ge 2 ] || fail "only one pot was poured: ${UI[3]}"
[ "$(grep -c '^Saved screenshot' "$LOG")" -eq 3 ] || fail "missing screenshots"
echo "UI boiling oil screenshot test OK: $OUT"
