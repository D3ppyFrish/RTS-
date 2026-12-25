#!/usr/bin/env bash
# Scripted-input screenshot test for the end of a match (see MatchFinale.cs and WarStoryView.cs). Seed 1234: you are
# the Settlers in the west, the Orcs' town hall stands in the east at 652..658 x 381..387. Forty of your units, a
# marshal and sixteen knights with them, are sent at the Orcs' hall through six of their spearmen waiting in front of
# it: a battle, then the hall falls. The finale plays (--finale=on): cinema bars, the camera swooping down to the falling hall in
# slow motion with VICTORY over it, the winners cheering as it rises over them, the war's name. Then the end of
# match panel opens on the story of the war (graph of strength, chapters, heroes and veterans, what decided it), and
# its Statistics tab shows the old tables. Then a second match where you surrender at once, and the finale is
# skipped with a key: Defeat, the camera at the Settlers' own hall.
# Saves PNGs to OUT_DIR and fails if the UI state is not as expected.
# Usage: scripts/ui-finale-screenshots.sh [OUT_DIR]
set -euo pipefail
OUT="$(realpath -m "${1:-screenshots/ui}")"
mkdir -p "$OUT"
cd "$(dirname "$0")/.."
dotnet build game/Game.csproj -v q -nologo >/dev/null
[ -d game/.godot ] || godot --headless --path game --import >/dev/null 2>&1 || true

fail() { echo "UI finale test failed: $1" >&2; exit 1; }
field() { [[ "$1" =~ (^| )$2=([^ ]+) ]] && echo "${BASH_REMATCH[2]}"; }

STEPS="
wait 10
key f1
spawn spearman 640,384 6 1
spawn marshal 612,384 1 0
spawn knight 616,388 16 0
camera 615,384 0 70 40
wait 5
dragworld 596,g,372 632,g,396
wait 2
clickworld 655,g,384 right
key plus*2
untilend 6000
untilfinale 1.7
print
shot $OUT/ui-finale-swoop.png
untilfinale 4.2
shot $OUT/ui-finale-victory.png
untilfinale 7.6
print
shot $OUT/ui-finale-cheer.png
untilfinale 99
wait 20
print
shot $OUT/ui-finale-story.png
clickui end_tab_stats
wait 3
shot $OUT/ui-finale-stats.png
"
LOG="$OUT/ui-finale.log"
xvfb-run -a -s "-screen 0 1600x900x24" \
  godot --path game --rendering-driver opengl3 -- --seed=1234 --test-mode --units=40 --focus=612,384 --finale=on --input="$STEPS" 2>&1 \
  | grep -E "^(UI|Saved|Screenshot|Input script|Match over|Finale|War story)" | tee "$LOG"

! grep -q '^Input script' "$LOG" || fail "a scripted step found nothing to click"
mapfile -t UI < <(grep '^UI ' "$LOG")
[ "${#UI[@]}" -eq 3 ] || fail "expected 3 UI lines, got ${#UI[@]}"
[ "$(field "${UI[0]}" finale)" = playing ] && [ "$(field "${UI[0]}" screen)" = match ] && [ "$(field "${UI[0]}" paused)" -eq 0 ] \
  || fail "the finale is not playing with the match running on: ${UI[0]}"
[ "$(field "${UI[0]}" finale_shot)" = HallFell ] || fail "the finale is not at the fallen town hall: ${UI[0]}"
[ "$(field "${UI[2]}" screen)" = end ] && [ "$(field "${UI[2]}" result)" = victory ] && [ "$(field "${UI[2]}" paused)" -eq 1 ] \
  && [ "$(field "${UI[2]}" finale)" = none ] || fail "the story did not open after the finale, paused: ${UI[2]}"
grep -q '^Finale played' "$LOG" || fail "the finale did not play to its end"
grep -q '^War story: "The .*War" beats=[1-9]' "$LOG" || fail "the war story has no chapters"
grep -q 'battles=[1-9]' "$LOG" || fail "the battle in front of the hall is not in the story"

STEPS="
wait 10
clickui surrender_button
wait 3
clickui surrender_yes
ticks 20
wait 20
key space
wait 5
print
shot $OUT/ui-finale-defeat.png
"
LOG2="$OUT/ui-finale-defeat.log"
xvfb-run -a -s "-screen 0 1600x900x24" \
  godot --path game --rendering-driver opengl3 -- --seed=1234 --finale=on --input="$STEPS" 2>&1 \
  | grep -E "^(UI|Saved|Screenshot|Input script|Match over|Finale|War story)" | tee "$LOG2"
! grep -q '^Input script' "$LOG2" || fail "a scripted step found nothing to click"
mapfile -t UI < <(grep '^UI ' "$LOG2")
[ "${#UI[@]}" -eq 1 ] || fail "expected 1 UI line, got ${#UI[@]}"
[ "$(field "${UI[0]}" screen)" = end ] && [ "$(field "${UI[0]}" result)" = defeat ] || fail "skipping the finale did not open the panel: ${UI[0]}"
grep -q '^Finale skipped' "$LOG2" || fail "a key did not skip the finale"
grep -q '^Finale: Surrender' "$LOG2" || fail "the finale was not at the hall of the side that gave up"
[ "$(cat "$LOG" "$LOG2" | grep -c '^Saved screenshot')" -eq 6 ] || fail "missing screenshots"
echo "UI finale test passed"
