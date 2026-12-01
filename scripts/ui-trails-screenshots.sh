#!/usr/bin/env bash
# Scripted-input screenshot test for the Deepfolk's Pheromone trails. In test mode as the Deepfolk with every tech, by
# day: a lone skitterling is sent east across open grass (it walks as ever: its own scent does not hurry it). Then three
# more are set down where it started and sent the same way: walking its trail, they follow the hive's scent (the unit
# panel says so) and come on faster. Saves PNGs to OUT_DIR and fails if the UI state is not as expected.
# Usage: scripts/ui-trails-screenshots.sh [OUT_DIR]
set -euo pipefail
OUT="$(realpath -m "${1:-screenshots/trails}")"
mkdir -p "$OUT"
cd "$(dirname "$0")/.."
dotnet build game/Game.csproj -v q -nologo >/dev/null
[ -d game/.godot ] || godot --headless --path game --import >/dev/null 2>&1 || true

fail() { echo "UI trails test failed: $1" >&2; exit 1; }
field() { [[ "$1" =~ (^| )$2=([^ ]+) ]] && echo "${BASH_REMATCH[2]}"; }

# Open grass south-east of the west town hall (152..176 x 393..412): the scouts walk z = 400 from x = 153 to 176.
STEPS="
wait 20
clickui test_tab_world
clickui test_techs_0
ticks 4
spawn skitterling 153,400 1
ticks 10
camera 164,402 0 50 18
wait 3
clickworld 153,g,400
wait 1
clickworld 176,g,400 right
ticks 20
wait 2
print
shot $OUT/ui-trails-scout.png
spawn skitterling 153,400 3
ticks 10
dragworld 151,g,398 155,g,402
wait 1
clickworld 176,g,400 right
ticks 16
wait 2
print
shot $OUT/ui-trails-following.png
"
LOG="$OUT/ui-trails.log"
xvfb-run -a -s "-screen 0 1600x900x24" \
  godot --path game --rendering-driver opengl3 -- --test-mode --factions=deepfolk,settlers --input="$STEPS" 2>&1 \
  | grep -E "^(UI|Saved|Screenshot|Input script)" | tee "$LOG"

! grep -q '^Input script' "$LOG" || fail "a scripted step failed: $(grep '^Input script' "$LOG")"
mapfile -t UI < <(grep '^UI ' "$LOG")
[ "${#UI[@]}" -eq 2 ] || fail "expected 2 UI lines, got ${#UI[@]}"
[ "$(field "${UI[0]}" selected)" -eq 1 ] || fail "the scout is not selected: ${UI[0]}"
[ "$(field "${UI[0]}" trailing)" -eq 0 ] || fail "the lone scout follows a trail: ${UI[0]}"
[ "$(field "${UI[0]}" trails_laid)" -ge 1 ] || fail "the scout laid no trail: ${UI[0]}"
[ "$(field "${UI[1]}" selected)" -ge 1 ] || fail "the followers are not selected: ${UI[1]}"
[ "$(field "${UI[1]}" trailing)" -ge 1 ] || fail "no follower follows the scout's trail: ${UI[1]}"
[ "$(grep -c '^Saved screenshot' "$LOG")" -eq 2 ] || fail "missing screenshots"
echo "UI trails screenshot test OK: $OUT"
