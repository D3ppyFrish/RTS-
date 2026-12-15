#!/usr/bin/env bash
# Scripted-input screenshot test for watching replays. A match from the start screen (the Settlers against the
# computer's Orcs) runs a minute and a half at 4x, then you surrender: the Defeat panel's Watch replay plays the match
# back from its start with the whole map shown and the replay bar's controls. Skip 1 min jumps ahead, 8x plays on to the
# end, where the replay stops paused on the same tick and in the same state the match ended in. Restart watches it
# again from the first tick, Leave goes back to the start screen, whose Replays list has the match, and its Watch
# button starts the replay again.
# Saves PNGs to OUT_DIR and fails if the UI state is not as expected.
# Usage: scripts/ui-replay-screenshots.sh [OUT_DIR]
set -euo pipefail
OUT="$(realpath -m "${1:-screenshots/ui}")"
mkdir -p "$OUT"
cd "$(dirname "$0")/.."
dotnet build game/Game.csproj -v q -nologo >/dev/null
[ -d game/.godot ] || godot --headless --path game --import >/dev/null 2>&1 || true
REPLAYS="$OUT/replay-files"
rm -rf "$REPLAYS"

fail() { echo "UI replay test failed: $1" >&2; exit 1; }
field() { [[ "$1" =~ (^| )$2=([^ ]+) ]] && echo "${BASH_REMATCH[2]}"; }

STEPS="
wait 10
clickui start_button
waitmatch
wait 5
clickui speed_3
ticks 900
ticks 900
clickui surrender_button
wait 3
clickui surrender_yes
ticks 20
wait 5
print
clickui end_watch
wait 2
waitmatch
wait 10
print
shot $OUT/ui-replay-start.png
clickui replay_skip
wait 60
print
shot $OUT/ui-replay-skipped.png
clickui replay_speed_4
ticks 900
ticks 900
wait 30
print
shot $OUT/ui-replay-end.png
clickui replay_restart
wait 2
waitmatch
wait 5
print
clickui replay_leave
wait 5
print
shot $OUT/ui-replay-start-screen.png
clickui replay_watch_0
wait 2
waitmatch
wait 5
print
"
LOG="$OUT/ui-replay.log"
xvfb-run -a -s "-screen 0 1600x900x24" \
  godot --path game --rendering-driver opengl3 -- --menu --seed=1234 --replays="$REPLAYS" --input="$STEPS" ${RTS_ARGS:-} 2>&1 \
  | grep -E "^(UI|Saved|Screenshot|Input script|Match over|Replay saved|Watching|Could not)" | tee "$LOG"

! grep -q '^Input script' "$LOG" || fail "a scripted step found nothing to click"
mapfile -t UI < <(grep '^UI ' "$LOG")
[ "${#UI[@]}" -eq 7 ] || fail "expected 7 UI lines, got ${#UI[@]}"
[ "$(field "${UI[0]}" screen)" = end ] && [ "$(field "${UI[0]}" replay)" = saved ] || fail "surrendering did not end the match with a replay: ${UI[0]}"
END_TICK="$(field "${UI[0]}" tick)" END_HASH="$(field "${UI[0]}" hash)"
[ "$END_TICK" -gt 1500 ] || fail "the match was too short to watch: ${UI[0]}"
grep -q '^Watching .* from player 0' "$LOG" || fail "the replay is not watched from your side"
[ "$(field "${UI[1]}" screen)" = replay ] && [ "$(field "${UI[1]}" replay_end)" = "$END_TICK" ] && [ "$(field "${UI[1]}" computers)" -eq 0 ] \
  && [ "$(field "${UI[1]}" tick)" -lt 600 ] || fail "Watch replay did not start the replay from the start: ${UI[1]}"
[ "$(field "${UI[2]}" tick)" -ge 1200 ] || fail "Skip 1 min did not jump a minute ahead: ${UI[2]}"
[ "$(field "${UI[3]}" screen)" = replay ] && [ "$(field "${UI[3]}" tick)" = "$END_TICK" ] && [ "$(field "${UI[3]}" paused)" -eq 1 ] \
  || fail "the replay did not stop, paused, on the tick the match ended ($END_TICK): ${UI[3]}"
[ "$(field "${UI[3]}" hash)" = "$END_HASH" ] || fail "the replay does not end in the state the match did ($END_HASH): ${UI[3]}"
[ "$(field "${UI[4]}" screen)" = replay ] && [ "$(field "${UI[4]}" tick)" -lt 600 ] || fail "Restart did not watch it again from the start: ${UI[4]}"
[ "$(field "${UI[5]}" screen)" = start ] || fail "Leave did not go back to the start screen: ${UI[5]}"
[ "$(field "${UI[6]}" screen)" = replay ] && [ "$(field "${UI[6]}" replay_end)" = "$END_TICK" ] \
  || fail "the start screen's Watch did not start the replay: ${UI[6]}"
[ "$(grep -c '^Saved screenshot' "$LOG")" -eq 4 ] || fail "missing screenshots"
echo "UI replay screenshot test OK: $OUT"
