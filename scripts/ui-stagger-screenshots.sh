#!/usr/bin/env bash
# Scripted-input screenshot test for the Dwarves' Staggering blows. In test mode as the Dwarves with every tech, by day:
# four ironshields stand on open grass and nobody is staggered. Settler spearmen are set down beside them and the fight
# starts; the ironshields' hammer blows that land stagger the spearmen (they reel where they stand, neither walking nor
# striking). Saves PNGs to OUT_DIR and fails if the UI state is not as expected.
# Usage: scripts/ui-stagger-screenshots.sh [OUT_DIR]
set -euo pipefail
OUT="$(realpath -m "${1:-screenshots/stagger}")"
mkdir -p "$OUT"
cd "$(dirname "$0")/.."
dotnet build game/Game.csproj -v q -nologo >/dev/null
[ -d game/.godot ] || godot --headless --path game --import >/dev/null 2>&1 || true

fail() { echo "UI stagger test failed: $1" >&2; exit 1; }
field() { [[ "$1" =~ (^| )$2=([^ ]+) ]] && echo "${BASH_REMATCH[2]}"; }

# Open grass south-east of the west town hall (152..176 x 393..412).
STEPS="
wait 20
clickui test_tab_world
clickui test_techs_0
ticks 4
spawn ironshield 164,401 4
ticks 20
camera 165,401 330 40 14
wait 3
print
shot $OUT/ui-stagger-calm.png
spawn spearman 167,401 6 1
ticks 60
print
shot $OUT/ui-stagger-fight.png
"
LOG="$OUT/ui-stagger.log"
xvfb-run -a -s "-screen 0 1600x900x24" \
  godot --path game --rendering-driver opengl3 -- --test-mode --factions=dwarves,settlers --input="$STEPS" 2>&1 \
  | grep -E "^(UI|Saved|Screenshot|Input script)" | tee "$LOG"

! grep -q '^Input script' "$LOG" || fail "a scripted step failed: $(grep '^Input script' "$LOG")"
mapfile -t UI < <(grep '^UI ' "$LOG")
[ "${#UI[@]}" -eq 2 ] || fail "expected 2 UI lines, got ${#UI[@]}"
[ "$(field "${UI[0]}" staggers)" -eq 0 ] || fail "staggers before the fight: ${UI[0]}"
[ "$(field "${UI[0]}" staggered)" -eq 0 ] || fail "units staggered before the fight: ${UI[0]}"
[ "$(field "${UI[1]}" staggers)" -ge 1 ] || fail "no hammer blow staggered anyone in the fight: ${UI[1]}"
[ "$(field "${UI[1]}" reeled)" -ge 1 ] || fail "nobody was drawn thrown off balance: ${UI[1]}"
[ "$(grep -c '^Saved screenshot' "$LOG")" -eq 2 ] || fail "missing screenshots"
echo "UI stagger screenshot test OK: $OUT"
