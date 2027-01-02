#!/usr/bin/env bash
# Scripted-input screenshot test for sacking a town (torches, see "Sacking a town" in docs/rules.md), in test mode (a
# clear, dry day). A street of a rival's timber houses and a barracks is put down on open grass with none of their
# soldiers near; a band of your spearmen is box-selected and right-clicks the westmost house. Their first blows put a
# torch to it, the fire leaps along the street, and the houses burn down with the soldiers long gone from them. Saves
# PNGs to OUT_DIR and fails if the UI state is not as expected.
# Usage: scripts/ui-sack-screenshots.sh [OUT_DIR]
set -euo pipefail
OUT="$(realpath -m "${1:-screenshots/sack}")"
mkdir -p "$OUT"
cd "$(dirname "$0")/.."
dotnet build game/Game.csproj -v q -nologo >/dev/null
[ -d game/.godot ] || godot --headless --path game --import >/dev/null 2>&1 || true

fail() { echo "UI sack test failed: $1" >&2; exit 1; }
field() { [[ "$1" =~ (^| )$2=([^ ]+) ]] && echo "${BASH_REMATCH[2]}"; }

# Seed 1234, west start: open grass south-east of the town hall (152..176 x 393..412). Player 1's houses a column apart
# along 396 and a barracks behind them; your spearmen at 150,402, west of the street.
STEPS="
wait 20
building house 156,396 1
building house 161,396 1
building house 166,396 1
building house 171,396 1
building house 158,402 1
building barracks 164,402 1
spawn spearman 150,402 6
ticks 5
camera 164,400 20 50 30
wait 3
dragworld 147,g,399 154,g,405
wait 2
clickworld 157,g,397 right
wait 2
ticks 160
camera 164,400 22 45 30
wait 5
key f1
wait 3
print
shot $OUT/ui-sack-torched.png
ticks 500
wait 5
print
shot $OUT/ui-sack-ablaze.png
ticks 1600
wait 5
print
shot $OUT/ui-sack-burnt.png
"
LOG="$OUT/ui-sack.log"
xvfb-run -a -s "-screen 0 1600x900x24" \
  godot --path game --rendering-driver opengl3 -- --test-mode --input="$STEPS" 2>&1 \
  | grep -E "^(UI|Saved|Screenshot|Input script)" | tee "$LOG"

! grep -q '^Input script' "$LOG" || fail "a scripted step found nothing to click"
mapfile -t UI < <(grep '^UI ' "$LOG")
[ "${#UI[@]}" -eq 3 ] || fail "expected 3 UI lines, got ${#UI[@]}"
[ "$(field "${UI[0]}" torches_lit)" -ge 1 ] || fail "no torch was put to the house: ${UI[0]}"
[ "$(field "${UI[0]}" ablaze)" -ge 1 ] || fail "nothing is burning: ${UI[0]}"
[ "$(field "${UI[0]}" blaze_flames)" -ge 3 ] || fail "no flames on the house set alight: ${UI[0]}"
[ "$(field "${UI[1]}" fires_spread)" -ge 1 ] || fail "the fire did not leap along the street: ${UI[1]}"
[ "$(field "${UI[2]}" ablaze)" -eq 0 ] || fail "the fires have not burned out: ${UI[2]}"
[ "$(field "${UI[2]}" blaze_flames)" -eq 0 ] || fail "flames are left where nothing burns: ${UI[2]}"
[ "$(grep -c '^Saved screenshot' "$LOG")" -eq 3 ] || fail "missing screenshots"
echo "UI sack screenshot test OK: $OUT"
