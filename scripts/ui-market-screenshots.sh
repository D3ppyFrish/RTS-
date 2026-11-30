#!/usr/bin/env bash
# Scripted-input screenshot test for markets, in test mode. A market of yours is put down on open grass south-east of
# the town hall and you get 1000 of every good; with the market selected, its trade panel shows each good's price.
# Selling wood twice and buying food three times moves gold and goods and the two prices; after a minute and a
# half the prices have settled back. Saves PNGs to OUT_DIR and fails if the UI state is not as expected.
# Usage: scripts/ui-market-screenshots.sh [OUT_DIR]
set -euo pipefail
OUT="$(realpath -m "${1:-screenshots/market}")"
mkdir -p "$OUT"
cd "$(dirname "$0")/.."
dotnet build game/Game.csproj -v q -nologo >/dev/null
[ -d game/.godot ] || godot --headless --path game --import >/dev/null 2>&1 || true

fail() { echo "UI market test failed: $1" >&2; exit 1; }
field() { [[ "$1" =~ (^| )$2=([^ ]+) ]] && echo "${BASH_REMATCH[2]}"; }

# Seed 1234, west start: open grass south-east of the town hall (as in ui-well-screenshots.sh); the market's corner at
# 175,400, so its middle is 177,402.
STEPS="
wait 20
clickui test_tab_world
clickui test_goods_0
building market 175,400
ticks 5
key escape
camera 177,404 18 45 30
wait 5
clickworld 177,g,402
wait 3
print
shot $OUT/ui-market.png
clickui market_sell_wood
wait 2
clickui market_sell_wood
wait 2
clickui market_buy_food
wait 2
clickui market_buy_food
wait 2
clickui market_buy_food
wait 3
print
shot $OUT/ui-market-traded.png
ticks 1800
wait 3
print
"
LOG="$OUT/ui-market.log"
xvfb-run -a -s "-screen 0 1600x900x24" \
  godot --path game --rendering-driver opengl3 -- --test-mode --input="$STEPS" 2>&1 \
  | grep -E "^(UI|Saved|Screenshot|Input script)" | tee "$LOG"

! grep -q '^Input script' "$LOG" || fail "a scripted step found nothing to click"
mapfile -t UI < <(grep '^UI ' "$LOG")
[ "${#UI[@]}" -eq 3 ] || fail "expected 3 UI lines, got ${#UI[@]}"
[ "$(field "${UI[0]}" lots_traded)" -eq 0 ] || fail "traded before any click: ${UI[0]}"
[ "$(field "${UI[0]}" food_price)" -eq 100 ] || fail "food's price is not at its usual: ${UI[0]}"
[ "$(field "${UI[1]}" lots_traded)" -eq 5 ] || fail "expected 2 lots of wood sold and 3 of food bought: ${UI[1]}"
[ "$(field "${UI[1]}" wood_price)" -eq 80 ] || fail "selling wood did not lower its price: ${UI[1]}"
[ "$(field "${UI[1]}" food_price)" -eq 130 ] || fail "buying food did not raise its price: ${UI[1]}"
[ "$(field "${UI[2]}" food_price)" -eq 100 ] || fail "food's price did not settle back: ${UI[2]}"
[ "$(field "${UI[2]}" wood_price)" -eq 100 ] || fail "wood's price did not settle back: ${UI[2]}"
[ "$(grep -c '^Saved screenshot' "$LOG")" -eq 2 ] || fail "missing screenshots"
echo "UI market screenshot test OK: $OUT"
