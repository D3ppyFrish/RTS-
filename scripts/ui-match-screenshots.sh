#!/usr/bin/env bash
# Scripted-input screenshot test for the match flow (issue #16). First the start screen: the Orcs are
# picked, with the computer playing the Settlers, and the match starts at the Orcs' town hall in the east.
# You surrender: the Defeat panel shows and the match's replay is saved, and the match runner plays the
# replay back to the same end (same winner, same final state hash). Look around and Results hide and show
# the panel again, and New match goes back to the start screen. Then, started from the command line, 40
# units next to the Orcs' town hall bring it down: Victory (no replay, since --units is a test setup).
# Then the start screen in a small window (1280 by 720, issue #302): every faction's description wraps inside its card
# and the cards fit the window's width; the rest of the screen scrolls.
# Then a mirror match: the Orcs picked for both sides on the start screen (Against: Orcs), the match starts
# with the computer playing the Orcs too, and its replay keeps both factions and plays back the same.
# Last, a free-for-all (issue #342): three computer rivals added on the start screen, each with its own faction and
# level, one more added and taken out again, and the match starts with a computer player for each of them.
# Matches from the start screen start automated (issue #325: your workers automatic, a Growth governor in your
# town hall), and the replay plays those orders back; a command-line match does not.
# Saves PNGs to OUT_DIR and fails if the UI state is not as expected.
# Usage: scripts/ui-match-screenshots.sh [OUT_DIR]
set -euo pipefail
OUT="$(realpath -m "${1:-screenshots/ui}")"
mkdir -p "$OUT"
cd "$(dirname "$0")/.."
dotnet build game/Game.csproj -v q -nologo >/dev/null
dotnet build tools/MatchRunner -c Release -v q -nologo >/dev/null
[ -d game/.godot ] || godot --headless --path game --import >/dev/null 2>&1 || true
REPLAYS="$OUT/replays"
rm -rf "$REPLAYS"

fail() { echo "UI match test failed: $1" >&2; exit 1; }
field() { [[ "$1" =~ (^| )$2=([^ ]+) ]] && echo "${BASH_REMATCH[2]}"; }

# Seed 1234: the west start (player 0, the Settlers) at 131,384 and the east start (player 1, the Orcs)
# at 655,384, whose town hall covers 652..658 x 381..387.
STEPS="
wait 10
print
shot $OUT/ui-start.png
clickui start_orcs
wait 2
print
clickui start_button
waitmatch
wait 10
print
shot $OUT/ui-match-start.png
clickui surrender_button
wait 3
shot $OUT/ui-surrender.png
clickui surrender_yes
ticks 20
wait 5
print
shot $OUT/ui-defeat.png
clickui end_look
wait 3
print
clickui surrender_button
wait 3
print
clickui end_new
wait 5
print
"
LOG="$OUT/ui-match.log"
xvfb-run -a -s "-screen 0 1600x900x24" \
  godot --path game --rendering-driver opengl3 -- --menu --seed=1234 --replays="$REPLAYS" --input="$STEPS" 2>&1 \
  | grep -E "^(UI|Saved|Screenshot|Input script|Match over|Replay saved|Player)" | tee "$LOG"

! grep -q '^Input script' "$LOG" || fail "a scripted step found nothing to click"
mapfile -t UI < <(grep '^UI ' "$LOG")
[ "${#UI[@]}" -eq 7 ] || fail "expected 7 UI lines, got ${#UI[@]}"
[ "$(field "${UI[0]}" screen)" = start ] && [ "$(field "${UI[0]}" player)" -eq 0 ] && [ "$(field "${UI[0]}" seed)" = 1234 ] \
  && [ "$(field "${UI[0]}" computer)" -eq 1 ] || fail "the start screen is not as set up: ${UI[0]}"
