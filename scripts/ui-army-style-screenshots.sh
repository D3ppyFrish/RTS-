#!/usr/bin/env bash
# Scripted-input screenshot test for fighting styles (ArmySystem.Styles.cs) and the army panel's layout. Seed 1234, a
# battle setup (--battle=8) at 260,416: you select your eight soldiers and press F8, and they form an army, Smart (a new
# army's settings), with the fine controls folded away. Cautious sets the Cautious plan, holding its ground and falling
# back at 50% in one click; More opens the fine controls; turning Swaps wounded off makes it a mix of your own; Manual
# turns every judgment off; Smart puts them all back. Saves PNGs to OUT_DIR and fails if the UI state is not as expected.
# Usage: scripts/ui-army-style-screenshots.sh [OUT_DIR]
set -euo pipefail
OUT="$(realpath -m "${1:-screenshots/army-styles}")"
mkdir -p "$OUT"
cd "$(dirname "$0")/.."
dotnet build game/Game.csproj -v q -nologo >/dev/null
[ -d game/.godot ] || godot --headless --path game --import >/dev/null 2>&1 || true

fail() { echo "UI army style test failed: $1" >&2; exit 1; }
field() { [[ "$1" =~ (^| )$2=([^ ]+) ]] && echo "${BASH_REMATCH[2]}"; }

# Your soldiers stand at x 254, z 409..423; the enemy's at x 266, the enemy house about 14 columns north of 260,416.
STEPS="
wait 20
camera 252,410 0 55 34
wait 5
dragworld 248,g,404 258,g,428
wait 2
key f8
ticks 2
clickui army_goal_attack
wait 2
clickworld 260,g,402
ticks 2
ticks 120
mouse 1000,300
wait 2
print
shot $OUT/ui-army-style-smart.png
clickui army_style_cautious
ticks 2
mouse 1000,300
wait 2
print
shot $OUT/ui-army-style-cautious.png
clickui army_more
ticks 2
clickui army_rotate
ticks 2
mouse 1000,300
wait 2
print
shot $OUT/ui-army-style-more.png
clickui army_style_manual
ticks 2
print
clickui army_style_smart
ticks 2
print
"
LOG="$OUT/ui-army-style.log"
xvfb-run -a -s "-screen 0 1600x900x24" \
  godot --path game --rendering-driver opengl3 -- --seed=1234 --focus=260,416 --battle=8 --input="$STEPS" 2>&1 \
  | grep -E "^(UI|Saved|Screenshot|Input script)" | tee "$LOG"

! grep -q '^Input script' "$LOG" || fail "a scripted step found nothing to click"
mapfile -t UI < <(grep '^UI ' "$LOG")
[ "${#UI[@]}" -eq 5 ] || fail "expected 5 UI lines, got ${#UI[@]}"
[ "$(field "${UI[0]}" army_style)" = smart ] || fail "a new army is not Smart: ${UI[0]}"
[ "$(field "${UI[1]}" army_style)" = cautious ] || fail "Cautious did not take: ${UI[1]}"
[ "$(field "${UI[1]}" army_plan)" = cautious ] || fail "Cautious did not give the Cautious plan: ${UI[1]}"
[ "$(field "${UI[1]}" army_stance)" = hold ] || fail "Cautious did not hold its ground: ${UI[1]}"
[ "$(field "${UI[1]}" army_fall_back)" -eq 50 ] || fail "Cautious does not fall back at 50%: ${UI[1]}"
[ "$(field "${UI[2]}" army_rotates)" -eq 0 ] || fail "Swaps wounded did not turn off under More: ${UI[2]}"
[ "$(field "${UI[2]}" army_style)" = own ] || fail "a changed style is not the player's own mix: ${UI[2]}"
[ "$(field "${UI[3]}" army_style)" = manual ] || fail "Manual did not take: ${UI[3]}"
[ "$(field "${UI[3]}" army_adapts)" -eq 0 ] && [ "$(field "${UI[3]}" army_learns)" -eq 0 ] && [ "$(field "${UI[3]}" army_siege)" -eq 0 ] \
  || fail "Manual left a judgment on: ${UI[3]}"
[ "$(field "${UI[4]}" army_style)" = smart ] && [ "$(field "${UI[4]}" army_adapts)" -eq 1 ] && [ "$(field "${UI[4]}" army_plan)" = none ] \
  || fail "Smart did not put everything back: ${UI[4]}"
echo "UI army style screenshot test OK: $OUT"
