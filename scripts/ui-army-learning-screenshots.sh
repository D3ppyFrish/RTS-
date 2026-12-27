#!/usr/bin/env bash
# Scripted-input screenshot test for armies learning from past battles (ArmySystem.Learning.cs). Seed 1234, a battle
# setup (--battle=8) at 260,416: your side remembers that the enemy's mages killed 7 of its soldiers (`teach`), you
# select your eight soldiers, press F8 (army 1) and have it hold where it stands, fighting on (Reads battle off). Facing that rival, it goes spread out
# because of the lesson, and the army panel's Learned line says what it remembers and that it acts on it; Ignores
# lessons turns that off. Saves PNGs to OUT_DIR and fails if the UI state is not as expected.
# Usage: scripts/ui-army-learning-screenshots.sh [OUT_DIR]
set -euo pipefail
OUT="$(realpath -m "${1:-screenshots/army-learning}")"
mkdir -p "$OUT"
cd "$(dirname "$0")/.."
dotnet build game/Game.csproj -v q -nologo >/dev/null
[ -d game/.godot ] || godot --headless --path game --import >/dev/null 2>&1 || true

fail() { echo "UI army learning test failed: $1" >&2; exit 1; }
field() { [[ "$1" =~ (^| )$2=([^ ]+) ]] && echo "${BASH_REMATCH[2]}"; }

# Your soldiers stand at x 254, z 409..423; the enemy's at x 266.
STEPS="
wait 20
teach 1 caster 7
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
clickworld 252,g,416
ticks 40
mouseworld 300,g,380
wait 2
print
shot $OUT/ui-army-learned.png
clickui army_learn
ticks 30
mouseworld 300,g,380
wait 2
print
shot $OUT/ui-army-ignores-lessons.png
"
LOG="$OUT/ui-army-learning.log"
xvfb-run -a -s "-screen 0 1600x900x24" \
  godot --path game --rendering-driver opengl3 -- --seed=1234 --focus=260,416 --battle=8 --input="$STEPS" 2>&1 \
  | grep -E "^(UI|Saved|Screenshot|Input script)" | tee "$LOG"

! grep -q '^Input script' "$LOG" || fail "a scripted step found nothing to click"
mapfile -t UI < <(grep '^UI ' "$LOG")
[ "${#UI[@]}" -eq 2 ] || fail "expected 2 UI lines, got ${#UI[@]}"
[ "$(field "${UI[0]}" army_learns)" -eq 1 ] && [ "$(field "${UI[0]}" army_learned)" = spread ] \
  || fail "the army did not go spread out from what it learned: ${UI[0]}"
[ "$(field "${UI[1]}" army_learns)" -eq 0 ] && [ "$(field "${UI[1]}" army_learned)" = none ] \
  || fail "Learns: off did not turn the lesson off: ${UI[1]}"
echo "UI army learning test passed"
