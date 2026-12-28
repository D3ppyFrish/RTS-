#!/usr/bin/env bash
# Scripted-input screenshot test for how ships are drawn under way, at work and going down (LowPolyShips.cs,
# Detail/DetailedUnits.Ships.cs): the rules move a boat along the water, fire its gun, fill its hold and sink it, and
# the rest is a look.
# In a real match (test mode) on the north sea a ship and a schooner are sent along the coast: their sails go up, and
# are furled where they lie to. A fishing boat sent to its dock's water throws its net and hauls it in; a bombard ship
# shells the beach, its gun thrown back, the next ball carried round to it. Then they are
# struck: they founder, their masts go over the side and their crews with them, and the water closes over them. Then a
# ship and a schooner sent the same way with --sailing=off: none of it.
# Saves PNGs to OUT_DIR and fails if the UI state is not as expected.
# Usage: scripts/ui-sailing-screenshots.sh [OUT_DIR]
set -euo pipefail
OUT="$(realpath -m "${1:-screenshots/sailing}")"
mkdir -p "$OUT"
cd "$(dirname "$0")/.."
dotnet build game/Game.csproj -v q -nologo >/dev/null
[ -d game/.godot ] || godot --headless --path game --import >/dev/null 2>&1 || true

fail() { echo "UI sailing test failed: $1" >&2; exit 1; }
field() { [[ "$1" =~ (^| )$2=([^ ]+) ]] && echo "${BASH_REMATCH[2]}"; }

run() { # run LOG STEPS ARG ...: runs the steps; their UI lines are left in UI
  local log="$1" steps="$2"
  shift 2
  xvfb-run -a -s "-screen 0 1600x900x24" \
    godot --path game --rendering-driver opengl3 -- --hud=off --test-mode --factions=settlers,orcs "$@" ${RTS_ARGS:-} --input="$steps" 2>&1 \
    | grep -E "^(UI|Saved|Screenshot|Input script)" | tee "$log"
  ! grep -q '^Input script' "$log" || fail "a scripted step failed: $(grep '^Input script' "$log")"
  mapfile -t UI < <(grep '^UI ' "$log")
  [ "${#UI[@]}" -eq "$(grep -c '^print$' <<< "$steps")" ] || fail "a UI line is missing in $log: got ${#UI[@]}"
}

# Seed 1234: open sea north of the beach at z = 43, the water's top at y = 78. $1 names the picture.
under_way() {
  echo "spawn ship 296,30 1
spawn schooner 296,20 1
ticks 10
camera 300,26 0 50 24
wait 3
dragworld 288,78,34 302,78,26
wait 2
clickworld 316,78,28 right
wait 1
key escape
dragworld 288,78,24 302,78,16
wait 2
clickworld 318,78,18 right
wait 1
key escape
ticks 50
camera 310,24 330 28 14
wait 3
shot $OUT/ui-sailing-$1.png
print"
}

run "$OUT/ui-sailing-match.log" "
wait 20
clickui test_tab_cheats
clickui test_cheat_invulnerable_1
key f1
building dock 298,43
$(under_way sails)
spawn fishing_boat 306,36 1
ticks 5
camera 304,38 0 50 18
wait 3
dragworld 303,78,39 309,78,33
wait 2
clickworld 300,g,45 right
wait 1
key escape
spawn bombard_ship 312,32 1
spawn spearman 324,46 3 1
ticks 5
camera 312,36 0 50 20
wait 3
dragworld 304,78,37 320,78,27
wait 2
clickworld 324,g,46 right
wait 1
key escape
ticks 200
camera 312,32 335 28 10
wait 3
shot $OUT/ui-sailing-gun.png
camera 299,40 275 30 6
wait 3
shot $OUT/ui-sailing-net.png
print
camera 314,24 0 50 36
wait 3
dragworld 296,78,40 336,78,6
wait 2
key f1
clickui test_tab_units
wait 2
clickui test_kill
wait 1
key f1
key escape
ticks 40
camera 314,25 340 28 17
wait 3
shot $OUT/ui-sailing-founder.png
ticks 60
print
ticks 160
print
"
[ "$(field "${UI[0]}" ships_drawn)" -ge 2 ] || fail "the ships are not drawn in parts: ${UI[0]}"
[ "$(field "${UI[0]}" ship_hands)" -ge 7 ] || fail "nobody works the ships: ${UI[0]}"
[ "$(field "${UI[0]}" sails_set)" -ge 2 ] || fail "their sails did not go up: ${UI[0]}"
[ "$(field "${UI[1]}" sails_furled)" -ge 2 ] || fail "their sails were not furled where they lie to: ${UI[1]}"
[ "$(field "${UI[1]}" guns_kicked)" -ge 1 ] || fail "the bombard was not thrown back as it fired: ${UI[1]}"
[ "$(field "${UI[1]}" balls_loaded)" -ge 1 ] || fail "nobody loaded it again: ${UI[1]}"
[ "$(field "${UI[1]}" nets_cast)" -ge 1 ] || fail "the fishing boat cast no net: ${UI[1]}"
[ "$(field "${UI[1]}" nets_hauled)" -ge 1 ] || fail "the fishing boat hauled in no net: ${UI[1]}"
[ "$(field "${UI[2]}" ships_foundered)" -ge 3 ] || fail "the ships struck are not foundering: ${UI[2]}"
[ "$(field "${UI[2]}" masts_broken)" -ge 3 ] || fail "their masts still stand: ${UI[2]}"
[ "$(field "${UI[2]}" hands_overboard)" -ge 8 ] || fail "their crews were not thrown overboard: ${UI[2]}"
[ "$(field "${UI[3]}" ships_under)" -ge 3 ] || fail "the water did not close over them: ${UI[3]}"

run "$OUT/ui-sailing-off.log" "
wait 20
key f1
$(under_way off)
" --sailing=off
for name in ships_drawn ship_hands sails_set; do
  [ "$(field "${UI[0]}" $name)" = "0" ] || fail "ships were drawn under sail with --sailing=off: ${UI[0]}"
done
echo "UI sailing screenshot test OK: $OUT"
