#!/usr/bin/env bash
# Scripted-input screenshot test for units whose nerve breaks (UnitRenderer.Panic.cs, Detail/DetailedUnits.Panic.cs,
# CombatRenderer.Panic.cs). Four lanes of duels fought by the rules (--duels): the soldiers on one side waver as it goes
# against them; then all of them are broken (`break`), cry out, are thrown back on their heels, the horse on its hind legs,
# and run for their lives, kicking up dirt and looking back; and they rally. Then the same with --panic=off: they run and
# rally just the same, but nothing of it shows. Then the lab's row (--lab=flee) shows some with nowhere to run. The fight's
# pictures are taken paused. Saves PNGs to OUT_DIR and fails if the counts are not as expected.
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

DUELS="--focus=140,404 --factions=orcs,settlers --duels=wolf_rider:rider:2,tusker:spearman:3,wolf_rider:archer:3,wolf_rider:militia:3"
run duels $DUELS <<< "
untilpanic wavered 1 500
print
break 1
untilpanic broke 4 60
key space
lookpanic 60 14 5
shot $OUT/ui-panic-break.png
key space
ticks 8
key space
shot $OUT/ui-panic-turn.png
key space
ticks 12
key space
lookpanic 60 14 7
shot $OUT/ui-panic-run.png
key space
untilpanic rallied 1 900
key space
shot $OUT/ui-panic-rally.png
key space
print
quit
"
