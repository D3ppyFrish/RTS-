#!/usr/bin/env bash
# Scripted-input screenshot test for computer players' leaders. A match from the command line against a Normal computer
# led by Vessa Quickbrand: about 20 seconds in, her greeting shows as an alert, and the rival's truce button names her.
# Then the start screen with Old Maudrin picked for the rival: the rival row shows him in its leader picker. Saves PNGs
# to OUT_DIR and fails if the UI state is not as expected.
# Usage: scripts/ui-leaders-screenshots.sh [OUT_DIR]
set -euo pipefail
OUT="$(realpath -m "${1:-screenshots/ui}")"
mkdir -p "$OUT"
cd "$(dirname "$0")/.."
dotnet build game/Game.csproj -v q -nologo >/dev/null
[ -d game/.godot ] || godot --headless --path game --import >/dev/null 2>&1 || true

fail() { echo "UI leaders test failed: $1" >&2; exit 1; }
field() { [[ "$1" =~ (^| )$2=([^ ]+) ]] && echo "${BASH_REMATCH[2]}"; }

STEPS="
wait 10
camera 131,389 45 55 30
wait 3
print
ticks 520
wait 5
print
shot $OUT/ui-leader-greeting.png
"
LOG="$OUT/ui-leaders.log"
xvfb-run -a -s "-screen 0 1600x900x24" \
  godot --path game --rendering-driver opengl3 -- --seed=1234 --ai --ai-level=normal --ai-leader=none,vessa --input="$STEPS" 2>&1 \
  | grep -E "^(UI|Saved|Screenshot|Input script)" | tee "$LOG"
! grep -q '^Input script' "$LOG" || fail "a scripted step found nothing to click"
mapfile -t UI < <(grep '^UI ' "$LOG")
[ "${#UI[@]}" -eq 2 ] || fail "expected 2 UI lines, got ${#UI[@]}"
[ "$(field "${UI[0]}" leaders)" = "none,vessa" ] || fail "the computer is not led by Vessa: ${UI[0]}"
[[ ",$(field "${UI[0]}" alert_kinds)," != *,LeaderSays,* ]] || fail "a leader spoke before her greeting: ${UI[0]}"
[[ ",$(field "${UI[1]}" alert_kinds)," == *,LeaderSays,* ]] || fail "no greeting from the rival's leader: ${UI[1]}"

STEPS="
wait 10
print
shot $OUT/ui-leader-start-screen.png
"
LOG="$OUT/ui-leaders-start.log"
xvfb-run -a -s "-screen 0 1600x900x24" \
  godot --path game --rendering-driver opengl3 -- --menu --seed=1234 --ai-leader=none,maudrin --input="$STEPS" 2>&1 \
  | grep -E "^(UI|Saved|Screenshot|Input script)" | tee "$LOG"
mapfile -t UI < <(grep '^UI ' "$LOG")
[ "${#UI[@]}" -eq 1 ] || fail "expected 1 UI line on the start screen, got ${#UI[@]}"
[ "$(field "${UI[0]}" screen)" = start ] && [ "$(field "${UI[0]}" leader)" = maudrin ] && [ "$(field "${UI[0]}" leaders)" -ge 4 ] \
  || fail "the start screen does not show Old Maudrin for the rival: ${UI[0]}"
[ "$(cat "$OUT"/ui-leaders.log "$OUT"/ui-leaders-start.log | grep -c '^Saved screenshot')" -eq 2 ] || fail "missing screenshots"
echo "UI leaders screenshot test OK: $OUT"
