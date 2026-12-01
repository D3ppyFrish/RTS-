#!/usr/bin/env bash
# Scripted-input screenshot test for Clan Kage's Cut roads. In test mode as Clan Kage with every tech: a road runs across
# open grass, two kunoichi are selected, the Cut road button is pressed and the road clicked; they walk onto it and work,
# and then the road round them lies torn up into stone rubble.
# Saves PNGs to OUT_DIR and fails if the UI state is not as expected.
# Usage: scripts/ui-cutroad-screenshots.sh [OUT_DIR]
set -euo pipefail
OUT="$(realpath -m "${1:-screenshots/cutroad}")"
mkdir -p "$OUT"
cd "$(dirname "$0")/.."
dotnet build game/Game.csproj -v q -nologo >/dev/null
[ -d game/.godot ] || godot --headless --path game --import >/dev/null 2>&1 || true

fail() { echo "UI cut road test failed: $1" >&2; exit 1; }
field() { [[ "$1" =~ (^| )$2=([^ ]+) ]] && echo "${BASH_REMATCH[2]}"; }

# Open grass south-east of the west town hall (152..176 x 393..412): a road two wide laid along z = 402..403.
STEPS="
wait 20
clickui test_tab_world
clickui test_techs_0
clickui test_goods_0
camera 164,401 330 40 18
wait 3
key l
clickworld 152,g,402
clickworld 176,g,402
ticks 2
key l
clickworld 152,g,403
clickworld 176,g,403
ticks 2
spawn kunoichi 158,396 2
ticks 40
wait 3
shot $OUT/ui-cutroad-before.png
dragworld 156,g,394 161,g,398
wait 2
print
clickui cut_road
wait 1
mouseworld 166,g,402
wait 2
shot $OUT/ui-cutroad-tool.png
clickworld 166,g,402
ticks 60
print
camera 164,401 330 38 14
wait 3
shot $OUT/ui-cutroad-working.png
ticks 160
wait 2
print
camera 164,401 330 38 14
wait 3
shot $OUT/ui-cutroad-cut.png
"
LOG="$OUT/ui-cutroad.log"
xvfb-run -a -s "-screen 0 1600x900x24" \
  godot --path game --rendering-driver opengl3 -- --test-mode --factions=kage,settlers --input="$STEPS" 2>&1 \
  | grep -E "^(UI|Saved|Screenshot|Input script)" | tee "$LOG"

! grep -q '^Input script' "$LOG" || fail "a scripted step failed: $(grep '^Input script' "$LOG")"
mapfile -t UI < <(grep '^UI ' "$LOG")
[ "${#UI[@]}" -eq 3 ] || fail "expected 3 UI lines, got ${#UI[@]}"
[ "$(field "${UI[0]}" cutters)" -ge 1 ] || fail "no cutter selected: ${UI[0]}"
[ "$(field "${UI[0]}" road_cuts)" -eq 0 ] || fail "a cut before the button: ${UI[0]}"
[ "$(field "${UI[1]}" cutting)" -ge 1 ] || [ "$(field "${UI[1]}" road_cuts)" -ge 1 ] || fail "the Cut road button sent nobody: ${UI[1]}"
[ "$(field "${UI[2]}" road_cuts)" -ge 1 ] || fail "the road was not cut: ${UI[2]}"
[ "$(field "${UI[2]}" roads_cut)" -ge 5 ] || fail "too little road torn up: ${UI[2]}"
[ "$(grep -c '^Saved screenshot' "$LOG")" -eq 4 ] || fail "missing screenshots"
echo "UI cut road screenshot test OK: $OUT"
