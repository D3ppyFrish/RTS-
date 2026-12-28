#!/usr/bin/env bash
# Scripted-input screenshot test for the bridge trolls' healing and the fire that stops it (CombatSystem.Searing.cs, the
# look in CombatRenderer.Trolls.cs). In test mode as the Settlers, at night: eight Settler spearmen on open grass are
# selected, two of the rival's trolls in sight a way off (the Firebrands button shows only with a troll near), and light
# firebrands (a wood each): flames in their hands. Three more trolls are set down beside them and they fight; the trolls they strike are seared (embers and smoke, their
# wounds no longer closing) while the others' wounds close (green motes drawn in to them). Last, at the troll bridge, a
# few workers walk over its toll ground and pay, a gold piece flying to the trolls for each.
# Saves PNGs to OUT_DIR and fails if the UI state is not as expected.
# Usage: scripts/ui-troll-screenshots.sh [OUT_DIR]
set -euo pipefail
OUT="$(realpath -m "${1:-screenshots/trolls}")"
mkdir -p "$OUT"
cd "$(dirname "$0")/.."
dotnet build game/Game.csproj -v q -nologo >/dev/null
[ -d game/.godot ] || godot --headless --path game --import >/dev/null 2>&1 || true

fail() { echo "UI troll test failed: $1" >&2; exit 1; }
field() { [[ "$1" =~ (^| )$2=([^ ]+) ]] && echo "${BASH_REMATCH[2]}"; }

# Open grass south-east of the west town hall (152..176 x 393..412); the troll bridge's market at 393,76.
STEPS="
wait 20
goods 500
spawn spearman 170,400 8
spawn troll 148,402 2 1
ticks 4
camera 168,402 330 40 12
wait 3
down 640,300
mouse 900,500
up 1100,640
wait 2
clickui firebrands
mouse 1000,820
ticks 30
print
camera 168,402 330 35 8
wait 3
shot $OUT/ui-troll-firebrands.png
spawn troll 165,402 3 1
ticks 100
print
camera 166,402 330 40 14
wait 3
shot $OUT/ui-troll-seared.png
spawn worker 377,79 4
ticks 2
camera 386,79 20 40 16
wait 3
down 300,200
up 1300,800
wait 2
clickworld 409,g,79 right
ticks 60
print
wait 1
shot $OUT/ui-troll-toll.png
"
LOG="$OUT/ui-troll.log"
xvfb-run -a -s "-screen 0 1600x900x24" \
  godot --path game --rendering-driver opengl3 -- --test-mode --factions=settlers,orcs --time-of-day=23 --input="$STEPS" 2>&1 \
  | grep -E "^(UI|Saved|Screenshot|Input script)" | tee "$LOG"

! grep -q '^Input script' "$LOG" || fail "a scripted step failed: $(grep '^Input script' "$LOG")"
mapfile -t UI < <(grep '^UI ' "$LOG")
[ "${#UI[@]}" -eq 3 ] || fail "expected 3 UI lines, got ${#UI[@]}"
[ "$(field "${UI[0]}" firebrands_lit)" -ge 4 ] || fail "the spearmen lit no firebrands: ${UI[0]}"
[ "$(field "${UI[0]}" brands_drawn)" -ge 1 ] || fail "no firebrand drawn: ${UI[0]}"
[ "$(field "${UI[1]}" searings)" -ge 1 ] || fail "no troll was seared: ${UI[1]}"
[ "$(grep -c '^Saved screenshot' "$LOG")" -eq 3 ] || fail "missing screenshots"
echo "UI troll screenshot test OK: $OUT"
