#!/usr/bin/env bash
# Scripted-input screenshot test for the rockmaws (MonsterSystem.Burrows.cs, BurrowRenderer.cs).
# Seed 1234 in test mode: the test panel puts a maw pit on the grass east of the west start (a pit placed in test mode
# sends its first raid within seconds). Two rockmaws dig in by the pit and tunnel at the west town under the ground
# (burrowers_under >= 1), leaving a trail of churned earth (churn >= 1); then they burst up by the town's storage
# (bursts >= 1), throwing those round them off their feet.
# Saves PNGs to OUT_DIR and fails if the UI state is not as expected.
# Usage: scripts/ui-rockmaw-screenshots.sh [OUT_DIR]
set -euo pipefail
OUT="$(realpath -m "${1:-screenshots/ui}")"
mkdir -p "$OUT"
cd "$(dirname "$0")/.."
dotnet build game/Game.csproj -v q -nologo >/dev/null
[ -d game/.godot ] || godot --headless --path game --import >/dev/null 2>&1 || true

fail() { echo "UI rockmaw test failed: $1" >&2; exit 1; }
field() { [[ "$1" =~ (^| )$2=([^ ]+) ]] && echo "${BASH_REMATCH[2]}"; }
LOG="$OUT/ui-rockmaw.log"
xvfb-run -a -s "-screen 0 1600x900x24" \
  godot --path game --rendering-driver opengl3 -- --test-mode --input="
wait 20
camera 166,404 30 55 40
wait 5
clickui test_cat_lair
clickui test_place
select test_item Rockmaw
clickworld 165,g,404
key escape
key f1
ticks 300
print
lookburrow 210 50 34
wait 10
shot $OUT/ui-rockmaw-trail.png
untilburst 1 3600
ticks 6
print
lookburrow 210 45 30
wait 10
shot $OUT/ui-rockmaw-burst.png
" 2>&1 | grep -E "^(UI|Saved|Screenshot|Input script)" > "$LOG"
grep -oE "^(Saved.*|Input script.*)|(burrows|burrowers_under|digging_in|churn|bursts|driven_up|rumbles|burrow_loads)=[^ ]+" "$LOG" | tr "\n" " "; echo
! grep -q '^Input script' "$LOG" || fail "a scripted step found nothing to click"
mapfile -t UI < <(grep '^UI ' "$LOG")
[ "${#UI[@]}" -eq 2 ] || fail "expected 2 UI lines, got ${#UI[@]}"
[ "$(field "${UI[0]}" burrowers_under)" -ge 1 ] && [ "$(field "${UI[0]}" churn)" -ge 1 ] || fail "no rockmaw is tunnelling under the ground: ${UI[0]}"
[ "$(field "${UI[1]}" bursts)" -ge 1 ] || fail "no rockmaw burst up out of the ground: ${UI[1]}"
for f in trail burst; do [ -f "$OUT/ui-rockmaw-$f.png" ] || fail "missing ui-rockmaw-$f.png"; done
echo "UI rockmaw screenshot test OK: $OUT"
