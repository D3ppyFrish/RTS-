#!/usr/bin/env bash
# Scripted-input screenshot test for saving a match and carrying on with it later (issue #379). First a match from the
# start screen (you the Orcs, the computer the Settlers on Hard) runs a while, a few of your units are sent off and the
# game is saved with the Save button: the top bar says so and a saved game is written. Then the game starts again: the
# start screen lists the saved game, Continue plays it back to where it was saved (a progress bar shows how far), and the
# match carries on from there, paused, with the computer player back, in the same state (same tick, same state hash).
# It runs on and is saved again with F10, and that save, started with --load, comes back at its own tick and hash.
# Saves PNGs to OUT_DIR and fails if the UI state is not as expected.
# Usage: scripts/ui-save-screenshots.sh [OUT_DIR]
set -euo pipefail
OUT="$(realpath -m "${1:-screenshots/ui}")"
mkdir -p "$OUT"
cd "$(dirname "$0")/.."
dotnet build game/Game.csproj -v q -nologo >/dev/null
[ -d game/.godot ] || godot --headless --path game --import >/dev/null 2>&1 || true
SAVES="$OUT/saves"
rm -rf "$SAVES"

fail() { echo "UI save test failed: $1" >&2; exit 1; }
field() { [[ "$1" =~ (^| )$2=([^ ]+) ]] && echo "${BASH_REMATCH[2]}"; }
run() {
  xvfb-run -a -s "-screen 0 1600x900x24" \
    godot --path game --rendering-driver opengl3 -- "$@" --saves="$SAVES" --replays="$OUT/replays" --autosave=off 2>&1 \
    | grep -E "^(UI|Screenshot|Input script|Game saved|Saved game played|Carrying on|Could not|Player)" || true
}

# 1. A match from the start screen, saved after a while.
LOG1="$OUT/ui-save-1.log"
run --menu --seed=1234 --input="
wait 10
clickui start_orcs
wait 2
clickui start_button
waitmatch
ticks 900
key space
wait 2
clickui save_button
wait 3
print
shot $OUT/ui-save-saved.png
" > "$LOG1"; cut -c1-200 "$LOG1"
! grep -q '^Input script' "$LOG1" || fail "a scripted step found nothing to click"
grep -q '^Player 0 (Settlers) is a computer player' "$LOG1" || fail "the computer is not playing the Settlers"
SAVED=$(grep '^Game saved to' "$LOG1" | head -1)
[ -n "$SAVED" ] || fail "the game was not saved"
[[ "$SAVED" =~ at\ tick\ ([0-9]+),\ state\ hash\ ([0-9A-F]+) ]] || fail "no tick and hash in: $SAVED"
TICK=${BASH_REMATCH[1]}; HASH=${BASH_REMATCH[2]}
UI1=$(grep '^UI ' "$LOG1" | tail -1)
[ "$(field "$UI1" tick)" = "$TICK" ] && [ "$(field "$UI1" hash)" = "$HASH" ] || fail "the save is not of the match as it stood: ${UI1:0:200} / $SAVED"
[ "$(ls "$SAVES"/save-*.log | wc -l)" -eq 1 ] || fail "expected one saved game in $SAVES"
grep -q '^# Settlers (player 0, computer) against Orcs (player 1, you) at 0:' "$SAVES"/save-*.log || fail "the saved game's first line does not say who plays whom"

# 2. The game again: the start screen lists the save, Continue carries on with it.
LOG2="$OUT/ui-save-2.log"
run --menu --seed=99 --input="
wait 10
shot $OUT/ui-save-start-screen.png
clickui save_continue_0
wait 2
shot $OUT/ui-save-loading.png
waitmatch
wait 10
print
shot $OUT/ui-save-resumed.png
key space
ticks 200
key space
wait 2
key f10
wait 3
print
" > "$LOG2"; cut -c1-200 "$LOG2"
! grep -q '^Input script' "$LOG2" || fail "a scripted step found nothing to click (no Saved games list?)"
grep -q "^Saved game played back to tick $TICK, state hash $HASH (as saved)" "$LOG2" || fail "the saved game did not play back to the state it was saved in"
mapfile -t UI < <(grep '^UI ' "$LOG2")
[ "${#UI[@]}" -eq 2 ] || fail "expected 2 UI lines, got ${#UI[@]}"
[ "$(field "${UI[0]}" tick)" = "$TICK" ] && [ "$(field "${UI[0]}" hash)" = "$HASH" ] && [ "$(field "${UI[0]}" player)" -eq 1 ] \
  && [ "$(field "${UI[0]}" computers)" -eq 1 ] && [ "$(field "${UI[0]}" paused)" -eq 1 ] \
  || fail "the match did not carry on as saved (same tick and hash, you the Orcs, the computer back, paused): ${UI[0]:0:200}"
[ "$(field "${UI[1]}" tick)" -gt "$TICK" ] || fail "the match did not run on after carrying on: ${UI[1]:0:200}"
SAVED2=$(grep '^Game saved to' "$LOG2" | tail -1)
[[ "$SAVED2" =~ ^Game\ saved\ to\ ([^ ]+)\ at\ tick\ ([0-9]+),\ state\ hash\ ([0-9A-F]+) ]] || fail "F10 did not save the game: $SAVED2"
FILE2=${BASH_REMATCH[1]}; TICK2=${BASH_REMATCH[2]}; HASH2=${BASH_REMATCH[3]}

# 3. That second save, started from the command line, comes back as it was.
LOG3="$OUT/ui-save-3.log"
run --load="$FILE2" --input="
waitmatch
wait 5
print
" > "$LOG3"; cut -c1-200 "$LOG3"
grep -q "^Saved game played back to tick $TICK2, state hash $HASH2 (as saved)" "$LOG3" || fail "--load did not play the second save back as saved"
UI3=$(grep '^UI ' "$LOG3" | tail -1)
[ "$(field "$UI3" tick)" = "$TICK2" ] && [ "$(field "$UI3" hash)" = "$HASH2" ] || fail "--load did not carry on from the second save: ${UI3:0:200}"
echo "UI save test passed: saved at tick $TICK and carried on as saved; saved again at tick $TICK2 and loaded as saved"
