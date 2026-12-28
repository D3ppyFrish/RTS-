#!/usr/bin/env bash
# Scripted-input screenshot test for calls for help between armies (rules: "Calls for help" under Armies in docs/rules.md,
# ArmySystem.Rescue.cs). Seed 1234, test mode at 260,416: six of your spearmen hold a spot with Reads battle off (so they are
# pinned there), and twelve more hold a spot 26 columns east. An enemy band falls on the six: they call for help, and the
# twelve weigh the call, march round to the enemy's flank without picking a fight and fall on them. Saves PNGs to OUT_DIR
# and fails if the UI state is not as expected.
# Usage: scripts/ui-rescue-screenshots.sh [OUT_DIR]
set -euo pipefail
OUT="$(realpath -m "${1:-screenshots/rescue}")"
mkdir -p "$OUT"
cd "$(dirname "$0")/.."
dotnet build game/Game.csproj -v q -nologo >/dev/null
[ -d game/.godot ] || godot --headless --path game --import >/dev/null 2>&1 || true

fail() { echo "UI rescue test failed: $1" >&2; exit 1; }
field() { [[ "$1" =~ (^| )$2=([^ ]+) ]] && echo "${BASH_REMATCH[2]}"; }

STEPS="
wait 20
spawn spearman 258,410 6
spawn spearman 284,410 12
ticks 2
key f1
camera 270,414 0 60 40
wait 5
dragworld 250,g,402 267,g,418
wait 2
key f8
ticks 2
clickui army_more
ticks 2
clickui army_sense
ticks 2
clickui army_goal_hold
wait 2
clickworld 258,g,410
ticks 2
wait 2
print
dragworld 276,g,400 300,g,422
wait 2
key f8
ticks 2
clickui army_goal_hold
wait 2
clickworld 285,g,411
ticks 60
wait 2
print
spawn spearman 258,419 9 1
ticks 50
wait 2
print
shot $OUT/ui-rescue-coming.png
ticks 160
wait 2
print
shot $OUT/ui-rescue-strike.png
"
LOG="$OUT/ui-rescue.log"
xvfb-run -a -s "-screen 0 1600x900x24" \
  godot --path game --rendering-driver opengl3 -- --seed=1234 --focus=260,416 --test-mode --input="$STEPS" 2>&1 \
  | grep -E "^(UI|Saved|Screenshot|Input script)" | tee "$LOG"

! grep -q '^Input script' "$LOG" || fail "a scripted step found nothing to click"
mapfile -t UI < <(grep '^UI ' "$LOG")
[ "${#UI[@]}" -eq 4 ] || fail "expected 4 UI lines, got ${#UI[@]}"
[ "$(field "${UI[0]}" army_reads)" = 0 ] || fail "the first army still reads the battle: ${UI[0]}"
[ "$(field "${UI[1]}" armies)" -eq 2 ] && [ "$(field "${UI[1]}" army_answers)" -eq 1 ] || fail "the second army was not formed answering calls: ${UI[1]}"
[ "$(field "${UI[2]}" army_rescue)" -ge 1 ] || fail "the second army did not answer the call: ${UI[2]}"
case "$(field "${UI[2]}" army_rescue_step)" in flanking|striking) ;; *) fail "the rescuer is not on its way round: ${UI[2]}" ;; esac
case "$(field "${UI[3]}" army_rescue_step)" in striking|none) ;; *) fail "the rescuer did not fall on the enemy: ${UI[3]}" ;; esac
[ "$(grep -c '^Saved screenshot' "$LOG")" -eq 2 ] || fail "missing screenshots"
echo "UI rescue screenshot test OK: $OUT"
