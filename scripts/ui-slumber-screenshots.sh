#!/usr/bin/env bash
# Scripted-input screenshot test for the Fey's Enchanted sleep. In test mode as the Fey with every tech: an enchanter
# stands on open grass and is selected, three enemy spearmen are set down 9 columns off, the Enchanted sleep button is
# pressed and the spearmen are clicked; they fall asleep where they stand, lying on their sides, and do not come on.
# Saves PNGs to OUT_DIR and fails if the UI state is not as expected.
# Usage: scripts/ui-slumber-screenshots.sh [OUT_DIR]
set -euo pipefail
OUT="$(realpath -m "${1:-screenshots/slumber}")"
mkdir -p "$OUT"
cd "$(dirname "$0")/.."
dotnet build game/Game.csproj -v q -nologo >/dev/null
[ -d game/.godot ] || godot --headless --path game --import >/dev/null 2>&1 || true

fail() { echo "UI slumber test failed: $1" >&2; exit 1; }
field() { [[ "$1" =~ (^| )$2=([^ ]+) ]] && echo "${BASH_REMATCH[2]}"; }

# Open grass south-east of the west town hall (152..176 x 393..412).
STEPS="
wait 20
clickui test_tab_world
clickui test_techs_0
spawn enchanter 160,401 1
ticks 20
camera 164,401 330 40 18
wait 3
dragworld 157,g,398 163,g,404
wait 2
print
spawn spearman 169,400 3 1
ticks 2
clickui slumber
wait 1
clickworld 169,g,401
ticks 10
print
camera 166,401 330 38 14
wait 3
shot $OUT/ui-slumber-cast.png
ticks 60
print
shot $OUT/ui-slumber-asleep.png
"
LOG="$OUT/ui-slumber.log"
xvfb-run -a -s "-screen 0 1600x900x24" \
  godot --path game --rendering-driver opengl3 -- --test-mode --factions=fey,settlers --input="$STEPS" 2>&1 \
  | grep -E "^(UI|Saved|Screenshot|Input script)" | tee "$LOG"

! grep -q '^Input script' "$LOG" || fail "a scripted step failed: $(grep '^Input script' "$LOG")"
mapfile -t UI < <(grep '^UI ' "$LOG")
[ "${#UI[@]}" -eq 3 ] || fail "expected 3 UI lines, got ${#UI[@]}"
[ "$(field "${UI[0]}" sleep_casters)" -ge 1 ] || fail "no enchanter selected: ${UI[0]}"
[ "$(field "${UI[0]}" sleeps)" -eq 0 ] || fail "a sleep before the button: ${UI[0]}"
[ "$(field "${UI[1]}" sleeps)" -ge 1 ] || fail "the Enchanted sleep button cast nothing: ${UI[1]}"
[ "$(field "${UI[1]}" slept)" -ge 2 ] || fail "the spearmen did not fall asleep: ${UI[1]}"
[ "$(field "${UI[1]}" asleep)" -ge 2 ] || fail "nobody asleep: ${UI[1]}"
[ "$(field "${UI[2]}" asleep)" -ge 2 ] || fail "the spearmen woke too soon: ${UI[2]}"
[ "$(field "${UI[2]}" units_lying_asleep)" -ge 2 ] || fail "the sleepers are not drawn lying down on their bones: ${UI[2]}"
[ "$(grep -c '^Saved screenshot' "$LOG")" -eq 2 ] || fail "missing screenshots"
echo "UI slumber screenshot test OK: $OUT"
