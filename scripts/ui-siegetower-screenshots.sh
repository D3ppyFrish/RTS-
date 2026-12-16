#!/usr/bin/env bash
# Scripted-input screenshot test for siege towers. In test mode: an enemy stone wall stands across open grass, and a
# siege tower is put down west of it, selected and sent to its foot. Left standing there it lets its bridge down onto the top (no workers, no
# wood), and spearmen sent past the wall climb through it, over the wall and down the far side (a close look at the tower against the face on the way).
# Saves PNGs to OUT_DIR and fails if the UI state is not as expected.
# Usage: scripts/ui-siegetower-screenshots.sh [OUT_DIR]
set -euo pipefail
OUT="$(realpath -m "${1:-screenshots/siege-tower}")"
mkdir -p "$OUT"
cd "$(dirname "$0")/.."
dotnet build game/Game.csproj -v q -nologo >/dev/null
[ -d game/.godot ] || godot --headless --path game --import >/dev/null 2>&1 || true

fail() { echo "UI siege tower test failed: $1" >&2; exit 1; }
field() { [[ "$1" =~ (^| )$2=([^ ]+) ]] && echo "${BASH_REMATCH[2]}"; }

# Open grass south-east of the west town hall (152..176 x 393..412): the enemy's stone wall runs along x = 166 from
# z = 395 to 405 (see ui-climb-screenshots.sh).
WALL=""
for z in $(seq 395 405); do WALL+="building stone_wall 166,$z 1"$'\n'; done
STEPS="
wait 20
clickui test_tab_world
${WALL}spawn siege_tower 158,400
ticks 40
camera 161,400 300 40 18
wait 3
dragworld 155,g,397 160,g,403
wait 2
print
clickworld 165,g,400 right
ticks 60
camera 161,400 160 40 18
wait 3
shot $OUT/ui-tower-rolling.png
key plus*3
ticks 900
key minus*3
wait 5
print
camera 164,400 160 34 14
wait 5
shot $OUT/ui-tower-down.png
camera 165,401 150 24 9
wait 5
shot $OUT/ui-tower-close.png
spawn spearman 158,405 4
ticks 40
camera 161,400 300 40 18
wait 3
dragworld 155,g,403 161,g,408
wait 2
clickworld 171,g,401 right
key plus*3
ticks 900
key minus*3
camera 164,400 300 34 14
wait 5
print
shot $OUT/ui-tower-climbed.png
"
LOG="$OUT/ui-siegetower.log"
xvfb-run -a -s "-screen 0 1600x900x24" \
  godot --path game --rendering-driver opengl3 -- --test-mode --factions=settlers,orcs --input="$STEPS" 2>&1 \
  | grep -E "^(UI|Saved|Screenshot|Input script)" | tee "$LOG"

! grep -q '^Input script' "$LOG" || fail "a scripted step failed: $(grep '^Input script' "$LOG")"
mapfile -t UI < <(grep '^UI ' "$LOG")
[ "${#UI[@]}" -eq 3 ] || fail "expected 3 UI lines, got ${#UI[@]}"
[ "$(field "${UI[0]}" siege_towers)" -eq 1 ] && [ "$(field "${UI[0]}" siege_towers_down)" -eq 0 ] || fail "no siege tower to send: ${UI[0]}"
[ "$(field "${UI[1]}" siege_towers_down)" -eq 1 ] && [ "$(field "${UI[1]}" ladders)" -eq 0 ] || fail "the tower did not let its bridge down: ${UI[1]}"
[ "$(field "${UI[2]}" siege_towers_down)" -eq 1 ] || fail "the tower's bridge came up: ${UI[2]}"
[ "$(field "${UI[2]}" over_siege_tower)" -ge 2 ] || fail "nobody climbed over through the tower: ${UI[2]}"
[ "$(grep -c '^Saved screenshot' "$LOG")" -eq 4 ] || fail "missing screenshots"
echo "UI siege tower screenshot test OK: $OUT"
