#!/usr/bin/env bash
# Scripted-input screenshot test for swapping out the wounded (ArmySystem.Rotation.cs). Seed 1234, test mode, a battle
# setup (--battle=8) at 260,416 with twelve more spearmen of yours close behind your line (so fresh soldiers stand within reach of the wounded however the fronts meet) and four more of the enemy's behind theirs, so the
# fronts grind on even when riders charge home (`spawn`): you select all your soldiers
# (a drag round them), press F8 (army 1) and have it hold the place where the enemy stands, fighting on (Reads battle off). As the fronts
# grind, its hurt soldiers at the front change places with fresh ones waiting behind (read the moment the first rests
# behind the line: `untilrest`); the army panel says how many rest and where. Swaps wounded: off turns it off, and those resting go back in. Saves PNGs to OUT_DIR and fails if the UI state
# is not as expected.
# Usage: scripts/ui-rotation-screenshots.sh [OUT_DIR]
set -euo pipefail
OUT="$(realpath -m "${1:-screenshots/rotation}")"
mkdir -p "$OUT"
cd "$(dirname "$0")/.."
dotnet build game/Game.csproj -v q -nologo >/dev/null
[ -d game/.godot ] || godot --headless --path game --import >/dev/null 2>&1 || true

fail() { echo "UI rotation test failed: $1" >&2; exit 1; }
field() { [[ "$1" =~ (^| )$2=([^ ]+) ]] && echo "${BASH_REMATCH[2]}"; }

STEPS="
wait 20
spawn spearman 252,416 12
spawn spearman 270,416 4 1
ticks 2
camera 252,410 0 55 34
wait 5
dragworld 248,g,404 258,g,428
wait 2
key f8
ticks 2
clickui army_more
ticks 2
clickui army_sense
ticks 2
clickui army_goal_hold
wait 2
clickworld 262,g,416
ticks 2
print
clickui speed_3
untilrest 900
clickui speed_1
ticks 20
mouseworld 300,g,380
wait 2
print
shot $OUT/ui-rotation-swapping.png
clickui army_rotate
ticks 30
mouseworld 300,g,380
wait 2
print
shot $OUT/ui-rotation-off.png
"
LOG="$OUT/ui-rotation.log"
xvfb-run -a -s "-screen 0 1600x900x24" \
  godot --path game --rendering-driver opengl3 -- --test-mode --seed=1234 --focus=260,416 --battle=8 --input="$STEPS" 2>&1 \
  | grep -E "^(UI|Saved|Screenshot|Input script)" | tee "$LOG"

! grep -q '^Input script' "$LOG" || fail "a scripted step found nothing to click"
mapfile -t UI < <(grep '^UI ' "$LOG")
[ "${#UI[@]}" -eq 3 ] || fail "expected 3 UI lines, got ${#UI[@]}"
[ "$(field "${UI[0]}" army_size)" -ge 12 ] || fail "the army did not form: ${UI[0]}"
[ "$(field "${UI[1]}" army_rotates)" -eq 1 ] && [ "$(field "${UI[1]}" army_swaps)" -ge 1 ] \
  || fail "no soldiers changed places in the line: ${UI[1]}"
[ "$(field "${UI[2]}" army_rotates)" -eq 0 ] && [ "$(field "${UI[2]}" army_resting)" -eq 0 ] \
  || fail "Swaps wounded: off did not send the resting back in: ${UI[2]}"
echo "UI rotation test passed"
