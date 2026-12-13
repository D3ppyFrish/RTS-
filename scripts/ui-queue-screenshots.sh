#!/usr/bin/env bash
# Scripted-input screenshot test for queued orders (issue #378): your army (--battle) is box-selected and given a
# route with Shift+right clicks: two moves, then an attack-move (Ctrl+Shift). The waypoints show as rings joined by
# dots; the army walks the route in turn, and a plain right click clears what is left of it.
# Saves PNGs to OUT_DIR and fails if the UI state is not as expected.
# Usage: scripts/ui-queue-screenshots.sh [OUT_DIR]
set -euo pipefail
OUT="$(realpath -m "${1:-screenshots/queue}")"
mkdir -p "$OUT"
cd "$(dirname "$0")/.."
dotnet build game/Game.csproj -v q -nologo >/dev/null
[ -d game/.godot ] || godot --headless --path game --import >/dev/null 2>&1 || true

# Seed 1234, west of the map centre: open ground. With --battle=16 your army stands in two ranks at x 253..254,
# z 409..423, the enemy's at x 266..267.
STEPS="
wait 20
camera 260,416 0 55 22
wait 5
dragworld 248,g,406 257,g,427
wait 2
print
clickworld 257,g,429 right shift
wait 2
clickworld 250,g,429 right shift
wait 2
clickworld 250,g,412 right ctrl shift
ticks 4
print
shot $OUT/ui-queue-route.png
ticks 260
print
shot $OUT/ui-queue-walked.png
clickworld 254,g,412 right
ticks 4
print
"
LOG="$OUT/ui-queue.log"
xvfb-run -a -s "-screen 0 1600x900x24" \
  godot --path game --rendering-driver opengl3 -- --focus=260,416 --battle=16 --input="$STEPS" 2>&1 | grep -E "^(UI|Saved|Screenshot)" | tee "$LOG"

fail() { echo "UI queue test failed: $1" >&2; exit 1; }
field() { [[ "$1" =~ (^| )$2=([^ ]+) ]] && echo "${BASH_REMATCH[2]}"; }
mapfile -t UI < <(grep '^UI ' "$LOG")
[ "${#UI[@]}" -eq 4 ] || fail "expected 4 UI lines, got ${#UI[@]}"
own="$(field "${UI[0]}" own)"
[ "$own" -ge 12 ] || fail "the army is not selected: ${UI[0]}"
[ "$(field "${UI[0]}" queued)" -eq 0 ] || fail "orders queued before any were given: ${UI[0]}"
# The first Shift+right click starts at once; the other two wait in every soldier's queue.
[ "$(field "${UI[1]}" queued)" -ge 12 ] || fail "the route is not queued: ${UI[1]}"
# A while later they have walked on through it, so fewer (or none) still have orders waiting.
[ "$(field "${UI[2]}" queued)" -lt "$(field "${UI[1]}" queued)" ] || [ "$(field "${UI[2]}" queued)" -eq 0 ] \
  || fail "the army did not walk on through its route: ${UI[2]}"
# A plain right click clears the queues.
[ "$(field "${UI[3]}" queued)" -eq 0 ] || fail "a plain order did not clear the queues: ${UI[3]}"
[ "$(grep -c '^Saved screenshot' "$LOG")" -eq 2 ] || fail "missing screenshots"
echo "UI queue screenshot test OK: $OUT"
