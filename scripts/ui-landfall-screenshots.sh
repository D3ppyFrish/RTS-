#!/usr/bin/env bash
# Scripted-input screenshot test for the Landfall start (issue #392): a match started with --landfall begins with every
# side's people aboard ships out at sea off its coast and its town hall a camp still to be built. The first shot is of the
# ships sailing in; the second of them putting everyone ashore on the beach; the third of the workers building the camp
# at the start while the soldiers walk up to it; the last of the town hall up. Saves PNGs to OUT_DIR and fails if the UI
# state is not as expected.
# Usage: scripts/ui-landfall-screenshots.sh [OUT_DIR]
set -euo pipefail
OUT="$(realpath -m "${1:-screenshots/landfall}")"
mkdir -p "$OUT"
cd "$(dirname "$0")/.."
dotnet build game/Game.csproj -v q -nologo >/dev/null
[ -d game/.godot ] || godot --headless --path game --import >/dev/null 2>&1 || true

# Seed 1234's west start is at 131,384; its ships come in from about 42,384 to the beach at 83,384.
STEPS="
wait 20
camera 62,384 40 60 30
ticks 10
print
shot $OUT/ui-landfall-ships.png
ticks 150
camera 88,384 30 60 30
wait 5
print
shot $OUT/ui-landfall-ashore.png
ticks 400
camera 128,386 34 50 30
wait 5
print
shot $OUT/ui-landfall-camp.png
key plus*2
ticks 900
wait 5
print
shot $OUT/ui-landfall-hall.png
"
LOG="$OUT/ui-landfall.log"
xvfb-run -a -s "-screen 0 1600x900x24" \
  godot --path game --rendering-driver opengl3 -- --landfall --input="$STEPS" 2>&1 | grep -E "^(UI|Saved|Screenshot)" | tee "$LOG"

fail() { echo "UI landfall test failed: $1" >&2; exit 1; }
field() { [[ "$1" =~ (^| )$2=([^ ]+) ]] && echo "${BASH_REMATCH[2]}"; }
mapfile -t UI < <(grep '^UI ' "$LOG")
[ "${#UI[@]}" -eq 4 ] || fail "expected 4 UI lines, got ${#UI[@]}"
[ "$(field "${UI[0]}" landfall)" -eq 1 ] || fail "the match should have the Landfall start: ${UI[0]}"
[ "$(field "${UI[0]}" aboard)" -ge 1 ] || fail "your people should start aboard the ships: ${UI[0]}"
[ "$(field "${UI[0]}" hall_up)" -eq 0 ] || fail "the town hall should not be up yet: ${UI[0]}"
[ "$(field "${UI[1]}" aboard)" -eq 0 ] || fail "everyone should be ashore: ${UI[1]}"
[ "$(field "${UI[2]}" camp_work)" -gt 0 ] || fail "the workers should be building the camp: ${UI[2]}"
[ "$(field "${UI[3]}" hall_up)" -eq 1 ] || fail "the town hall should be up: ${UI[3]}"
[ "$(grep -c '^Saved screenshot' "$LOG")" -eq 4 ] || fail "missing screenshots"
echo "UI landfall screenshot test OK: $OUT"
