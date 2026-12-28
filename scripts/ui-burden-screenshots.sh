#!/usr/bin/env bash
# Scripted-input screenshot test for how goods go on foot (Detail/DetailedUnits.Burdens.cs): a worker carries a log or
# a bundle of boards on its shoulder, a sack slung behind it, a dressed stone or a stack of ingots in both arms, and what
# it digs in a basket on its back.
# In a real match (test mode) two workers clear a fallen tree, two dig iron ore and one picks berries, by a storehouse of
# theirs: logs, sacks and baskets must be seen borne, goods stooped to and lifted, and thrown off at the store; then enemy
# knights fall on them, and what those struck down were carrying must fall to the ground.
# Then a worker of each of the seven peoples is put through all six kinds of goods in the lab (--lab=carry): each kind
# borne, laid by for work and lifted again; and with --machines=off none of it is drawn.
# Saves PNGs to OUT_DIR and fails if the UI state is not as expected.
# Usage: scripts/ui-burden-screenshots.sh [OUT_DIR]
set -euo pipefail
OUT="$(realpath -m "${1:-screenshots/burden}")"
mkdir -p "$OUT"
cd "$(dirname "$0")/.."
dotnet build game/Game.csproj -v q -nologo >/dev/null
[ -d game/.godot ] || godot --headless --path game --import >/dev/null 2>&1 || true

fail() { echo "UI burden test failed: $1" >&2; exit 1; }
field() { [[ "$1" =~ (^| )$2=([^ ]+) ]] && echo "${BASH_REMATCH[2]}"; }

run() { # run LOG STEPS ARG ...: runs the steps; their UI lines are left in UI
  local log="$1" steps="$2"
  shift 2
  xvfb-run -a -s "-screen 0 1600x900x24" \
    godot --path game --rendering-driver opengl3 -- --hud=off "$@" ${RTS_ARGS:-} --input="$steps" 2>&1 \
    | grep -E "^(UI|Saved|Screenshot|Input script)" | tee "$log"
  ! grep -q '^Input script' "$log" || fail "a scripted step failed: $(grep '^Input script' "$log")"
  mapfile -t UI < <(grep '^UI ' "$log")
  [ "${#UI[@]}" -eq "$(grep -c '^print$' <<< "$steps")" ] || fail "a UI line is missing in $log: got ${#UI[@]}"
}

# Seed 1234, west start: open grass south and east of the town hall (128..134 x 381..387). The units are drawn in
# detail, and so counted, only from close by.
run "$OUT/ui-burden-match.log" "
wait 20
key f1
building storehouse 146,394 0
blocks 136,g,407 141,g,409 TreeRubble
blocks 153,g,401 155,g,403 IronOre
blocks 146,g,406 149,g,406 BerryBush
camera 140,411 0 55 13
ticks 2
spawn worker 140,411 2
ticks 3
wait 2
clickunit 1
clickunit 2 shift
wait 1
clickworld 139,g,409 right
wait 2
key escape
camera 154,407 0 55 13
wait 2
spawn worker 155,407 2
ticks 3
wait 2
clickunit 1
clickunit 2 shift
wait 1
clickworld 154,g,403 right
wait 2
key escape
camera 148,410 0 55 13
wait 2
spawn worker 149,410 1
ticks 3
wait 2
clickunit 1
clickworld 148,g,406 right
wait 2
key escape
camera 146,403 -15 40 10
wait 3
ticks 40
print
shot $OUT/ui-burden-work.png
ticks 15
print
shot $OUT/ui-burden-haul.png
ticks 6
spawn knight 140,399 8 1
ticks 36
shot $OUT/ui-burden-struck.png
ticks 20
print
" --test-mode
[ "$(field "${UI[0]}" burdens)" -ge 3 ] || fail "the two miners and the woodcutters should be seen with goods: ${UI[0]}"
[ "$(field "${UI[0]}" baskets_borne)" = "2" ] || fail "the two miners should each have a basket on the back: ${UI[0]}"
[ "$(field "${UI[1]}" logs_borne)" -ge 2 ] || fail "the woodcutters did not shoulder a log each: ${UI[1]}"
[ "$(field "${UI[1]}" sacks_borne)" -ge 1 ] || fail "the berry picker had no sack: ${UI[1]}"
[ "$(field "${UI[1]}" burdens_lifted)" -ge 3 ] || fail "the logs and the sack were not lifted off the ground: ${UI[1]}"
[ "$(field "${UI[1]}" burdens_thrown)" -ge 1 ] || fail "nothing was thrown off at the storehouse: ${UI[1]}"
[ "$(field "${UI[1]}" burdens_dropped)" = "0" ] || fail "goods were dropped before anyone was struck down: ${UI[1]}"
[ "$(field "${UI[2]}" burdens_dropped)" -ge 1 ] || fail "nobody struck down let fall what it carried: ${UI[2]}"

PEOPLES=worker,orcs/worker,elves/worker,dwarves/worker,reptilians/worker,kage/worker,fey/worker
run "$OUT/ui-burden-lab.log" "
wait 20
lab 325 16 8 3 1
ticks 30
print
shot $OUT/ui-burden-peoples.png
ticks 135
print
" --world=512x64x512 --units=0 --focus=100,276 --lab=carry:$PEOPLES
[ "$(field "${UI[0]}" burdens)" = "7" ] || fail "the seven peoples' workers should each carry something: ${UI[0]}"
for kind in logs boards sacks baskets blocks ingots; do
  [ "$(field "${UI[0]}" "${kind}_borne")" -ge 1 ] || fail "none of the ${kind} were borne: ${UI[0]}"
done
[ "$(field "${UI[1]}" burdens_laid_by)" -ge 6 ] || fail "what the hands were wanted for was not laid by and taken up again: ${UI[1]}"
[ "$(field "${UI[1]}" burdens_thrown)" -ge 6 ] || fail "what they carried was not thrown off: ${UI[1]}"

run "$OUT/ui-burden-off.log" "
wait 20
lab 325 16 8 3 1
ticks 30
print
shot $OUT/ui-burden-off.png
" --world=512x64x512 --units=0 --focus=100,276 --lab=carry:$PEOPLES --machines=off
[ "$(field "${UI[0]}" burdens)" = "0" ] && [ "$(field "${UI[0]}" burdens_lifted)" = "0" ] || fail "goods were drawn with --machines=off: ${UI[0]}"
echo "UI burden screenshot test OK: $OUT"
