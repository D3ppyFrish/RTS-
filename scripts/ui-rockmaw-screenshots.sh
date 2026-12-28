#!/usr/bin/env bash
# Scripted-input screenshot test for the rockmaws (MonsterSystem.Burrows.cs, BurrowRenderer.cs) and how they move and
# what they do to the ground (Detail/DetailedUnits.Maws.cs, UnitRenderer.Burrows.cs, CombatRenderer.Burrows.cs).
# Seed 1234 in test mode: the test panel puts a maw pit on the grass east of the west start (a pit placed in test mode
# sends its first raid within seconds). Two rockmaws dig in by the pit and tunnel at the west town under the ground
# (burrowers_under >= 1), leaving a trail of churned earth (churn >= 1); then they burst up by the town's storage
# (bursts >= 1), throwing those round them off their feet. Drawn on the way: both going down the holes they dig with the
# dirt flung out (maw_digs, dirt_flung), their backs ploughing the turf up (maw_crests, turf_ploughed), coming up through
# it (maw_bursts, turf_slabs, burst_clods, burst_dusts) and biting (maw_bites), each heard as it happens. Then the lab:
# one driven up and lying dazed, and none of it with --maws=off.
# Saves PNGs to OUT_DIR and fails if the UI state is not as expected.
# Usage: scripts/ui-rockmaw-screenshots.sh [OUT_DIR]
set -euo pipefail
OUT="$(realpath -m "${1:-screenshots/ui}")"
mkdir -p "$OUT"
cd "$(dirname "$0")/.."
dotnet build game/Game.csproj -v q -nologo >/dev/null
[ -d game/.godot ] || godot --headless --path game --import >/dev/null 2>&1 || true

fail() { echo "UI rockmaw test failed: $1" >&2; exit 1; }
field() { [[ "$1" =~ (^| )$2=([^ ]+) ]] && echo "${BASH_REMATCH[2]}"; }
# How many times one kind of sound played, from a sound_kinds list such as MawDig:3,MawBurst:1.
kind() { local list; list="$(field "$1" sound_kinds)"; [[ ",$list," =~ ,$2:([0-9]+), ]] && echo "${BASH_REMATCH[1]}" || echo 0; }
atleast() { [ "$(field "$1" "$2")" -ge "$3" ] || fail "$4 ($2=$(field "$1" "$2"), wanted $3 or more)"; }
show() {
  grep -oE "^(Saved.*|Input script.*)|(burrows|burrowers_under|digging_in|churn|bursts|driven_up|rumbles|burrow_loads|maws|maw_[a-z]+|dirt_flung|burst_clods|burrow_clods|turf_[a-z]+|burst_dusts|slam_dusts|sound_kinds)=[^ ]+" "$1" | tr "\n" " "; echo
  ! grep -q '^Input script' "$1" || fail "a scripted step failed: $(grep '^Input script' "$1")"
}

LOG="$OUT/ui-rockmaw.log"
xvfb-run -a -s "-screen 0 1600x900x24" \
  godot --path game --rendering-driver opengl3 -- --test-mode --input="