[ "$(field "${UI[0]}" cards_fit)" -eq 1 ] || fail "a faction's description runs off its card: ${UI[0]}"
[ "$(field "${UI[0]}" automation)" -eq 1 ] || fail "starting automated is not on by default (issue #325): ${UI[0]}"
[ "$(field "${UI[1]}" player)" -eq 1 ] || fail "picking the Orcs did not pick player 1: ${UI[1]}"
grep -q '^Player 0 (Settlers) is a computer player' "$LOG" || fail "the computer is not playing the Settlers"
[ "$(field "${UI[2]}" screen)" = match ] && [ "$(field "${UI[2]}" player)" -eq 1 ] && [ "$(field "${UI[2]}" result)" = none ] \
  && [ "$(field "${UI[2]}" terrain_tool)" -eq 0 ] && [ "$(field "${UI[2]}" units)" -eq 24 ] \
  || fail "the match did not start as the Orcs (without the terrain tool): ${UI[2]}"
[ "$(field "${UI[2]}" auto_all)" -eq 1 ] || fail "the match did not start with your workers automatic (issue #325): ${UI[2]}"
[ "$(field "${UI[3]}" screen)" = end ] && [ "$(field "${UI[3]}" result)" = defeat ] && [ "$(field "${UI[3]}" replay)" = saved ] \
  && [ "$(field "${UI[3]}" paused)" -eq 1 ] || fail "surrendering did not end the match in defeat with a replay: ${UI[3]}"
[ "$(field "${UI[4]}" screen)" = match ] && [ "$(field "${UI[4]}" result)" = defeat ] || fail "Look around did not close the panel: ${UI[4]}"
[ "$(field "${UI[5]}" screen)" = end ] || fail "Results did not open the panel again: ${UI[5]}"
[ "$(field "${UI[6]}" screen)" = start ] && [ "$(field "${UI[6]}" player)" -eq 1 ] && [ "$(field "${UI[6]}" computer)" -eq 1 ] \
  || fail "New match did not go back to the start screen as it was: ${UI[6]}"

# The replay plays back to the same end: the same winner and the same state on the last tick.
REPLAY="$(sed -n 's/^Replay saved to //p' "$LOG")"
[ -f "$REPLAY" ] || fail "no replay file: '$REPLAY'"
END_LINE="$(grep '^Match over' "$LOG")"
[[ "$END_LINE" =~ player\ 0\ won\;\ tick\ ([0-9]+),\ state\ hash\ ([0-9A-F]+) ]] || fail "unexpected end: $END_LINE"
TICK="${BASH_REMATCH[1]}" HASH="${BASH_REMATCH[2]}"
RUN_LOG="$OUT/ui-match-replay.log"
dotnet run --no-build -c Release --project tools/MatchRunner -- --log="$REPLAY" --runs=2 --hash-every=20 | tee "$RUN_LOG" \
  || fail "the replay did not play back the same twice"
grep -q "^Run 1: $TICK ticks .*final hash $HASH\$" "$RUN_LOG" || fail "the replay does not end as the match did (tick $TICK, hash $HASH)"
grep -q '^Result: player 0 won' "$RUN_LOG" || fail "the replay does not end with the Settlers winning"

# Victory, from the command line: 40 of your units just west of the Orcs' town hall, selected with a box
# and sent at it with a right click, at 4x speed.
STEPS="
wait 10
camera 649,384 0 60 36
wait 5
print
dragworld 638,g,379 648,g,389
wait 2
print
clickworld 655,g,384 right
key plus*2
ticks 1200
wait 5
print
shot $OUT/ui-victory.png
"
LOG="$OUT/ui-match-victory.log"
xvfb-run -a -s "-screen 0 1600x900x24" \
  godot --path game --rendering-driver opengl3 -- --seed=1234 --units=40 --focus=643,384 --replays="$REPLAYS" --input="$STEPS" 2>&1 \
  | grep -E "^(UI|Saved|Screenshot|Input script|Match over|Replay saved)" | tee "$LOG"

