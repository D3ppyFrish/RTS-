#!/usr/bin/env bash
# Scripted-input screenshot test for the Reptilians' hero, the swamp king. In test mode as the Reptilians: the swamp king
# stands on dry grass with five hurt scale guards round him, who heal there as if they stood in the water (his mire),
# then Settler spearmen come at them. Saves PNGs to OUT_DIR and fails if the UI state is not as expected.
# Usage: scripts/ui-swamp-king-screenshots.sh [OUT_DIR]
set -euo pipefail
OUT="$(realpath -m "${1:-screenshots/swamp-king}")"
mkdir -p "$OUT"
cd "$(dirname "$0")/.."
dotnet build game/Game.csproj -v q -nologo >/dev/null
[ -d game/.godot ] || godot --headless --path game --import >/dev/null 2>&1 || true

fail() { echo "UI swamp king test failed: $1" >&2; exit 1; }
field() { [[ "$1" =~ (^| )$2=([^ ]+) ]] && echo "${BASH_REMATCH[2]}"; }

# Open grass south-east of the west town hall (seed 1234: 152..176 x 393..412).
STEPS="
wait 20
clickui test_tab_world
spawn swamp_king 160,400 1
spawn scale_guard 157,398 5
ticks 10
print
camera 160,400 18 38 12
wait 5
shot $OUT/ui-swamp-king.png
camera 160,400 200 22 6
wait 5
shot $OUT/ui-swamp-king-close.png
spawn spearman 160,410 5 1
ticks 100
print
camera 160,403 18 38 13
wait 5
shot $OUT/ui-swamp-king-fight.png
"
LOG="$OUT/ui-swamp-king.log"
xvfb-run -a -s "-screen 0 1600x900x24" \
  godot --path game --rendering-driver opengl3 -- --test-mode --factions=reptilians,settlers --input="$STEPS" 2>&1 \
  | grep -E "^(UI|Saved|Screenshot|Input script)" | tee "$LOG"

! grep -q '^Input script' "$LOG" || fail "a scripted step failed: $(grep '^Input script' "$LOG")"
mapfile -t UI < <(grep '^UI ' "$LOG")
[ "${#UI[@]}" -eq 2 ] || fail "expected 2 UI lines, got ${#UI[@]}"
[ "$(field "${UI[0]}" mired)" -ge 6 ] || fail "the brood round the swamp king are not in his mire: ${UI[0]}"
[ "$(grep -c '^Saved screenshot' "$LOG")" -eq 3 ] || fail "missing screenshots"
echo "UI swamp king screenshot test OK: $OUT"
