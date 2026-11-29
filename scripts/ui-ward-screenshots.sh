#!/usr/bin/env bash
# Scripted-input screenshot test for the Dwarves' Runes of warding. In test mode as the Dwarves with every tech, by day:
# a runesmith stands on open grass and is selected, three ironshields stand 5 columns off, the Rune of warding button is
# pressed and the ironshields are clicked; a rune of warding glows under them. Three enemy spearmen are set down beside
# them and the fight starts: the blows landing on the warded ironshields deal less.
# Saves PNGs to OUT_DIR and fails if the UI state is not as expected.
# Usage: scripts/ui-ward-screenshots.sh [OUT_DIR]
set -euo pipefail
OUT="$(realpath -m "${1:-screenshots/ward}")"
mkdir -p "$OUT"
cd "$(dirname "$0")/.."
dotnet build game/Game.csproj -v q -nologo >/dev/null
[ -d game/.godot ] || godot --headless --path game --import >/dev/null 2>&1 || true

fail() { echo "UI ward test failed: $1" >&2; exit 1; }
field() { [[ "$1" =~ (^| )$2=([^ ]+) ]] && echo "${BASH_REMATCH[2]}"; }

# Open grass south-east of the west town hall (152..176 x 393..412).
STEPS="
wait 20
clickui test_tab_world
clickui test_techs_0
spawn runesmith 160,401 1
spawn ironshield 165,400 3
ticks 20
camera 164,401 330 40 18
wait 3
dragworld 157,g,398 162,g,404
wait 2
print
clickui ward
wait 1
clickworld 165,g,401
ticks 10
print
camera 165,401 330 38 16
wait 3
shot $OUT/ui-ward-rune.png
spawn spearman 168,400 3 1
ticks 80
print
shot $OUT/ui-ward-fight.png
"
LOG="$OUT/ui-ward.log"
xvfb-run -a -s "-screen 0 1600x900x24" \
  godot --path game --rendering-driver opengl3 -- --test-mode --factions=dwarves,settlers --input="$STEPS" 2>&1 \
  | grep -E "^(UI|Saved|Screenshot|Input script)" | tee "$LOG"

! grep -q '^Input script' "$LOG" || fail "a scripted step failed: $(grep '^Input script' "$LOG")"
mapfile -t UI < <(grep '^UI ' "$LOG")
[ "${#UI[@]}" -eq 3 ] || fail "expected 3 UI lines, got ${#UI[@]}"
[ "$(field "${UI[0]}" ward_smiths)" -ge 1 ] || fail "no runesmith selected: ${UI[0]}"
[ "$(field "${UI[0]}" runes_carved)" -eq 0 ] || fail "a rune before the button: ${UI[0]}"
[ "$(field "${UI[1]}" runes_carved)" -ge 1 ] || fail "the Rune of warding button carved nothing: ${UI[1]}"
[ "$(field "${UI[1]}" runes)" -ge 1 ] || fail "no rune glowing: ${UI[1]}"
[ "$(field "${UI[1]}" warded)" -ge 3 ] || fail "the ironshields are not warded: ${UI[1]}"
[ "$(field "${UI[2]}" warded_blows)" -ge 1 ] || fail "no blow was warded in the fight: ${UI[2]}"
[ "$(grep -c '^Saved screenshot' "$LOG")" -eq 2 ] || fail "missing screenshots"
echo "UI ward screenshot test OK: $OUT"