! grep -q '^Input script' "$LOG" || fail "a scripted step found nothing to click"
mapfile -t UI < <(grep '^UI ' "$LOG")
[ "${#UI[@]}" -eq 3 ] || fail "expected 3 UI lines, got ${#UI[@]}"
[ "$(field "${UI[0]}" screen)" = match ] && [ "$(field "${UI[0]}" player)" -eq 0 ] && [ "$(field "${UI[0]}" terrain_tool)" -eq 1 ] \
  || fail "the command-line match did not start (with the terrain tool): ${UI[0]}"
[ "$(field "${UI[0]}" auto_all)" -eq 0 ] || fail "a command-line match started automated without --automation: ${UI[0]}"
[ "$(field "${UI[1]}" own)" -eq 40 ] || fail "the 40 units are not selected: ${UI[1]}"
[ "$(field "${UI[2]}" screen)" = end ] && [ "$(field "${UI[2]}" result)" = victory ] && [ "$(field "${UI[2]}" replay)" = none ] \
  || fail "bringing down the Orcs' town hall did not end the match in victory: ${UI[2]}"
grep -q '^Match over at .*Victory, player 0 won' "$LOG" || fail "no victory line"
[ "$(ls "$REPLAYS" | wc -l)" -eq 1 ] || fail "a test setup's match was saved as a replay"
[ "$(cat "$OUT"/ui-match.log "$LOG" | grep -c '^Saved screenshot')" -eq 5 ] || fail "missing screenshots"

# The start screen in a small window: the faction cards still fit.
STEPS="
wait 10
print
shot $OUT/ui-start-small.png
"
LOG="$OUT/ui-match-small.log"
xvfb-run -a -s "-screen 0 1280x720x24" \
  godot --path game --rendering-driver opengl3 --resolution 1280x720 -- --menu --seed=1234 --input="$STEPS" 2>&1 \
  | grep -E "^(UI|Saved|Screenshot|Input script)" | tee "$LOG"
mapfile -t UI < <(grep '^UI ' "$LOG")
[ "${#UI[@]}" -eq 1 ] || fail "expected 1 UI line in the small window, got ${#UI[@]}"
[ "$(field "${UI[0]}" screen)" = start ] && [ "$(field "${UI[0]}" cards_fit)" -eq 1 ] \
  || fail "in a 1280 by 720 window a faction card runs off the window or its description off the card: ${UI[0]}"
grep -q '^Saved screenshot' "$LOG" || fail "missing the small-window start screen screenshot"

# A mirror match: the Orcs against the Orcs. You surrender at once, and the replay keeps the factions.
STEPS="
wait 10
clickui start_orcs
wait 2
select start_rival1_faction Orcs
wait 2
print
shot $OUT/ui-start-mirror.png
clickui start_button
waitmatch
wait 10
print
shot $OUT/ui-mirror-match.png
clickui surrender_button
wait 3
clickui surrender_yes
ticks 20
wait 5
print
"
rm -rf "$REPLAYS"
LOG="$OUT/ui-match-mirror.log"
xvfb-run -a -s "-screen 0 1600x900x24" \
  godot --path game --rendering-driver opengl3 -- --menu --seed=1234 --replays="$REPLAYS" --input="$STEPS" 2>&1 \
  | grep -E "^(UI|Saved|Screenshot|Input script|Match over|Replay saved|Player)" | tee "$LOG"

! grep -q '^Input script' "$LOG" || fail "a scripted step found nothing to click (mirror match)"
mapfile -t UI < <(grep '^UI ' "$LOG")
[ "${#UI[@]}" -eq 3 ] || fail "expected 3 UI lines in the mirror match, got ${#UI[@]}"
[ "$(field "${UI[0]}" screen)" = start ] && [ "$(field "${UI[0]}" player)" -eq 1 ] && [ "$(field "${UI[0]}" faction)" = orcs ] \
  && [ "$(field "${UI[0]}" rival)" = orcs ] || fail "the start screen does not have the Orcs on both sides: ${UI[0]}"
