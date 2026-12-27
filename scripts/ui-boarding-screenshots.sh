#!/usr/bin/env bash
# Scripted-input screenshot test for boarding actions, in test mode: a ship of yours with four spearmen aboard and an
# enemy ship with two spearmen of its crew lie on the deep river; your ship is selected and right-clicked on theirs, so
# it closes, throws its grapples, holds the enemy fast and sends the spearmen over to fight on its deck until it is
# yours. Saves PNGs to OUT_DIR and fails if the UI state is not as expected.
# Usage: scripts/ui-boarding-screenshots.sh [OUT_DIR]
set -euo pipefail
OUT="$(realpath -m "${1:-screenshots/boarding}")"
mkdir -p "$OUT"
cd "$(dirname "$0")/.."
dotnet build game/Game.csproj -v q -nologo >/dev/null
[ -d game/.godot ] || godot --headless --path game --import >/dev/null 2>&1 || true

fail() { echo "UI boarding test failed: $1" >&2; exit 1; }
field() { [[ "$1" =~ (^| )$2=([^ ]+) ]] && echo "${BASH_REMATCH[2]}"; }

# Seed 1234, as in ui-ship-screenshots.sh: at z = 270 the deep river is open water from x = 403 to 421, the west bank
# by x = 400 and land on the far bank at z = 266..269 (x = 420..428). Your ship lies by the west bank, theirs by the far
# bank; each crew walks aboard from its own bank. The goblins' wolf den on the west bank is erased first.
STEPS="
wait 20
camera 412,272 24 50 30
wait 5
print
clickui test_tab_place
clickui test_cat_erase
spin test_size 8
clickui test_place
clickworld 399,g,268
key escape
spawn spearman 397,274 4
spawn spearman 424,267 2 1
spawn ship 404,271
spawn ship 418,270 1 1
ticks 10
board 0
board 1
ticks 240
print
clickunit
wait 2
print
clickworld 418,g,270 right
ticks 60
camera 418,272 100 35 18
wait 3
print
shot $OUT/ui-boarding-grapples.png
untilcross 1
ticks 4
camera 418,271 110 38 8
wait 3
shot $OUT/ui-boarding-leap.png
ticks 20
camera 418,272 80 40 14
wait 3
print
shot $OUT/ui-boarding-deck.png
ticks 400
camera 417,272 100 55 24
wait 3
print
shot $OUT/ui-boarding-taken.png
"
LOG="$OUT/ui-boarding.log"
xvfb-run -a -s "-screen 0 1600x900x24" \
  godot --path game --rendering-driver opengl3 -- --test-mode --input="$STEPS" 2>&1 \
  | grep -E "^(UI|Saved|Screenshot|Input script)" | tee "$LOG"

! grep -q '^Input script' "$LOG" || fail "a scripted step failed: $(grep '^Input script' "$LOG")"
mapfile -t UI < <(grep '^UI ' "$LOG")
[ "${#UI[@]}" -eq 6 ] || fail "expected 6 UI lines, got ${#UI[@]}"
[ "$(field "${UI[1]}" ships)" -eq 1 ] && [ "$(field "${UI[1]}" aboard)" -eq 4 ] || fail "your spearmen are not aboard your ship: ${UI[1]}"
[ "$(field "${UI[2]}" selected)" -eq 1 ] && [ "$(field "${UI[2]}" unit)" = ship ] || fail "your ship is not selected: ${UI[2]}"
[ "$(field "${UI[3]}" grappling)" -eq 1 ] || fail "your ship is not grappling: ${UI[3]}"
[ "$(field "${UI[4]}" boarders_crossed)" -ge 1 ] || fail "nobody crossed onto the enemy deck: ${UI[4]}"
[ "$(field "${UI[5]}" boats_taken)" -eq 1 ] && [ "$(field "${UI[5]}" ships)" -eq 2 ] || fail "the enemy ship was not taken: ${UI[5]}"
[ "$(grep -c '^Saved screenshot' "$LOG")" -eq 4 ] || fail "missing screenshots"
echo "UI boarding screenshot test OK: $OUT"