wait 20
camera 166,404 30 55 40
wait 5
clickui test_cat_lair
clickui test_place
select test_item Rockmaw
clickworld 165,g,404
key escape
key f1
camera 164,404 30 40 9
ticks 112
print
shot $OUT/ui-rockmaw-dig.png
ticks 188
print
lookburrow 210 40 16
wait 10
shot $OUT/ui-rockmaw-trail.png
untilburst 1 3600
lookburrow 210 45 14
ticks 6
print
wait 10
shot $OUT/ui-rockmaw-burst.png
ticks 60
print
" 2>&1 | grep -E "^(UI|Saved|Screenshot|Input script)" > "$LOG"
show "$LOG"
mapfile -t UI < <(grep '^UI ' "$LOG")
[ "${#UI[@]}" -eq 4 ] || fail "expected 4 UI lines, got ${#UI[@]}"
atleast "${UI[0]}" maws 2 "the rockmaws at the pit are not drawn with bodies of their own"
atleast "${UI[1]}" burrowers_under 1 "no rockmaw is tunnelling under the ground"
atleast "${UI[1]}" churn 1 "no churned earth lies behind them"
atleast "${UI[1]}" maw_digs 2 "the two were not drawn digging themselves in"
atleast "${UI[1]}" dirt_flung 1 "no dirt flew as they dug"
atleast "${UI[1]}" turf_ploughed 1 "their backs did not plough the turf up"
atleast "${UI[2]}" bursts 1 "no rockmaw burst up out of the ground"
atleast "${UI[3]}" maw_bursts 1 "none was drawn bursting up"
atleast "${UI[3]}" turf_slabs 1 "no slabs of turf were thrown open round it"
atleast "${UI[3]}" burst_clods 1 "no clods were thrown up"
atleast "${UI[3]}" burst_dusts 1 "no dust went up"
atleast "${UI[3]}" maw_bites 1 "none was drawn biting after it came up"
for k in MawDig MawChurn MawBurst; do [ "$(kind "${UI[3]}" $k)" -ge 1 ] || fail "no $k was heard: $(field "${UI[3]}" sound_kinds)"; done
for f in dig trail burst; do [ -f "$OUT/ui-rockmaw-$f.png" ] || fail "missing ui-rockmaw-$f.png"; done

# In the lab: two dig in side by side, then the first bursts up and the second is driven up and lies dazed, four seconds
# of digging and one and a half under the turf into each round (UnitRenderer.LabBurrow).
LOG="$OUT/ui-rockmaw-lab.log"
xvfb-run -a -s "-screen 0 1600x900x24" \
  godot --path game --rendering-driver opengl3 -- --hud=off --plants=off --world=512x64x512 --units=0 --focus=100,276 \
    --lab=burrow:rockmaw,rockmaw --lab-gap=6 --input="
wait 20
lab 215 24 5.5 1 0.4
ticks 156
print
shot $OUT/ui-rockmaw-dazed.png
" 2>&1 | grep -E "^(UI|Saved|Screenshot|Input script)" > "$LOG"
show "$LOG"
mapfile -t UI < <(grep '^UI ' "$LOG")
[ "${#UI[@]}" -eq 1 ] || fail "expected 1 UI line from the lab, got ${#UI[@]}"
[ -f "$OUT/ui-rockmaw-dazed.png" ] || fail "missing ui-rockmaw-dazed.png"
atleast "${UI[0]}" maw_bursts 1 "none burst up in the lab"
atleast "${UI[0]}" maw_flops 1 "the one driven up did not flop out of the ground"
atleast "${UI[0]}" maw_reels 1 "the one driven up does not lie dazed"

# With --maws=off they are the plain model as before, seen so from far off too: sinking into the ground, a mound of earth
# going along over each, and rising out of it.
LOG="$OUT/ui-rockmaw-off.log"
xvfb-run -a -s "-screen 0 1600x900x24" \
  godot --path game --rendering-driver opengl3 -- --test-mode --maws=off --input="
wait 20
camera 166,404 30 55 40
wait 5
clickui test_cat_lair
clickui test_place
select test_item Rockmaw
clickworld 165,g,404
key escape
key f1
camera 164,404 30 40 9
ticks 300
print
lookburrow 210 40 16
wait 10
shot $OUT/ui-rockmaw-off.png
" 2>&1 | grep -E "^(UI|Saved|Screenshot|Input script)" > "$LOG"
show "$LOG"
mapfile -t UI < <(grep '^UI ' "$LOG")
[ "${#UI[@]}" -eq 1 ] || fail "expected 1 UI line with --maws=off, got ${#UI[@]}"
atleast "${UI[0]}" burrowers_under 1 "no rockmaw is tunnelling under the ground with --maws=off"
atleast "${UI[0]}" burrow_clods 1 "no earth is drawn over them with --maws=off"
for c in maws maw_digs turf_ploughed; do
  [ "$(field "${UI[0]}" $c)" = "0" ] || fail "$c is not 0 with --maws=off: $(field "${UI[0]}" $c)"
done
[ -f "$OUT/ui-rockmaw-off.png" ] || fail "missing ui-rockmaw-off.png"
echo "UI rockmaw screenshot test OK: $OUT"
