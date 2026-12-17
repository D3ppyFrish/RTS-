#!/usr/bin/env bash
# Scripted-input screenshot test for standing market orders (issue #433), in test mode. A market of yours is put down
# on open grass south-east of the town hall and you get 1000 of every good. With the market selected, a click on
# stone's sell button sets "Sell > 200" and one on the gold button keeps 50 gold; a minute later the market has sold
# stone on its own. Five clicks on stone's buy button set "Buy < 800" (which raises the sell level to 800), and two
# minutes later it has bought stone back. Saves PNGs to OUT_DIR and fails if the UI state is not as expected.
# Usage: scripts/ui-market-orders-screenshots.sh [OUT_DIR]
set -euo pipefail
OUT="$(realpath -m "${1:-screenshots/market-orders}")"
mkdir -p "$OUT"
cd "$(dirname "$0")/.."
dotnet build game/Game.csproj -v q -nologo >/dev/null
[ -d game/.godot ] || godot --headless --path game --import >/dev/null 2>&1 || true

fail() { echo "UI market orders test failed: $1" >&2; exit 1; }
field() { [[ "$1" =~ (^| )$2=([^ ]+) ]] && echo "${BASH_REMATCH[2]}"; }

# Seed 1234, west start, as in ui-market-screenshots.sh: the market's corner at 175,400, so its middle is 177,402.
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
clickui market_order_sell_stone
wait 2
clickui market_keep_gold
wait 2
ticks 1200
mouse 900,300
wait 2
wait 3
print
shot $OUT/ui-market-orders-sold.png
clickui market_order_buy_stone
wait 1
clickui market_order_buy_stone
wait 1
clickui market_order_buy_stone
wait 1
clickui market_order_buy_stone
wait 1
clickui market_order_buy_stone
wait 2
ticks 1200
mouse 900,300
wait 2
wait 3
print
shot $OUT/ui-market-orders-bought.png
"
LOG="$OUT/ui-market-orders.log"
xvfb-run -a -s "-screen 0 1600x900x24" \
  godot --path game --rendering-driver opengl3 -- --test-mode --input="$STEPS" 2>&1 \
  | grep -E "^(UI|Saved|Screenshot|Input script)" | tee "$LOG"

! grep -q '^Input script' "$LOG" || fail "a scripted step found nothing to click"
mapfile -t UI < <(grep '^UI ' "$LOG")
[ "${#UI[@]}" -eq 3 ] || fail "expected 3 UI lines, got ${#UI[@]}"
[ "$(field "${UI[0]}" order_lots)" -eq 0 ] || fail "orders traded before any was given: ${UI[0]}"
s0="$(field "${UI[0]}" stone)"; s1="$(field "${UI[1]}" stone)"; s2="$(field "${UI[2]}" stone)"
sold="$(field "${UI[1]}" order_lots)"
[ "$sold" -ge 4 ] || fail "the sell order sold too little: ${UI[1]}"
[ "$s1" -le $((s0 - 200)) ] || fail "stone did not go down under the sell order: $s0 -> $s1"
[ "$s1" -ge 200 ] || fail "the sell order sold below its level: $s1"
[ "$(field "${UI[2]}" order_lots)" -gt "$sold" ] || fail "the buy order bought nothing: ${UI[2]}"
[ "$s2" -gt "$s1" ] || fail "stone did not go up under the buy order: $s1 -> $s2"
[ "$(field "${UI[2]}" gold)" -ge 50 ] || fail "buy orders spent the gold to keep: ${UI[2]}"
[ "$(grep -c '^Saved screenshot' "$LOG")" -eq 2 ] || fail "missing screenshots"
echo "UI market orders screenshot test OK: $OUT"
