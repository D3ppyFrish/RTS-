#!/usr/bin/env bash
# Scripted-input screenshot test for the Fey's Faerie fire. In test mode as the Fey with every tech, by day: four
# wisps stand on open grass and nobody glows. Settler spearmen are set down a few blocks off and come at them; the
# wisps' sparks that land outline the spearmen in flickering pale faerie fire. Saves PNGs to
# OUT_DIR and fails if the UI state is not as expected.
# Usage: scripts/ui-faerie-fire-screenshots.sh [OUT_DIR]
set -euo pipefail
OUT="$(realpath -m "${1:-screenshots/faerie-fire}")"
mkdir -p "$OUT"
cd "$(dirname "$0")/.."
dotnet build game/Game.csproj -v q -nologo >/dev/null
[ -d game/.godot ] || godot --headless --path game --import >/dev/null 2>&1 || true

fail() { echo "UI faerie fire test failed: $1" >&2; exit 1; }
field() { [[ "$1" =~ (^| )$2=([^ ]+) ]] && echo "${BASH_REMATCH[2]}"; }

# Open grass south-east of the west town hall (152..176 x 393..412).
STEPS="
wait 20
clickui test_tab_world
clickui test_techs_0
ticks 4
spawn wisp 160,401 4
ticks 20
camera 164,401 330 40 14
wait 3
print
shot $OUT/ui-faerie-fire-calm.png
spawn spearman 172,401 6 1
ticks 60
wait 1
print
shot $OUT/ui-faerie-fire-lit.png
"
LOG="$OUT/ui-faerie-fire.log"
xvfb-run -a -s "-screen 0 1600x900x24" \
  godot --path game --rendering-driver opengl3 -- --test-mode --factions=fey,settlers --input="$STEPS" 2>&1 \
  | grep -E "^(UI|Saved|Screenshot|Input script)" | tee "$LOG"

! grep -q '^Input script' "$LOG" || fail "a scripted step failed: $(grep '^Input script' "$LOG")"
mapfile -t UI < <(grep '^UI ' "$LOG")
[ "${#UI[@]}" -eq 2 ] || fail "expected 2 UI lines, got ${#UI[@]}"
[ "$(field "${UI[0]}" faerie_fires)" -eq 0 ] || fail "units lit before the fight: ${UI[0]}"
[ "$(field "${UI[0]}" glowing)" -eq 0 ] || fail "units glowing before the fight: ${UI[0]}"
[ "$(field "${UI[1]}" faerie_fires)" -ge 1 ] || fail "no wisp's spark lit anyone in the fight: ${UI[1]}"
[ "$(grep -c '^Saved screenshot' "$LOG")" -eq 2 ] || fail "missing screenshots"
echo "UI faerie fire screenshot test OK: $OUT"
