#!/usr/bin/env bash
# Scripted-input screenshot test for the lost bands: the camp of a band waiting out in the forest north-east of the
# west start (two tents, a fire and its sign floating over it), then the starting units are drag-selected and sent
# there with a right click on the camp. They walk to the fire and talk the band round, and it joins them as workers,
# with an alert. Saves PNGs to OUT_DIR and fails if the UI state is not as expected.
# Usage: scripts/ui-bands-screenshots.sh [OUT_DIR]
set -euo pipefail
OUT="$(realpath -m "${1:-screenshots/bands}")"
mkdir -p "$OUT"
cd "$(dirname "$0")/.."
dotnet build game/Game.csproj -v q -nologo >/dev/null
[ -d game/.godot ] || godot --headless --path game --import >/dev/null 2>&1 || true

# Seed 1234, west start: town hall at 128..134 x 381..387, starting units in rows just south of it. The nearest camp
# is the miners' at 312,373 (standing at level 83), about 180 blocks east.
STEPS="
wait 20
print
camera 312,373 30 40 14
wait 10
shot $OUT/ui-band-camp.png
camera 131,389 45 55 22
wait 5
down 520,260
mouse 800,450
mouse 1080,640
up 1080,640
wait 2
print
camera 312,373 30 35 14
wait 5
clickworld 312,g,373 right
ticks 2
print
ticks 450
wait 5
print
shot $OUT/ui-band-talking.png
ticks 150
wait 5
print
shot $OUT/ui-band-joined.png
"
LOG="$OUT/ui-bands.log"
xvfb-run -a -s "-screen 0 1600x900x24" \
  godot --path game --rendering-driver opengl3 -- --houses=1 --input="$STEPS" 2>&1 | grep -E "^(UI|Saved|Screenshot)" | tee "$LOG"

fail() { echo "UI bands test failed: $1" >&2; exit 1; }
field() { [[ "$1" =~ (^| )$2=([^ ]+) ]] && echo "${BASH_REMATCH[2]}"; }
mapfile -t UI < <(grep '^UI ' "$LOG")
[ "${#UI[@]}" -eq 5 ] || fail "expected 5 UI lines, got ${#UI[@]}"
[ "$(field "${UI[0]}" bands)" -ge 2 ] || fail "the map should have camps: ${UI[0]}"
[ "$(field "${UI[0]}" folk_sat)" -ge 6 ] || fail "the people of the camps should sit round their fires: ${UI[0]}"
[ "$(field "${UI[1]}" selected_workers)" -ge 3 ] && [ "$(field "${UI[1]}" bands_joined)" -eq 0 ] || fail "the workers are not selected: ${UI[1]}"
[ "$(field "${UI[2]}" band_talking)" -ge 3 ] || fail "the right click on the camp should send them to it: ${UI[2]}"
[ "$(field "${UI[3]}" band_near)" -ge 0 ] && [ "$(field "${UI[3]}" bands_joined)" -eq 0 ] || fail "the units should be at the camp: ${UI[3]}"
[ "$(field "${UI[4]}" bands_joined)" -eq 1 ] && [ "$(field "${UI[4]}" band_talking)" -eq 0 ] || fail "the band should have joined: ${UI[4]}"
[[ "$(field "${UI[4]}" alert_kinds)" == *BandJoined* ]] || fail "the band joining should come up as an alert: ${UI[4]}"
[ "$(field "${UI[4]}" camp_folk)" -lt "$(field "${UI[0]}" camp_folk)" ] || fail "nobody should be left at the camp of the band that joined: ${UI[4]}"
[ "$(grep -c '^Saved screenshot' "$LOG")" -eq 3 ] || fail "missing screenshots"
echo "UI bands screenshot test OK: $OUT"
