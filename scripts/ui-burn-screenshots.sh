#!/usr/bin/env bash
# Scripted-input screenshot test for units on fire (UnitRenderer.Burns.cs, Detail/DetailedUnits.Burns.cs,
# CombatRenderer.Burns.cs). In test mode a wall's defenders tip boiling oil on the spearmen and archers at its foot: they
# catch fire, burn until it goes out, and it is heard. Siege engineers' fire pots burn workers to death and set spearmen
# alight, and water let in under those puts it out in a cloud of steam. Then the oil again with --burns=off: it hurts them by the rules
# just the same, but nothing of it shows on them. Then the lab's row (--lab=burn) shows one beating at the flames, one
# running, one fighting on and one burning to death, and a rider's horse bucking.
# Saves PNGs to OUT_DIR and fails if the counts are not as expected.
# Usage: scripts/ui-burn-screenshots.sh [OUT_DIR]
set -euo pipefail
OUT="$(realpath -m "${1:-screenshots/burn}")"
mkdir -p "$OUT"
cd "$(dirname "$0")/.."
dotnet build game/Game.csproj -v q -nologo >/dev/null
[ -d game/.godot ] || godot --headless --path game --import >/dev/null 2>&1 || true

fail() { echo "UI burning units test failed: $1" >&2; exit 1; }
field() { [[ "$1" =~ (^| )$2=([^ ]+) ]] && echo "${BASH_REMATCH[2]}"; }

run() { # NAME ARGS... : the game played with the steps on stdin (30 frames a second of its own time, so that the lab is at the same point every time)
  local log="$OUT/$1.log"; shift
  xvfb-run -a -s "-screen 0 1600x900x24" \
    godot --path game --rendering-driver opengl3 --fixed-fps 30 -- --hud=off "$@" --input="$(cat)" 2>&1 \
    | grep -E "^(UI|Saved|Screenshot|Input script)" | tee "$log" | cut -c1-200
  ! grep -q '^Input script' "$log" || fail "a scripted step failed: $(grep '^Input script' "$log")"
}

# Open grass south-east of the west town hall (152..176 x 393..412): the Orcs' stone wall at x = 166, theirs on top of it.
MATCH="--test-mode --factions=settlers,orcs --focus=164,402"
OIL="
wait 10
key f1
$(for z in $(seq 397 403); do echo "building stone_wall 166,$z 1"; done)
ticks 10
spawn spearman 166,399 1 1
spawn spearman 166,401 1 1
ticks 10
camera 164,400 60 24 7
spawn spearman 163,399 4
spawn archer 163,402 2"
run oil $MATCH <<< "$OIL
untilburning caught 3 300
ticks 14
key space
lookburning 60 24 6
shot $OUT/ui-burn-oil.png
key space
untilburning out 1 600
ticks 4
print
"
run water $MATCH <<< "
wait 10
key f1
spawn siege_engineer 158,400 4
spawn worker 164,399 4 1
untilburning dead 1 600
ticks 30
key space
lookburning 200 24 5 dead
shot $OUT/ui-burn-dead.png
key space
spawn spearman 163,401 3 1
untilburning caught 3 300
ticks 8
blocks 160,g,396 166,g,404 Water
untilburning doused 1 60
ticks 6
key space
lookburning 200 24 5
shot $OUT/ui-burn-water.png
print
"
run off $MATCH --burns=off <<< "$OIL
ticks 60
print
"
run lab --world=512x64x512 --units=0 --focus=100,276 --lab=burn:archer,worker,knight,spearman,rider <<< "
wait 50
lab 25 14 4.5 1.5 0.5
shot $OUT/ui-burn-lab.png
wait 15
lab 25 14 3.5 4 0.6
shot $OUT/ui-burn-rider.png
print
"

UI="$(grep '^UI ' "$OUT/oil.log")"
[ "$(field "$UI" oil_burns)" -ge 1 ] || fail "the oil hurt nobody: oil_burns=$(field "$UI" oil_burns)"
[ "$(field "$UI" caught_fire)" -ge 3 ] || fail "the oil sets nobody alight: caught_fire=$(field "$UI" caught_fire)"
[ "$(field "$UI" burnt_out)" -ge 1 ] || fail "nobody's fire goes out: burnt_out=$(field "$UI" burnt_out)"
[[ "$(field "$UI" sound_kinds)" =~ CatchFire: ]] || fail "nobody is heard catching fire: $(field "$UI" sound_kinds)"
UI="$(grep '^UI ' "$OUT/water.log")"
[ "$(field "$UI" caught_fire)" -ge 1 ] || fail "the fire pots set nobody alight: caught_fire=$(field "$UI" caught_fire)"
[ "$(field "$UI" burnt_dead)" -ge 1 ] || fail "nobody burns to death: burnt_dead=$(field "$UI" burnt_dead)"
[ "$(field "$UI" doused)" -ge 1 ] || fail "the water puts nobody out: doused=$(field "$UI" doused)"
[ "$(field "$UI" steamed)" -ge 1 ] || fail "no steam where the water puts it out: steamed=$(field "$UI" steamed)"
UI="$(grep '^UI ' "$OUT/off.log")"
[ "$(field "$UI" oil_burns)" -ge 1 ] || fail "with --burns=off the oil hurts nobody: oil_burns=$(field "$UI" oil_burns)"
[ "$(field "$UI" caught_fire)$(field "$UI" on_fire)" = 00 ] || fail "with --burns=off they are still seen on fire: caught_fire=$(field "$UI" caught_fire)"
UI="$(grep '^UI ' "$OUT/lab.log")"
[ "$(field "$UI" on_fire)" -ge 2 ] || fail "the lab's row does not burn: on_fire=$(field "$UI" on_fire)"
[ "$(field "$UI" body_flames)" -ge 30 ] || fail "no flames on them: body_flames=$(field "$UI" body_flames)"
[ "$(field "$UI" flames_beaten)" -ge 1 ] || fail "nobody beats at the flames: flames_beaten=$(field "$UI" flames_beaten)"
[ "$(cat "$OUT"/{oil,water,lab}.log | grep -c '^Saved screenshot')" -eq 5 ] || fail "missing screenshots"
echo "UI burning units screenshot test OK: $OUT"
