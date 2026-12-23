#!/usr/bin/env bash
# Scripted-input screenshot test for faction powers (src/Sim/Units/PowerSystem.cs). In test mode as the Dwarves: a band
# of ironshields stands on open grass with enemy spearmen in front of them. Test mode charges the Dwarves' power, the
# power button on the top bar is pressed and the enemy clicked: everyone sees the ring of Crack the Earth for its
# warning, then the ground splits in a star under the enemy and throws them down.
# Saves PNGs to OUT_DIR and fails if the UI state is not as expected.
# Usage: scripts/ui-powers-screenshots.sh [OUT_DIR]
set -euo pipefail
OUT="$(realpath -m "${1:-screenshots/powers}")"
mkdir -p "$OUT"
cd "$(dirname "$0")/.."
dotnet build game/Game.csproj -v q -nologo >/dev/null
[ -d game/.godot ] || godot --headless --path game --import >/dev/null 2>&1 || true

fail() { echo "UI powers test failed: $1" >&2; exit 1; }
field() { [[ "$1" =~ (^| )$2=([^ ]+) ]] && echo "${BASH_REMATCH[2]}"; }

# Open grass south-east of the west town hall (152..176 x 393..412).
STEPS="
wait 20
clickui test_tab_cheats
spawn ironshield 156,401 6
spawn spearman 167,401 10 1
ticks 4
camera 163,401 330 44 22
wait 3
print
clickui test_power_0
ticks 2
print
clickui power_button
wait 1
clickworld 167,g,401
ticks 30
print
shot $OUT/ui-power-warning.png
ticks 75
print
shot $OUT/ui-power-landed.png
ticks 40
camera 165,401 300 52 20
wait 3
shot $OUT/ui-power-cracks.png
"
LOG="$OUT/ui-powers.log"
xvfb-run -a -s "-screen 0 1600x900x24" \
  godot --path game --rendering-driver opengl3 -- --test-mode --factions=dwarves,settlers --input="$STEPS" 2>&1 \
  | grep -E "^(UI|Saved|Screenshot|Input script)" | tee "$LOG"

! grep -q '^Input script' "$LOG" || fail "a scripted step failed: $(grep '^Input script' "$LOG")"
mapfile -t UI < <(grep '^UI ' "$LOG")
[ "${#UI[@]}" -eq 4 ] || fail "expected 4 UI lines, got ${#UI[@]}"
[ "$(field "${UI[0]}" power_ready)" -eq 0 ] || fail "the power was ready before it was charged: ${UI[0]}"
[ "$(field "${UI[1]}" power_charge)" -ge 1000 ] || fail "test mode did not charge the power: ${UI[1]}"
[ "$(field "${UI[1]}" power_ready)" -eq 1 ] || fail "the charged power is not ready: ${UI[1]}"
[ "$(field "${UI[2]}" powers_called)" -eq 1 ] || fail "the power button and click called nothing down: ${UI[2]}"
[ "$(field "${UI[2]}" power_landings)" -eq 0 ] || fail "the power landed with no warning: ${UI[2]}"
[ "$(field "${UI[3]}" power_landings)" -eq 1 ] || fail "the power never landed: ${UI[3]}"
[ "$(field "${UI[3]}" power_struck)" -ge 5 ] || fail "the enemy was not thrown down: ${UI[3]}"
[ "$(field "${UI[3]}" power_charge)" -lt 1000 ] || fail "the charge did not start again: ${UI[3]}"
[ "$(grep -c '^Saved screenshot' "$LOG")" -eq 3 ] || fail "missing screenshots"
echo "UI powers screenshot test OK: $OUT"
