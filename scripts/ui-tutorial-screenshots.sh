#!/usr/bin/env bash
# Scripted-input screenshot test for the tutorial (issue #402). Seed 1234, from the start screen: the Tutorial button
# starts a match against one Easy computer rival with fog of war, and the steps panel shows its first step. Moving the
# camera and box-selecting workers tick off the first two steps; Skip step passes over gathering wood; Hide folds the
# panel and Show opens it again; the selected workers build a house, which ticks off its step from the match (Research Farming is next). A match
# from the Start match button has no tutorial. Saves PNGs to OUT_DIR and fails if the UI state is not as expected.
# Usage: scripts/ui-tutorial-screenshots.sh [OUT_DIR]
set -euo pipefail
OUT="$(realpath -m "${1:-screenshots/ui}")"
mkdir -p "$OUT"
cd "$(dirname "$0")/.."
dotnet build game/Game.csproj -v q -nologo >/dev/null
[ -d game/.godot ] || godot --headless --path game --import >/dev/null 2>&1 || true

fail() { echo "UI tutorial test failed: $1" >&2; exit 1; }
field() { [[ "$1" =~ (^| )$2=([^ ]+) ]] && echo "${BASH_REMATCH[2]}"; }

# Seed 1234, west start: town hall at 128..134 x 381..387, starting units in rows just south of it and open
# ground for a house south-east of it (as in ui-alerts-screenshots.sh).
STEPS="
wait 10
shot $OUT/ui-tutorial-start-screen.png
clickui start_tutorial
waitmatch
wait 10
print
shot $OUT/ui-tutorial-first-step.png
camera 131,389 45 55 22
wait 5
print
down 520,260
mouse 800,450
mouse 1080,640
up 1080,640
wait 3
print
shot $OUT/ui-tutorial-gather.png
clickui tutorial_skip
wait 2
print
clickui tutorial_hide
wait 2
print
shot $OUT/ui-tutorial-folded.png
clickui tutorial_hide
wait 2
key h
clickworld 140,g,394
key plus*2
ticks 500
wait 3
print
shot $OUT/ui-tutorial-house.png
"
LOG="$OUT/ui-tutorial.log"
xvfb-run -a -s "-screen 0 1600x900x24" \
  godot --path game --rendering-driver opengl3 -- --menu --seed=1234 --autosave=off --input="$STEPS" 2>&1 \
  | grep -E "^(UI|Saved|Screenshot|Input script)" | tee "$LOG"

! grep -q '^Input script' "$LOG" || fail "a scripted step found nothing to click"
mapfile -t UI < <(grep '^UI ' "$LOG")
[ "${#UI[@]}" -eq 6 ] || fail "expected 6 UI lines, got ${#UI[@]}"
line="${UI[0]}"
[ "$(field "$line" screen)" = match ] && [ "$(field "$line" tutorial)" -eq 1 ] && [ "$(field "$line" tutorial_step)" = LookAround ] \
  && [ "$(field "$line" tutorial_shown)" -eq 1 ] || fail "the Tutorial button did not start a match with the steps panel on its first step: $line"
[ "$(field "$line" computers)" -eq 1 ] || fail "the tutorial match does not have one computer rival: $line"
[ "$(field "${UI[1]}" tutorial_step)" = SelectWorkers ] && [ "$(field "${UI[1]}" tutorial_camera)" -eq 1 ] \
  || fail "moving the camera did not tick off the first step: ${UI[1]}"
[ "$(field "${UI[2]}" tutorial_step)" = GatherWood ] || fail "selecting workers did not tick off the second step: ${UI[2]}"
[ "$(field "${UI[3]}" tutorial_step)" = BuildHouse ] || fail "Skip step did not pass over gathering wood: ${UI[3]}"
[ "$(field "${UI[4]}" tutorial_folded)" -eq 1 ] || fail "Hide did not fold the panel: ${UI[4]}"
line="${UI[5]}"
[ "$(field "$line" tutorial_folded)" -eq 0 ] || fail "Show did not open the panel again: $line"
[ "$(field "$line" tutorial_step)" = Research ] || fail "building a house did not tick off its step: $line"

# A match from the Start match button has no tutorial.
STEPS="
wait 10
clickui start_button
waitmatch
wait 5
print
"
LOG="$OUT/ui-tutorial-plain.log"
xvfb-run -a -s "-screen 0 1600x900x24" \
  godot --path game --rendering-driver opengl3 -- --menu --seed=1234 --autosave=off --input="$STEPS" 2>&1 \
  | grep -E "^(UI|Saved|Screenshot|Input script)" | tee "$LOG"
mapfile -t UI < <(grep '^UI ' "$LOG")
[ "${#UI[@]}" -eq 1 ] && [ "$(field "${UI[0]}" tutorial)" -eq 0 ] || fail "a match from Start match has the tutorial: ${UI[*]}"
[ "$(cat "$OUT"/ui-tutorial.log | grep -c '^Saved screenshot')" -eq 5 ] || fail "missing screenshots"
echo "UI tutorial screenshot test OK: $OUT"
