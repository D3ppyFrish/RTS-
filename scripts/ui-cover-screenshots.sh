#!/usr/bin/env bash
# Scripted-input screenshot test for take cover (issue #439): in test mode a worker of yours is put down out south
# of the town and made automatic with the rest (Shift+J), and an enemy spearman comes at it. The worker drops what
# it was doing and runs to the town hall, taking cover there; the starting soldiers deal with the spearman, and once
# it has been safe a while the worker goes back to work. The work priorities menu (Ctrl+J) shows the Take cover
# button, which turns it off. Saves PNGs to OUT_DIR and fails if the UI state is not as expected.
# Usage: scripts/ui-cover-screenshots.sh [OUT_DIR]
set -euo pipefail
OUT="$(realpath -m "${1:-screenshots/cover}")"
mkdir -p "$OUT"
cd "$(dirname "$0")/.."
dotnet build game/Game.csproj -v q -nologo >/dev/null
[ -d game/.godot ] || godot --headless --path game --import >/dev/null 2>&1 || true

# Seed 1234, west start: town hall at 128..134 x 381..387. The worker goes down 17 columns south of it, the
# spearman (player 1) 9 columns past the worker: close enough for the worker to run, before the spearman is on it.
# (East of the town is a wolf den, whose pack would deal with a spearman there.) The spearman chases the worker
# into the town, where the starting soldiers deal with it.
STEPS="
wait 20
spawn worker 131,404 1
ticks 2
key shift+j
ticks 40
spawn spearman 131,413 1 1
camera 131,398 30 50 40
ticks 30
print
shot $OUT/ui-cover-running.png
ticks 200
print
shot $OUT/ui-cover-sheltering.png
ticks 1600
print
shot $OUT/ui-cover-back.png
key ctrl+j
ticks 2
clickui prio_take_cover
ticks 2
print
shot $OUT/ui-cover-menu.png
"
LOG="$OUT/ui-cover.log"
xvfb-run -a -s "-screen 0 1600x900x24" \
  godot --path game --rendering-driver opengl3 -- --test-mode --input="$STEPS" 2>&1 | grep -E "^(UI|Saved|Screenshot)" | tee "$LOG"

fail() { echo "UI cover test failed: $1" >&2; exit 1; }
field() { [[ "$1" =~ (^| )$2=([^ ]+) ]] && echo "${BASH_REMATCH[2]}"; }
mapfile -t UI < <(grep '^UI ' "$LOG")
[ "${#UI[@]}" -eq 4 ] || fail "expected 4 UI lines, got ${#UI[@]}"
[ "$(field "${UI[0]}" take_cover)" -eq 1 ] && [ "$(field "${UI[0]}" auto_all)" -eq 1 ] || fail "take cover or automatic workers are not on: ${UI[0]}"
# The worker looks for danger once a second, so it may be running by the first look or only by the second.
{ [ "$(field "${UI[0]}" covering)" -ge 1 ] || [ "$(field "${UI[1]}" covering)" -ge 1 ]; } \
  || fail "no worker took cover from the spearman: ${UI[0]} ${UI[1]}"
[ "$(field "${UI[2]}" covering)" -eq 0 ] || fail "the worker did not go back to work: ${UI[2]}"
[ "$(field "${UI[3]}" take_cover)" -eq 0 ] || fail "the Take cover button did not turn it off: ${UI[3]}"
[ "$(grep -c '^Saved screenshot' "$LOG")" -eq 4 ] || fail "missing screenshots"
echo "UI cover screenshot test OK: $OUT"
