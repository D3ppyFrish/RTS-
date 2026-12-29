#!/usr/bin/env bash
# Scripted-input screenshot test for the Elves' Grasping roots. In test mode as the Elves with every tech, by day: four
# druids stand on open grass and nobody is rooted. Settler spearmen are set down a few blocks off and come at them; the
# druids' thorny bolts that land root the spearmen to the spot (roots wound up their legs, hauling to tear free; how it
# looks is checked by ui-snare-screenshots.sh). Saves PNGs to OUT_DIR and fails if the UI state is not as expected.
# Usage: scripts/ui-roots-screenshots.sh [OUT_DIR]
set -euo pipefail
OUT="$(realpath -m "${1:-screenshots/roots}")"
mkdir -p "$OUT"
cd "$(dirname "$0")/.."
dotnet build game/Game.csproj -v q -nologo >/dev/null
[ -d game/.godot ] || godot --headless --path game --import >/dev/null 2>&1 || true

fail() { echo "UI roots test failed: $1" >&2; exit 1; }
field() { [[ "$1" =~ (^| )$2=([^ ]+) ]] && echo "${BASH_REMATCH[2]}"; }

# Open grass south-east of the west town hall (152..176 x 393..412).
STEPS="
wait 20
clickui test_tab_world
clickui test_techs_0
ticks 4
spawn druid 160,401 4
ticks 20
camera 164,401 330 40 14
wait 3
print
shot $OUT/ui-roots-calm.png
spawn spearman 172,401 6 1
ticks 30
wait 2
print
shot $OUT/ui-roots-held.png
"
LOG="$OUT/ui-roots.log"
xvfb-run -a -s "-screen 0 1600x900x24" \
  godot --path game --rendering-driver opengl3 -- --test-mode --factions=elves,settlers --input="$STEPS" 2>&1 \
  | grep -E "^(UI|Saved|Screenshot|Input script)" | tee "$LOG"

! grep -q '^Input script' "$LOG" || fail "a scripted step failed: $(grep '^Input script' "$LOG")"
mapfile -t UI < <(grep '^UI ' "$LOG")
[ "${#UI[@]}" -eq 2 ] || fail "expected 2 UI lines, got ${#UI[@]}"
[ "$(field "${UI[0]}" entanglements)" -eq 0 ] || fail "units rooted before the fight: ${UI[0]}"
[ "$(field "${UI[0]}" entangled)" -eq 0 ] || fail "units held before the fight: ${UI[0]}"
[ "$(field "${UI[1]}" entanglements)" -ge 1 ] || fail "no druid's bolt rooted anyone in the fight: ${UI[1]}"
[ "$(grep -c '^Saved screenshot' "$LOG")" -eq 2 ] || fail "missing screenshots"
echo "UI roots screenshot test OK: $OUT"
