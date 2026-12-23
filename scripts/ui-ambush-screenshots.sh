#!/usr/bin/env bash
# Scripted-input screenshot test for setting an ambush (ArmySystem.Ambush.cs). Seed 1234, a battle setup (--battle=8) at
# 240,400, with woods to the north-west: you select your eight soldiers and press F8, and they form an army. Set an ambush with
# the trap at 226,398, well away from the enemy: the army gets into cover in the woods and lies in wait there, hidden
# (read once it waits: `untilambush waiting`). Then the trap is moved onto the enemy's line at 246,400, where there is no
# cover: the army lies in wait there in plain sight, the enemy finds it, and it springs the ambush and fights (`untilambush sprung`).
# Saves PNGs to OUT_DIR and fails if the UI state is not as expected.
# Usage: scripts/ui-ambush-screenshots.sh [OUT_DIR]
set -euo pipefail
OUT="$(realpath -m "${1:-screenshots/ambush}")"
mkdir -p "$OUT"
cd "$(dirname "$0")/.."
dotnet build game/Game.csproj -v q -nologo >/dev/null
[ -d game/.godot ] || godot --headless --path game --import >/dev/null 2>&1 || true

fail() { echo "UI ambush test failed: $1" >&2; exit 1; }
field() { [[ "$1" =~ (^| )$2=([^ ]+) ]] && echo "${BASH_REMATCH[2]}"; }

# Your soldiers stand at x 234, z 393..407; the enemy's at x 246.
STEPS="
wait 20
camera 236,398 0 50 40
wait 5
dragworld 228,g,388 238,g,412
wait 2
key f8
ticks 2
wait 2
clickui army_goal_ambush
wait 2
clickworld 226,g,398
ticks 2
print
untilambush waiting
ticks 30
wait 2
camera 220,396 0 24 38
wait 5
print
shot $OUT/ui-ambush-waiting.png
camera 236,398 0 50 40
wait 5
clickui army_goal_ambush
wait 2
wait 2
clickworld 246,g,400
ticks 2
untilambush sprung
ticks 20
camera 244,398 0 45 36
wait 5
print
shot $OUT/ui-ambush-sprung.png
"
LOG="$OUT/ui-ambush.log"
xvfb-run -a -s "-screen 0 1600x900x24" \
  godot --path game --rendering-driver opengl3 -- --seed=1234 --focus=240,400 --battle=8 --input="$STEPS" 2>&1 \
  | grep -E "^(UI|Saved|Screenshot|Input script)" | tee "$LOG"

! grep -q '^Input script' "$LOG" || fail "a scripted step found nothing to click or timed out"
mapfile -t UI < <(grep '^UI ' "$LOG")
[ "${#UI[@]}" -eq 3 ] || fail "expected 3 UI lines, got ${#UI[@]}"
[ "$(field "${UI[0]}" army_goal)" = ambush ] && [ "$(field "${UI[0]}" army_ambush)" = hiding ] || fail "Set an ambush did not send the army into cover: ${UI[0]}"
[ "$(field "${UI[1]}" army_ambush)" = waiting ] || fail "the army is not lying in wait: ${UI[1]}"
[ "$(field "${UI[1]}" army_hidden)" -ge 4 ] || fail "too few soldiers hidden in cover: ${UI[1]}"
[ "$(field "${UI[2]}" army_springs)" -ge 1 ] || fail "the army did not spring its ambush: ${UI[2]}"
[ "$(grep -c '^Saved screenshot' "$LOG")" -eq 2 ] || fail "missing screenshots"
echo "UI ambush screenshot test OK: $OUT"
