#!/usr/bin/env bash
# Scripted-input screenshot test for the Deepfolk's Corrosive spit. In test mode as the Deepfolk with every tech, by day:
# a pack of spitters stands on open grass and six Settler spearmen are set down a few blocks off (enough that some still stand once every tech, Run them down too, has cut the routing ones down). The spitters' shots land,
# and the spearmen they splash fizz green with acid; one is selected so the unit panel says how much more it takes.
# Saves PNGs to OUT_DIR and fails if the UI state is not as expected.
# Usage: scripts/ui-acid-screenshots.sh [OUT_DIR]
set -euo pipefail
OUT="$(realpath -m "${1:-screenshots/acid}")"
mkdir -p "$OUT"
cd "$(dirname "$0")/.."
dotnet build game/Game.csproj -v q -nologo >/dev/null
[ -d game/.godot ] || godot --headless --path game --import >/dev/null 2>&1 || true

fail() { echo "UI acid test failed: $1" >&2; exit 1; }
field() { [[ "$1" =~ (^| )$2=([^ ]+) ]] && echo "${BASH_REMATCH[2]}"; }

# Open grass south-east of the west town hall (152..176 x 393..412).
STEPS="
wait 20
clickui test_tab_world
clickui test_techs_0
ticks 4
print
spawn spitter 160,401 2
spawn spitter 160,404 2
spawn spearman 166,402 6 1
ticks 40
camera 164,402 330 40 11
wait 3
clickworld 166,g,402
wait 2
print
shot $OUT/ui-acid-splashed.png
"
LOG="$OUT/ui-acid.log"
xvfb-run -a -s "-screen 0 1600x900x24" \
  godot --path game --rendering-driver opengl3 -- --test-mode --factions=deepfolk,settlers --input="$STEPS" 2>&1 \
  | grep -E "^(UI|Saved|Screenshot|Input script)" | tee "$LOG"

! grep -q '^Input script' "$LOG" || fail "a scripted step failed: $(grep '^Input script' "$LOG")"
mapfile -t UI < <(grep '^UI ' "$LOG")
[ "${#UI[@]}" -eq 2 ] || fail "expected 2 UI lines, got ${#UI[@]}"
[ "$(field "${UI[0]}" corrosions)" -eq 0 ] || fail "acid before the fight: ${UI[0]}"
[ "$(field "${UI[1]}" corrosions)" -ge 1 ] || fail "no spitter's shot splashed acid: ${UI[1]}"
[ "$(field "${UI[1]}" corroded)" -ge 1 ] || fail "nobody is being eaten by acid: ${UI[1]}"
[ "$(grep -c '^Saved screenshot' "$LOG")" -eq 1 ] || fail "missing screenshots"
echo "UI acid screenshot test OK: $OUT"
