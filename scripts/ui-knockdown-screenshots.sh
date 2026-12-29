#!/usr/bin/env bash
# Scripted-input screenshot test for units knocked off their feet (UnitRenderer.Downs.cs, Detail/DetailedUnits.Downs.cs,
# CombatRenderer.Downs.cs). Four lanes of duels fought by the rules (--duels): a tusker charges a knight, an archer, a rider
# and a militiaman, and gores them off their feet. They are thrown flat the way the blow went, the rider's horse onto its
# side, dust goes up and a thud is heard as each lands, they lie there and get up again, all of them within the time the
# rules hold them. Then the same duels with --downs=off: nobody is laid flat, and the fight goes just as it did. Then the
# lab's row (--lab=down) shows some of them down. The fight's pictures are taken paused. Saves PNGs to OUT_DIR and fails if the counts are not
# as expected.
# Usage: scripts/ui-knockdown-screenshots.sh [OUT_DIR]
set -euo pipefail
OUT="$(realpath -m "${1:-screenshots/knockdown}")"
mkdir -p "$OUT"
cd "$(dirname "$0")/.."
dotnet build game/Game.csproj -v q -nologo >/dev/null
[ -d game/.godot ] || godot --headless --path game --import >/dev/null 2>&1 || true

fail() { echo "UI knockdown test failed: $1" >&2; exit 1; }
field() { [[ "$1" =~ (^| )$2=([^ ]+) ]] && echo "${BASH_REMATCH[2]}"; }

run() { # NAME ARGS... : the game played with the steps on stdin
  local log="$OUT/$1.log"; shift
  xvfb-run -a -s "-screen 0 1600x900x24" \
    godot --path game --rendering-driver opengl3 -- --hud=off "$@" --input="$(cat)" 2>&1 \
    | grep -E "^(UI|Saved|Screenshot|Input script)" | tee "$log" | cut -c1-200
  ! grep -q '^Input script' "$log" || fail "a scripted step failed: $(grep '^Input script' "$log")"
}

# The healers behind them only make them stand their ground, so that every tusker has its run at them.
DUELS="--focus=140,404 --factions=orcs,settlers --duels=tusker:knight+healer:10,tusker:archer+healer:10,tusker:rider+healer:10,tusker:militia+healer:10"
run duels $DUELS <<< "
untildown back 1 400
ticks 7
key space
lookdown 0 14 3
shot $OUT/ui-knockdown-flat.png
key space
ticks 7
key space
shot $OUT/ui-knockdown-rising.png
key space
untildown up 3 400
ticks 20
print
"
run off $DUELS --downs=off <<< "
ticks 70
print
"
run lab --world=512x64x512 --units=0 --focus=100,276 --lab=down:knight,archer,worker <<< "
wait 8
lab 60 12 4 1 0.4
shot $OUT/ui-knockdown-lab.png
"

UI="$(grep '^UI ' "$OUT/duels.log")"
[ "$(field "$UI" gores)" -ge 3 ] || fail "the tuskers gored nobody: gores=$(field "$UI" gores)"
[ "$(field "$UI" flat_on_back)" -ge 2 ] || fail "those gored from the front do not fall on their backs: flat_on_back=$(field "$UI" flat_on_back)"
[ "$(field "$UI" flat_on_side)" -ge 1 ] || fail "the rider's horse does not go over: flat_on_side=$(field "$UI" flat_on_side)"
[ "$(field "$UI" got_up)" -ge 3 ] || fail "they do not get up again: got_up=$(field "$UI" got_up)"
[ "$(field "$UI" flat_now)" -eq 0 ] || fail "some are still lying there: flat_now=$(field "$UI" flat_now)"
[ "$(field "$UI" down_dusts)" -ge 3 ] || fail "no dust where they land: down_dusts=$(field "$UI" down_dusts)"
[[ "$(field "$UI" sound_kinds)" =~ (BodyFall|ArmourFall): ]] || fail "nobody is heard hitting the ground: $(field "$UI" sound_kinds)"
UI="$(grep '^UI ' "$OUT/off.log")"
[ "$(field "$UI" gores)" -ge 3 ] || fail "with --downs=off the fight goes differently: gores=$(field "$UI" gores)"
[ "$(field "$UI" knocked_flat)" -eq 0 ] || fail "with --downs=off they are still laid flat: knocked_flat=$(field "$UI" knocked_flat)"
[ "$(cat "$OUT"/*.log | grep -c '^Saved screenshot')" -eq 3 ] || fail "missing screenshots"
echo "UI knockdown screenshot test OK: $OUT"
