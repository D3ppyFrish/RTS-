#!/usr/bin/env bash
# Scripted-input screenshot test for veteran ranks. In test mode as the Orcs, by day: four Orc spearmen stand on open
# grass as recruits. They are given valour so they stand at each rank (recruit, Veteran, Elite, Champion): gold chevrons
# show over the ranked ones and the unit panel names the rank. Then Settler spearmen are set down beside them and the
# fight starts; blows earn more valour. Saves PNGs to OUT_DIR and fails if the UI state is not as expected.
# Usage: scripts/ui-veteran-screenshots.sh [OUT_DIR]
set -euo pipefail
OUT="$(realpath -m "${1:-screenshots/veteran}")"
mkdir -p "$OUT"
cd "$(dirname "$0")/.."
dotnet build game/Game.csproj -v q -nologo >/dev/null
[ -d game/.godot ] || godot --headless --path game --import >/dev/null 2>&1 || true

fail() { echo "UI veteran test failed: $1" >&2; exit 1; }
field() { [[ "$1" =~ (^| )$2=([^ ]+) ]] && echo "${BASH_REMATCH[2]}"; }

# Open grass south-east of the west town hall (152..176 x 393..412).
STEPS="
wait 20
spawn spearman 164,401 4
ticks 20
camera 165,401 330 40 12
wait 3
print
shot $OUT/ui-veteran-recruits.png
valor 0,130,330,720
ticks 40
clickworld 164,g,401
wait 2
print
shot $OUT/ui-veteran-ranks.png
spawn spearman 168,401 3 1
ticks 90
wait 2
print
shot $OUT/ui-veteran-fight.png
"
LOG="$OUT/ui-veteran.log"
xvfb-run -a -s "-screen 0 1600x900x24" \
  godot --path game --rendering-driver opengl3 -- --test-mode --factions=orcs,settlers --input="$STEPS" 2>&1 \
  | grep -E "^(UI|Saved|Screenshot|Input script)" | tee "$LOG"

! grep -q '^Input script' "$LOG" || fail "a scripted step failed: $(grep '^Input script' "$LOG")"
mapfile -t UI < <(grep '^UI ' "$LOG")
[ "${#UI[@]}" -eq 3 ] || fail "expected 3 UI lines, got ${#UI[@]}"
[ "$(field "${UI[0]}" veterans)" -eq 0 ] || fail "ranked soldiers before any valour: ${UI[0]}"
[ "$(field "${UI[1]}" veterans)" -eq 3 ] || fail "expected 3 ranked spearmen: ${UI[1]}"
[ "$(field "${UI[1]}" champions)" -eq 1 ] || fail "expected 1 champion: ${UI[1]}"
[ "$(field "${UI[1]}" promotions)" -eq 3 ] || fail "expected 3 promotions: ${UI[1]}"
[ "$(grep -c '^Saved screenshot' "$LOG")" -eq 3 ] || fail "missing screenshots"
echo "UI veteran screenshot test OK: $OUT"
