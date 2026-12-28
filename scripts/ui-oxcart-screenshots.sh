#!/usr/bin/env bash
# Scripted-input screenshot test for how goods go by cart and on the backs of beasts (Detail/DetailedUnits.Carts.cs):
# an ox on its own bones draws the cart by the yoke, the cart's wheels turn, what it carries drops into its bed and is
# shot out of it as it is brought down, and somebody of the owner's leads every ox, mule and pony by a rope.
# A cart, a caravan's mule and a pack pony, and a wild boar beside them, are put through their walk in the lab
# (--lab=walk), where the cart takes on half a load and then the whole of one good after another, and the mule and the
# pony have it roped on their backs: all four must be on their bones, all but the boar led, and the boar must carry
# nothing; wheels turned and pieces of a load dropped in or on are counted. Then they are struck down over and over (--lab=die), and the cart must
# come apart. Last, with --crews=off nobody leads them, and with --machines=off no cart is drawn with an ox of its own.
# (A cart hauling in a real match: ui-cart-screenshots.sh.)
# Saves PNGs to OUT_DIR and fails if the UI state is not as expected.
# Usage: scripts/ui-oxcart-screenshots.sh [OUT_DIR]
set -euo pipefail
OUT="$(realpath -m "${1:-screenshots/oxcart}")"
mkdir -p "$OUT"
cd "$(dirname "$0")/.."
dotnet build game/Game.csproj -v q -nologo >/dev/null
[ -d game/.godot ] || godot --headless --path game --import >/dev/null 2>&1 || true

fail() { echo "UI ox cart test failed: $1" >&2; exit 1; }
field() { [[ "$1" =~ (^| )$2=([^ ]+) ]] && echo "${BASH_REMATCH[2]}"; }

lab() { # lab MODE LOG STEPS [ARG ...]: runs the steps on the row of four; their UI lines are left in UI
  local mode="$1" log="$2" steps="$3"
  shift 3
  xvfb-run -a -s "-screen 0 1600x900x24" \
    godot --path game --rendering-driver opengl3 -- --world=512x64x512 --units=0 --hud=off --focus=100,276 \
    --lab="$mode:cart,caravan,pack_pony,boar" --lab-gap=5 "$@" ${RTS_ARGS:-} --input="$steps" 2>&1 \
    | grep -E "^(UI|Saved|Screenshot|Input script)" | tee "$log"
  ! grep -q '^Input script' "$log" || fail "a scripted step failed: $(grep '^Input script' "$log")"
  mapfile -t UI < <(grep '^UI ' "$log")
  [ "${#UI[@]}" -eq "$(grep -c '^print$' <<< "$steps")" ] || fail "a UI line is missing in $log: got ${#UI[@]}"
}

lab walk "$OUT/ui-oxcart-walk.log" "
wait 20
lab 40 24 9 1
wait 60
ticks 80
shot $OUT/ui-oxcart-walk.png
lab 95 18 8 0
wait 40
ticks 60
shot $OUT/ui-oxcart-cart.png
print
ticks 30
print
ticks 30
print
"
[ "$(field "${UI[0]}" ox_carts)" = "1" ] || fail "the cart was not drawn behind its ox: ${UI[0]}"
# (The town's own animals may be drawn too.)
[ "$(field "${UI[0]}" beasts)" -ge 4 ] || fail "the ox, the mule, the pony and the boar were not on their bones: ${UI[0]}"
[ "$(field "${UI[0]}" beast_leaders)" = "3" ] || fail "somebody should lead each of the three: ${UI[0]}"
[ "$(field "${UI[0]}" lead_ropes)" = "3" ] || fail "each should be led by a rope: ${UI[0]}"
[ "$(field "${UI[0]}" wheel_turns)" -gt 0 ] || fail "the cart's wheels did not turn: ${UI[0]}"
[ "$(field "${UI[0]}" loads_dropped)" -ge 1 ] || fail "nothing dropped into the cart's bed: ${UI[0]}"
# With nothing to carry for a while between one good and the next.
most=0
for ui in "${UI[@]}"; do
  on="$(field "$ui" packs_on)"
  [ "$on" -le "$most" ] || most="$on"
done
[ "$most" -eq 2 ] || fail "the mule and the pony, and no other, should have goods on their backs, not $most: ${UI[*]}"

lab die "$OUT/ui-oxcart-wreck.log" "
wait 20
lab 40 24 9 1
wait 60
ticks 80
shot $OUT/ui-oxcart-wreck.png
print
"
[ "$(field "${UI[0]}" machine_wrecks)" -ge 1 ] || fail "the cart did not come apart when its ox was struck down: ${UI[0]}"

lab walk "$OUT/ui-oxcart-nobody.log" "
wait 20
lab 40 24 9 1
wait 10
shot $OUT/ui-oxcart-nobody.png
print
" --crews=off
[ "$(field "${UI[0]}" ox_carts)" = "1" ] || fail "the cart was not drawn behind its ox with --crews=off: ${UI[0]}"
[ "$(field "${UI[0]}" beast_leaders)" = "0" ] || fail "somebody leads a beast with --crews=off: ${UI[0]}"

lab walk "$OUT/ui-oxcart-off.log" "
wait 20
lab 40 24 9 1
wait 10
shot $OUT/ui-oxcart-off.png
print
" --machines=off
[ "$(field "${UI[0]}" packs_on)" = "0" ] || fail "a pack was drawn with --machines=off: ${UI[0]}"
[ "$(field "${UI[0]}" ox_carts)" = "0" ] || fail "a cart was drawn with its parts with --machines=off: ${UI[0]}"
echo "UI ox cart screenshot test OK: $OUT"
