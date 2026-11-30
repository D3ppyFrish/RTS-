#!/usr/bin/env bash
# Scripted-input screenshot test for the Reptilians' Death roll. In test mode as the Reptilians with every tech, by
# day: two marsh shamans flood a line of grass into a shallow pool (Ctrl+Y) and scale guards walk into it, ready to
# roll (the unit panel says so). Settler spearmen are set down in the pool beside them and the fight starts; the
# guards' blows on the spearmen in the water roll them under and land half as hard again. Saves PNGs to OUT_DIR and
# fails if the UI state is not as expected.
# Usage: scripts/ui-death-roll-screenshots.sh [OUT_DIR]
set -euo pipefail
OUT="$(realpath -m "${1:-screenshots/death-roll}")"
mkdir -p "$OUT"
cd "$(dirname "$0")/.."
dotnet build game/Game.csproj -v q -nologo >/dev/null
[ -d game/.godot ] || godot --headless --path game --import >/dev/null 2>&1 || true

fail() { echo "UI death roll test failed: $1" >&2; exit 1; }
field() { [[ "$1" =~ (^| )$2=([^ ]+) ]] && echo "${BASH_REMATCH[2]}"; }

# Open grass south-east of the west town hall (152..176 x 393..412): the shamans flood a line along z = 402.
STEPS="
wait 20
clickui test_tab_world
clickui test_techs_0
ticks 4
spawn marsh_shaman 158,396 2
ticks 10
camera 160,398 0 45 16
wait 3
dragworld 153,g,391 164,g,401
wait 2
key ctrl+y
wait 2
mouseworld 155,g,402
down here
mouseworld 165,g,402
wait 1
up here
ticks 10
spawn scale_guard 157,402 4
ticks 40
dragworld 154,g,400 160,g,405
wait 2
print
camera 159,402 18 38 14
wait 3
shot $OUT/ui-death-roll-ready.png
spawn spearman 159,402 5 1
ticks 50
clickworld 157,g,402
wait 2
print
camera 158,402 30 34 11
wait 3
shot $OUT/ui-death-roll-fight.png
"
LOG="$OUT/ui-death-roll.log"
xvfb-run -a -s "-screen 0 1600x900x24" \
  godot --path game --rendering-driver opengl3 -- --test-mode --factions=reptilians,settlers --input="$STEPS" 2>&1 \
  | grep -E "^(UI|Saved|Screenshot|Input script)" | tee "$LOG"

! grep -q '^Input script' "$LOG" || fail "a scripted step failed: $(grep '^Input script' "$LOG")"
mapfile -t UI < <(grep '^UI ' "$LOG")
[ "${#UI[@]}" -eq 2 ] || fail "expected 2 UI lines, got ${#UI[@]}"
[ "$(field "${UI[0]}" floods)" -eq 1 ] || fail "the ground did not flood: ${UI[0]}"
[ "$(field "${UI[0]}" rollers)" -ge 2 ] || fail "no scale guards stand in the water ready to roll: ${UI[0]}"
[ "$(field "${UI[0]}" death_rolls)" -eq 0 ] || fail "death rolls before the fight: ${UI[0]}"
[ "$(field "${UI[1]}" death_rolls)" -ge 1 ] || fail "no death roll landed in the fight: ${UI[1]}"
[ "$(grep -c '^Saved screenshot' "$LOG")" -eq 2 ] || fail "missing screenshots"
echo "UI death roll screenshot test OK: $OUT"
