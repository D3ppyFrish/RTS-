#!/usr/bin/env bash
# Scripted-input screenshot test for the Elves' hero, the wildwood queen. In test mode as the Elves: the queen stands on open
# grass with elf archers and glade wardens round her, and the wood answers her: trees spring up round her while she stands
# still. Then Settler spearmen come at them through the young wood. Saves PNGs to OUT_DIR and fails if the UI state is not
# as expected.
# Usage: scripts/ui-wildwood-queen-screenshots.sh [OUT_DIR]
set -euo pipefail
OUT="$(realpath -m "${1:-screenshots/wildwood-queen}")"
mkdir -p "$OUT"
cd "$(dirname "$0")/.."
dotnet build game/Game.csproj -v q -nologo >/dev/null
[ -d game/.godot ] || godot --headless --path game --import >/dev/null 2>&1 || true

fail() { echo "UI wildwood queen test failed: $1" >&2; exit 1; }
field() { [[ "$1" =~ (^| )$2=([^ ]+) ]] && echo "${BASH_REMATCH[2]}"; }

# Open grass south-east of the west town hall (seed 1234: 152..176 x 393..412).
STEPS="
wait 20
clickui test_tab_world
spawn wildwood_queen 164,402 1
spawn elf_archer 158,399 4
spawn glade_warden 170,399 3
key f1
key f5
camera 164,402 20 18 6
wait 5
shot $OUT/ui-wildwood-queen-close.png
ticks 900
print
camera 164,402 18 38 14
wait 5
shot $OUT/ui-wildwood-queen-grove.png
spawn spearman 164,416 6 1
ticks 150
print
camera 164,406 18 44 16
wait 5
shot $OUT/ui-wildwood-queen-fight.png
"
LOG="$OUT/ui-wildwood-queen.log"
xvfb-run -a -s "-screen 0 1600x900x24" \
  godot --path game --rendering-driver opengl3 -- --test-mode --factions=elves,settlers --input="$STEPS" 2>&1 \
  | grep -E "^(UI|Saved|Screenshot|Input script)" | tee "$LOG"

! grep -q '^Input script' "$LOG" || fail "a scripted step failed: $(grep '^Input script' "$LOG")"
mapfile -t UI < <(grep '^UI ' "$LOG")
[ "${#UI[@]}" -eq 2 ] || fail "expected 2 UI lines, got ${#UI[@]}"
[ "$(field "${UI[0]}" greening)" -ge 1 ] || fail "the queen is not standing in her greening: ${UI[0]}"
[ "$(field "${UI[0]}" trees_greened)" -ge 6 ] || fail "too few trees sprang up round the queen: ${UI[0]}"
[ "$(grep -c '^Saved screenshot' "$LOG")" -eq 3 ] || fail "missing screenshots"
echo "UI wildwood queen screenshot test OK: $OUT"
