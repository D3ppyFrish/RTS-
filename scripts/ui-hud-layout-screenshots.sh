#!/usr/bin/env bash
# Scripted-input screenshot test that the HUD fits the window in a busy match: seven sides (--players=7, so six
# rivals with a truce and a trade button each, beside the six city-state towns under the top bar), a battle setup
# (--battle=8) at 260,416 with the build menu open. You select your eight soldiers (a mage and a sapper among them, so
# the panel has spells and digging too), press F8 to form an army, pick the Cautious plan and open its rules, and
# step the first rule's "do" in the rules' own panel. At 1280x720, 1366x768 and 1600x900 it checks that none of the
# buttons under the top bar runs off the screen or under the panels on the left (they wrap instead), every top bar
# button is on screen, the selection panel stays under the top bar, the plan's rules have their own panel that
# overlaps neither the selection panel nor the minimap, and the alerts stay clear of the row under the top bar.
# Saves PNGs to OUT_DIR and fails if the UI state is not as expected.
# Usage: scripts/ui-hud-layout-screenshots.sh [OUT_DIR]
set -euo pipefail
OUT="$(realpath -m "${1:-screenshots/hud-layout}")"
mkdir -p "$OUT"
cd "$(dirname "$0")/.."
dotnet build game/Game.csproj -v q -nologo >/dev/null
[ -d game/.godot ] || godot --headless --path game --import >/dev/null 2>&1 || true

fail() { echo "UI HUD layout test failed: $1" >&2; exit 1; }
field() { [[ "$1" =~ (^| )$2=([^ ]+) ]] && echo "${BASH_REMATCH[2]}"; }

for SIZE in 1280x720 1366x768 1600x900; do
  # Your soldiers stand at x 254, z 409..423; the enemy's at x 266.
  STEPS="
wait 20
camera 252,410 0 55 34
wait 5
dragworld 248,g,404 258,g,428
wait 2
key f8
ticks 2
wait 2
clickui army_more
ticks 2
clickui army_plan_cautious
ticks 2
wait 2
mouseworld 300,g,416
ticks 2
wait 2
clickui army_plan_edit
wait 2
clickui army_rule_0_do
mouseworld 300,g,416
ticks 2
wait 3
print
shot $OUT/ui-hud-$SIZE.png
"
  LOG="$OUT/ui-hud-$SIZE.log"
  xvfb-run -a -s "-screen 0 ${SIZE}x24" \
    godot --path game --rendering-driver opengl3 --resolution "$SIZE" -- --seed=1234 --focus=260,416 --battle=8 --players=7 --input="$STEPS" 2>&1 \
    | grep -E "^(UI|Saved|Screenshot|Input script)" | tee "$LOG" | cut -c1-200

  ! grep -q '^Input script' "$LOG" || fail "$SIZE: a scripted step found nothing to click"
  mapfile -t UI < <(grep '^UI ' "$LOG")
  [ "${#UI[@]}" -eq 1 ] || fail "$SIZE: expected 1 UI line, got ${#UI[@]}"
  L="${UI[0]}"
  [ "$(field "$L" army_size)" -eq 8 ] && [ "$(field "$L" army_plan)" = custom ] || fail "$SIZE: no army of eight with its plan edited: $L"
  [ "$(field "$L" under_bar_buttons)" -ge 18 ] || fail "$SIZE: expected the six towns and six rivals' buttons under the top bar: $L"
  [ "$(field "$L" under_bar_hidden)" -eq 0 ] || fail "$SIZE: buttons under the top bar run off the screen or under a panel: $L"
  [ "$(field "$L" top_bar_fits)" -eq 1 ] || fail "$SIZE: a top bar button is off the screen: $L"
  [ "$(field "$L" selection_over_bar)" -eq 0 ] || fail "$SIZE: the selection panel reaches up over the top bar: $L"
  [ "$(field "$L" plan_panel)" -eq 1 ] && [ "$(field "$L" plan_panel_over)" -eq 0 ] || fail "$SIZE: the plan's rules panel is missing or overlaps: $L"
  [ "$(field "$L" alerts_over_bar)" -eq 0 ] || fail "$SIZE: the alerts cover the buttons under the top bar: $L"
  grep -q '^Saved screenshot' "$LOG" || fail "$SIZE: missing screenshot"
done
echo "UI HUD layout screenshot test OK: $OUT"
