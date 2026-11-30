#!/usr/bin/env bash
# Scripted-input screenshot test for the Orcs' Blood rage. In test mode as the Orcs with every tech, by day: four Orc
# spearmen stand on open grass, none in a rage. Settler spearmen are set down beside them and the fight starts; once
# Orcs are cut down to half their hit points they fly into a blood rage (flushed red, the unit panel says so) and their
# blows land harder. Saves PNGs to OUT_DIR and fails if the UI state is not as expected.
# Usage: scripts/ui-blood-rage-screenshots.sh [OUT_DIR]
set -euo pipefail
OUT="$(realpath -m "${1:-screenshots/blood-rage}")"
mkdir -p "$OUT"
cd "$(dirname "$0")/.."
dotnet build game/Game.csproj -v q -nologo >/dev/null
[ -d game/.godot ] || godot --headless --path game --import >/dev/null 2>&1 || true

fail() { echo "UI blood rage test failed: $1" >&2; exit 1; }
field() { [[ "$1" =~ (^| )$2=([^ ]+) ]] && echo "${BASH_REMATCH[2]}"; }

# Open grass south-east of the west town hall (152..176 x 393..412).
STEPS="
wait 20
clickui test_tab_world
clickui test_techs_0
ticks 4
spawn spearman 164,401 4
ticks 20
camera 165,401 330 40 14
wait 3
print
shot $OUT/ui-blood-rage-calm.png
spawn spearman 167,401 6 1
ticks 140
clickworld 164,g,401
wait 2
print
shot $OUT/ui-blood-rage-fight.png
"
LOG="$OUT/ui-blood-rage.log"
xvfb-run -a -s "-screen 0 1600x900x24" \
  godot --path game --rendering-driver opengl3 -- --test-mode --factions=orcs,settlers --input="$STEPS" 2>&1 \
  | grep -E "^(UI|Saved|Screenshot|Input script)" | tee "$LOG"

! grep -q '^Input script' "$LOG" || fail "a scripted step failed: $(grep '^Input script' "$LOG")"
mapfile -t UI < <(grep '^UI ' "$LOG")
[ "${#UI[@]}" -eq 2 ] || fail "expected 2 UI lines, got ${#UI[@]}"
[ "$(field "${UI[0]}" raging)" -eq 0 ] || fail "unhurt orcs are in a rage: ${UI[0]}"
[ "$(field "${UI[0]}" raging_blows)" -eq 0 ] || fail "raging blows before the fight: ${UI[0]}"
[ "$(field "${UI[1]}" raging_blows)" -ge 1 ] || fail "no raging blow landed in the fight: ${UI[1]}"
[ "$(grep -c '^Saved screenshot' "$LOG")" -eq 2 ] || fail "missing screenshots"
echo "UI blood rage screenshot test OK: $OUT"
