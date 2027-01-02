#!/usr/bin/env bash
# Scripted-input screenshot test for units whose nerve breaks (UnitRenderer.Panic.cs, Detail/DetailedUnits.Panic.cs,
# CombatRenderer.Panic.cs). Four lanes of duels (--duels): a militiaman, a rider, a spearman and an archer facing knights
# are frightened (the scripted `frighten`, test mode) and break by the rules. They cry out and are thrown back on their
# heels, the horse on its hind legs, run for their lives kicking up dirt and looking back over their shoulders, cower where
# they have nowhere to run, and rally. Then the same with --panic=off: they break and rally just the same, but nothing of it
# shows. Then the lab's row (--lab=flee) shows some of them running. The fight's pictures are taken paused. Saves PNGs to
# OUT_DIR and fails if the counts are not as expected.
# Usage: scripts/ui-panic-screenshots.sh [OUT_DIR]
set -euo pipefail
OUT="$(realpath -m "${1:-screenshots/panic}")"
mkdir -p "$OUT"
cd "$(dirname "$0")/.."
dotnet build game/Game.csproj -v q -nologo >/dev/null
[ -d game/.godot ] || godot --headless --path game --import >/dev/null 2>&1 || true

fail() { echo "UI panic test failed: $1" >&2; exit 1; }
field() { [[ "$1" =~ (^| )$2=([^ ]+) ]] && echo "${BASH_REMATCH[2]}"; }

run() { # NAME ARGS... : the game played with the steps on stdin
  local log="$OUT/$1.log"; shift
  xvfb-run -a -s "-screen 0 1600x900x24" \
    godot --path game --rendering-driver opengl3 -- --hud=off "$@" --input="$(cat)" 2>&1 \
    | grep -E "^(UI|Saved|Screenshot|Input script)" | tee "$log" | cut -c1-200
  ! grep -q '^Input script' "$log" || fail "a scripted step failed: $(grep '^Input script' "$log")"
}

DUELS="--test-mode --focus=132,404 --factions=orcs,settlers --duels=knight:militia:6,knight:rider:6,knight:spearman:6,knight:archer:6"
run rout $DUELS <<< "
key f1
ticks 4
frighten 1
untilpanic broke 4 60
ticks 6
key space
lab -20 18 6.5 1.5 0.6
shot $OUT/ui-panic-break.png
key space
ticks 16
key space
lookpanic -20 18 7
shot $OUT/ui-panic-run.png
key space
untilpanic rallied 4 600
print
"
run off $DUELS --panic=off <<< "
ticks 4
frighten 1
ticks 30
print
"
run lab --world=512x64x512 --units=0 --focus=100,276 --lab=flee:spearman,archer,rider <<< "
wait 40
lab 60 12 5 1 0.5
shot $OUT/ui-panic-lab.png
"

UI="$(grep '^UI ' "$OUT/rout.log")"
[ "$(field "$UI" nerves_broke)" -ge 4 ] || fail "nobody is seen to break: nerves_broke=$(field "$UI" nerves_broke)"
[ "$(field "$UI" rears)" -ge 1 ] || fail "the horse does not rear: rears=$(field "$UI" rears)"
[ "$(field "$UI" looks_back)" -ge 2 ] || fail "nobody looks back: looks_back=$(field "$UI" looks_back)"
[ "$(field "$UI" heels_kicked)" -ge 20 ] || fail "no dirt off their heels: heels_kicked=$(field "$UI" heels_kicked)"
[ "$(field "$UI" nerves_cowered)" -ge 1 ] || fail "nobody with nowhere to run cowers: nerves_cowered=$(field "$UI" nerves_cowered)"
[ "$(field "$UI" nerves_rallied)" -ge 4 ] || fail "they do not rally: nerves_rallied=$(field "$UI" nerves_rallied)"
[[ "$(field "$UI" sound_kinds)" =~ PanicCry: ]] || fail "nobody is heard crying out: $(field "$UI" sound_kinds)"
UI="$(grep '^UI ' "$OUT/off.log")"
[ "$(field "$UI" nerves_broke)" -eq 0 ] || fail "with --panic=off they are still seen to break: nerves_broke=$(field "$UI" nerves_broke)"
[ "$(cat "$OUT"/*.log | grep -c '^Saved screenshot')" -eq 3 ] || fail "missing screenshots"
echo "UI panic screenshot test OK: $OUT"
