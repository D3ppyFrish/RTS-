#!/usr/bin/env bash
# Scripted-input screenshot test for achievements (issue #407). A match from the command line against a Hard computer
# player: 40 of your units (the Settlers) bring down the Orcs' town hall within a few minutes. The Victory panel lists the
# achievements it earned, each marked New! (First victory, Master tactician, Swift as the tide, Founders and Not one
# stone). New match goes back to the start screen, whose Achievements button opens the list: those five lit with
# today's date, the rest still to earn. Close shuts it. A scripted run saves nothing, so it always starts with none.
# Saves PNGs to OUT_DIR and fails if the UI state is not as expected.
# Usage: scripts/ui-achievements-screenshots.sh [OUT_DIR]
set -euo pipefail
OUT="$(realpath -m "${1:-screenshots/ui}")"
mkdir -p "$OUT"
cd "$(dirname "$0")/.."
dotnet build game/Game.csproj -v q -nologo >/dev/null
[ -d game/.godot ] || godot --headless --path game --import >/dev/null 2>&1 || true

fail() { echo "UI achievements test failed: $1" >&2; exit 1; }
field() { [[ "$1" =~ (^| )$2=([^ ]+) ]] && echo "${BASH_REMATCH[2]}"; }

# Seed 1234: the Orcs' town hall (player 1) covers 652..658 x 381..387.
STEPS="
wait 10
camera 649,384 0 60 36
wait 5
dragworld 638,g,379 648,g,389
wait 2
clickworld 655,g,384 right
key plus*2
ticks 1200
wait 5
print
shot $OUT/ui-achievements-earned.png
clickui end_new
wait 5
print
clickui start_achievements
wait 3
print
shot $OUT/ui-achievements-list.png
clickui achievements_close
wait 2
print
"
LOG="$OUT/ui-achievements.log"
xvfb-run -a -s "-screen 0 1600x900x24" \
  godot --path game --rendering-driver opengl3 -- --seed=1234 --units=40 --focus=643,384 --ai --ai-level=hard --input="$STEPS" 2>&1 \
  | grep -E "^(UI|Saved|Screenshot|Input script|Match over|Achievements)" | tee "$LOG"

! grep -q '^Input script' "$LOG" || fail "a scripted step found nothing to click"
mapfile -t UI < <(grep '^UI ' "$LOG")
[ "${#UI[@]}" -eq 4 ] || fail "expected 4 UI lines, got ${#UI[@]}"
[ "$(field "${UI[0]}" screen)" = end ] && [ "$(field "${UI[0]}" result)" = victory ] \
  || fail "bringing down the Orcs' town hall did not end the match in victory: ${UI[0]}"
EARNED="$(grep '^Achievements earned: ' "$LOG" || true)"
for id in first_victory hard_victory swift_victory win_settlers; do
  [[ "$EARNED" == *"$id (new)"* ]] || fail "$id was not earned as new: $EARNED"
done
[[ "$EARNED" != *win_orcs* && "$EARNED" != *dominion* && "$EARNED" != *last_standing* ]] || fail "earned one it should not have: $EARNED"
COUNT="$(echo "$EARNED" | sed 's/^Achievements earned: //' | tr ',' '\n' | grep -c .)"
TOTAL="$(grep -c '"id":' data/achievements.json)" # every achievement in the data, one id to an entry
[ "$(field "${UI[1]}" screen)" = start ] && [ "$(field "${UI[1]}" achievements)" = "$COUNT/$TOTAL" ] \
  && [ "$(field "${UI[1]}" achievements_open)" -eq 0 ] || fail "the start screen does not count the $COUNT earned: ${UI[1]}"
[ "$(field "${UI[2]}" achievements_open)" -eq 1 ] || fail "the Achievements button did not open the list: ${UI[2]}"
[ "$(field "${UI[3]}" achievements_open)" -eq 0 ] || fail "Close did not shut the list: ${UI[3]}"
[ "$(grep -c '^Saved screenshot' "$LOG")" -eq 2 ] || fail "missing screenshots"
echo "UI achievements test passed: $COUNT achievements earned"
