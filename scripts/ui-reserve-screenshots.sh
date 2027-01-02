#!/usr/bin/env bash
# Scripted-input screenshot test for an army's reserve (ArmySystem.Reserve.cs). Seed 1234, test mode: sixteen soldiers of yours
# (spearmen, archers and four riders) and the same of a rival's 40 columns east (`spawn`). You select yours (a drag round
# them), press F8 (army 1) and have it hold the place where the enemy stands. On the march it holds its riders back behind the
# line (`untilreserve trailing`); once the fronts meet they go round the enemy's flank, gold chevrons on the ground and the gold
# flag showing where (`untilreserve flanking`), and fall on them, a gold shock ring bursting over the enemy (`untilreserve
# striking`). Holds reserve: off then keeps the whole army in the line. Saves PNGs to OUT_DIR and fails if the UI state is
# not as expected.
# Usage: scripts/ui-reserve-screenshots.sh [OUT_DIR]
set -euo pipefail
OUT="$(realpath -m "${1:-screenshots/reserve}")"
mkdir -p "$OUT"
cd "$(dirname "$0")/.."
dotnet build game/Game.csproj -v q -nologo >/dev/null
[ -d game/.godot ] || godot --headless --path game --import >/dev/null 2>&1 || true

fail() { echo "UI reserve test failed: $1" >&2; exit 1; }
field() { [[ "$1" =~ (^| )$2=([^ ]+) ]] && echo "${BASH_REMATCH[2]}"; }

STEPS="
wait 20
spawn spearman 236,410 8
spawn archer 232,410 4
spawn rider 230,418 4
spawn spearman 276,410 8 1
spawn archer 280,410 4 1
spawn rider 282,418 4 1
ticks 2
camera 256,414 0 70 40
wait 5
dragworld 226,g,404 240,g,424
wait 2
key f8
ticks 2
clickui army_more
ticks 2
clickui army_goal_hold
wait 2
clickworld 278,g,414
camera 260,414 0 48 42
ticks 2
print
untilreserve trailing 900
ticks 20
mouseworld 262,g,380
wait 2
print
shot $OUT/ui-reserve-trailing.png
untilreserve flanking 1800
ticks 25
mouseworld 262,g,380
wait 2
print
shot $OUT/ui-reserve-flanking.png
untilreserve striking 1800
ticks 12
mouseworld 262,g,380
wait 1
print
shot $OUT/ui-reserve-strike.png
clickui army_reserve
ticks 30
mouseworld 262,g,380
wait 2
print
shot $OUT/ui-reserve-off.png
"
LOG="$OUT/ui-reserve.log"
xvfb-run -a -s "-screen 0 1600x900x24" \
  godot --path game --rendering-driver opengl3 -- --test-mode --seed=1234 --focus=262,414 --input="$STEPS" 2>&1 \
  | grep -E "^(UI|Saved|Screenshot|Input script)" | tee "$LOG"

! grep -q '^Input script' "$LOG" || fail "a scripted step found nothing to click"
mapfile -t UI < <(grep '^UI ' "$LOG")
[ "${#UI[@]}" -eq 5 ] || fail "expected 5 UI lines, got ${#UI[@]}"
[ "$(field "${UI[0]}" army_size)" -ge 16 ] && [ "$(field "${UI[0]}" army_reserve)" -eq 1 ] || fail "the army did not form with a reserve: ${UI[0]}"
[ "$(field "${UI[1]}" army_reserve_step)" = trailing ] && [ "$(field "${UI[1]}" army_reserve_count)" -ge 3 ] \
  || fail "no reserve held back on the march: ${UI[1]}"
[ "$(field "${UI[2]}" army_reserve_step)" = flanking ] || fail "the reserve did not go round the enemy: ${UI[2]}"
[ "$(field "${UI[3]}" army_reserve_strikes)" -ge 1 ] || fail "the reserve did not fall on the enemy: ${UI[3]}"
[ "$(field "${UI[4]}" army_reserve)" -eq 0 ] && [ "$(field "${UI[4]}" army_reserve_count)" -eq 0 ] \
  || fail "Holds reserve: off did not bring the reserve back into the line: ${UI[4]}"
echo "UI reserve test passed"