grep -q '^Player 0 (Orcs) is a computer player' "$LOG" || fail "the computer is not playing the Orcs in the mirror match"
[ "$(field "${UI[1]}" screen)" = match ] && [ "$(field "${UI[1]}" player)" -eq 1 ] || fail "the mirror match did not start: ${UI[1]}"
[ "$(field "${UI[2]}" result)" = defeat ] && [ "$(field "${UI[2]}" replay)" = saved ] || fail "the mirror match's replay was not saved: ${UI[2]}"
REPLAY="$(sed -n 's/^Replay saved to //p' "$LOG")"
[ -f "$REPLAY" ] && grep -q '^faction 0 orcs$' "$REPLAY" || fail "the mirror match's replay does not keep the Orcs for player 0"
dotnet run --no-build -c Release --project tools/MatchRunner -- --log="$REPLAY" --runs=2 --hash-every=20 > "$OUT/ui-mirror-replay.log" \
  || fail "the mirror match's replay did not play back the same twice"
grep -q '^Result: player 0 won' "$OUT/ui-mirror-replay.log" || fail "the mirror match's replay does not end with the computer's Orcs winning"
[ "$(grep -c '^Saved screenshot' "$LOG")" -eq 2 ] || fail "missing mirror match screenshots"

# A free-for-all: you (the Settlers, in the west) against three computer rivals, each picked its own faction and level.
# A fourth rival is added and taken out again. The match starts with a computer player for each rival.
STEPS="
wait 10
clickui start_add_rival
wait 2
clickui start_add_rival
wait 2
clickui start_add_rival
wait 2
clickui start_rival4_remove
wait 2
select start_rival1_level Hard
select start_rival2_faction Elves
select start_rival2_level Easy
select start_rival3_faction Fey
wait 2
print
shot $OUT/ui-start-rivals.png
showui start_button
wait 2
clickui start_button
waitmatch
wait 10
print
"
LOG="$OUT/ui-match-ffa.log"
xvfb-run -a -s "-screen 0 1600x900x24" \
  godot --path game --rendering-driver opengl3 -- --menu --seed=1234 --replays="$REPLAYS" --input="$STEPS" 2>&1 \
  | grep -E "^(UI|Saved|Screenshot|Input script|Player)" | tee "$LOG"

! grep -q '^Input script' "$LOG" || fail "a scripted step found nothing to click (free-for-all)"
mapfile -t UI < <(grep '^UI ' "$LOG")
[ "${#UI[@]}" -eq 2 ] || fail "expected 2 UI lines in the free-for-all, got ${#UI[@]}"
[ "$(field "${UI[0]}" screen)" = start ] && [ "$(field "${UI[0]}" rivals)" -eq 3 ] \
  && [ "$(field "${UI[0]}" sides)" = settlers:you,orcs:hard,elves:easy,fey:normal ] \
  || fail "the start screen does not have the three rivals as picked: ${UI[0]}"
grep -q '^Player 1 (Orcs) is a computer player (Hard)' "$LOG" && grep -q '^Player 2 (Elves) is a computer player (Easy)' "$LOG" \
  && grep -q '^Player 3 (Fey) is a computer player (Normal)' "$LOG" || fail "the free-for-all did not start a computer player for each rival"
[ "$(grep -c '^Player [0-9]* (.*) is a computer player' "$LOG")" -eq 3 ] || fail "the free-for-all has other than 3 computer players"
[ "$(field "${UI[1]}" screen)" = match ] && [ "$(field "${UI[1]}" player)" -eq 0 ] || fail "the free-for-all did not start: ${UI[1]}"
[ "$(grep -c '^Saved screenshot' "$LOG")" -eq 1 ] || fail "missing the free-for-all start screen screenshot"
echo "UI match screenshot test OK: $OUT"
