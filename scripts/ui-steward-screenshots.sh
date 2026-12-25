#!/usr/bin/env bash
# Scripted-input screenshot test for the governor as a town steward: the town hall is selected and given a Growth
# governor, its panel shows a line saying what the governor is doing, and the Keep in reserve buttons are clicked
# up to 500 wood (four clicks: 50, 100, 200, 500). With only 300 goods to start, the governor then keeps its hands off
# the wood and says what it is saving for. Saves PNGs to OUT_DIR and fails if the UI state is not as expected.
# Usage: scripts/ui-steward-screenshots.sh [OUT_DIR]
set -euo pipefail
OUT="$(realpath -m "${1:-screenshots/steward}")"
mkdir -p "$OUT"
cd "$(dirname "$0")/.."
dotnet build game/Game.csproj -v q -nologo >/dev/null
[ -d game/.godot ] || godot --headless --path game --import >/dev/null 2>&1 || true

# Seed 1234, west start: town hall at 128..134 x 381..387.
STEPS="
wait 20
camera 131,384 46 55 34
wait 5
clickworld 131,g,384
wait 3
clickui governor_growth
mouse 800,200
ticks 120
wait 2
print
shot $OUT/ui-steward-report.png
clickui reserve_wood
wait 1
clickui reserve_wood
wait 1
clickui reserve_wood
wait 1
clickui reserve_wood
mouse 800,200
key plus*2
ticks 1800
wait 3
print
shot $OUT/ui-steward-reserve.png
"
LOG="$OUT/ui-steward.log"
xvfb-run -a -s "-screen 0 1600x900x24" \
  godot --path game --rendering-driver opengl3 -- --goods=300 --input="$STEPS" 2>&1 | grep -E "^(UI|Saved|Screenshot|Input script)" | tee "$LOG"

fail() { echo "UI steward test failed: $1" >&2; exit 1; }
field() { [[ "$1" =~ (^| )$2=([^ ]+) ]] && echo "${BASH_REMATCH[2]}"; }
! grep -q '^Input script' "$LOG" || fail "a scripted step found nothing to click"
mapfile -t UI < <(grep '^UI ' "$LOG")
[ "${#UI[@]}" -eq 2 ] || fail "expected 2 UI lines, got ${#UI[@]}"
[ "$(field "${UI[0]}" governor)" = growth ] || fail "the governor is not set: ${UI[0]}"
[ "$(field "${UI[0]}" governor_task)" != none ] || fail "the governor has no report: ${UI[0]}"
[ "$(field "${UI[0]}" reserve_wood)" -eq 0 ] || fail "wood is kept in reserve before any click: ${UI[0]}"
[ "$(field "${UI[1]}" reserve_wood)" -eq 500 ] || fail "four clicks did not keep 500 wood in reserve: ${UI[1]}"
[ "$(field "${UI[1]}" governor_task)" != none ] || fail "the governor has no report: ${UI[1]}"
[ "$(grep -c '^Saved screenshot' "$LOG")" -eq 2 ] || fail "missing screenshots"
echo "UI steward screenshot test OK: $OUT"
