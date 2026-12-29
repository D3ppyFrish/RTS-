#!/usr/bin/env bash
# Scripted-input screenshot test for the highlights reel (core: src/Sim/Highlights.cs, game: HighlightReel.cs,
# Main.Highlights.cs). Seed 1234 in test mode, recorded: your spearmen and a wolf pack clash at 260,416, then a stone giant is
# fought nearby and struck dead, and you surrender. The Defeat panel's Watch highlights must play the match's best
# moments from its replay: a title card while it skips ahead, then each clip with the camera on the moment, its
# caption and the battle music held up; Space goes on to the next, and at the end the reel offers to watch again,
# the full replay or the start screen. Saves PNGs to OUT_DIR and fails if the UI state is not as expected.
# Usage: scripts/ui-highlights-screenshots.sh [OUT_DIR]
set -euo pipefail
OUT="$(realpath -m "${1:-screenshots/highlights}")"
mkdir -p "$OUT"
cd "$(dirname "$0")/.."
dotnet build game/Game.csproj -v q -nologo >/dev/null
[ -d game/.godot ] || godot --headless --path game --import >/dev/null 2>&1 || true
REPLAYS="$OUT/replay-files"
rm -rf "$REPLAYS"

fail() { echo "UI highlights test failed: $1" >&2; exit 1; }
field() { [[ "$1" =~ (^| )$2=([^ ]+) ]] && echo "${BASH_REMATCH[2]}"; }

STEPS="
wait 20
ticks 400
spawn spearman 254,416 12 0
spawn wolf 266,416 14 7
ticks 500
spawn stone_giant 300,440 1 7
spawn spearman 292,440 10 0
ticks 300
killboss
ticks 200
clickui surrender_button
wait 3
clickui surrender_yes
ticks 20
wait 10
print
shot $OUT/ui-highlights-end-panel.png
clickui end_highlights
untilreel card 0
print
shot $OUT/ui-highlights-card.png
untilreel clip 0
ticks 80
print
shot $OUT/ui-highlights-clip-1.png
key space
untilreel clip 1
ticks 60
print
shot $OUT/ui-highlights-clip-2.png
untilreel done
wait 10
print
shot $OUT/ui-highlights-end.png
clickui reel_leave
wait 5
print
"
LOG="$OUT/ui-highlights.log"
xvfb-run -a -s "-screen 0 1600x900x24" \
  godot --path game --rendering-driver opengl3 -- --test-mode --seed=1234 --focus=260,416 --replays="$REPLAYS" --input="$STEPS" ${RTS_ARGS:-} 2>&1 \
  | grep -E "^(UI|Saved|Screenshot|Input script|Match over|Replay saved|Highlights|Watching|Could not)" | tee "$LOG"

! grep -q '^Input script' "$LOG" || fail "a scripted step found nothing to click or timed out"
mapfile -t UI < <(grep '^UI ' "$LOG")
[ "${#UI[@]}" -eq 6 ] || fail "expected 6 UI lines, got ${#UI[@]}"
[ "$(field "${UI[0]}" screen)" = end ] && [ "$(field "${UI[0]}" replay)" = saved ] || fail "surrendering did not end the match with a replay: ${UI[0]}"
[ "$(field "${UI[0]}" highlights_ready)" != none ] || fail "no highlights were made ready: ${UI[0]}"
grep -q '^Highlights picked: [2-9]' "$LOG" || fail "fewer than two highlights were picked"
grep -q '^Highlights picked: .*BossSlain' "$LOG" || fail "the boss slain is not among the highlights"
[ "$(field "${UI[1]}" reel)" = card ] && [ "$(field "${UI[1]}" reel_index)" = 0 ] || fail "the reel did not start on its first card: ${UI[1]}"
[ "$(field "${UI[2]}" reel)" = clip ] && [ "$(field "${UI[2]}" reel_shown)" = 1 ] || fail "the first clip is not showing: ${UI[2]}"
[ "$(field "${UI[2]}" music_floor)" != 0.0 ] || fail "the battle music is not held up in a clip: ${UI[2]}"
[ "$(field "${UI[3]}" reel)" = clip ] && [ "$(field "${UI[3]}" reel_index)" = 1 ] && [ "$(field "${UI[3]}" reel_skipped)" -ge 1 ] \
  || fail "Space did not go on to the second clip: ${UI[3]}"
[ "$(field "${UI[4]}" reel)" = done ] && [ "$(field "${UI[4]}" paused)" = 1 ] && [ "$(field "${UI[4]}" music_floor)" = 0.0 ] \
  || fail "the reel did not end paused with the music let go: ${UI[4]}"
[ "$(field "${UI[5]}" screen)" = start ] || fail "Start screen did not go back to the start screen: ${UI[5]}"
echo "UI highlights test passed: screenshots in $OUT"
