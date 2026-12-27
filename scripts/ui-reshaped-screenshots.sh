#!/usr/bin/env bash
# Scripted-input screenshot test for the last people to be given bones: the pirate, the merfolk trident and harpooner
# and the troll, remade from rigged units by scripts/restyle/reshape.py (the Settlers' foreman, the Elves' worker cut
# at the waist and set on a fish tail, the orc worker grown tall and stooped) and rigged by scripts/rig-lowpoly.py.
# The four are put through everything in turn in a row (--lab=reel): standing, walking (the merfolk, who have no
# legs, glide on their tails), blows, a flinch and their death. All four must be on the bones of their rig files:
# without one a model is cut into stiff limbs, and the lab does not list it. Shot twice, five seconds apart. Saves
# PNGs to OUT_DIR and fails if the UI state is not as expected.
# Usage: scripts/ui-reshaped-screenshots.sh [OUT_DIR]
set -euo pipefail
OUT="$(realpath -m "${1:-screenshots/reshaped}")"
mkdir -p "$OUT"
cd "$(dirname "$0")/.."
dotnet build game/Game.csproj -v q -nologo >/dev/null
[ -d game/.godot ] || godot --headless --path game --import >/dev/null 2>&1 || true

fail() { echo "UI reshaped test failed: $1" >&2; exit 1; }

# The lab's row stands on level ground near the focus, a little over two columns from one to the next. A round of
# the reel is 12 seconds: the blows fall from the fifth second to the eighth, the death from the ninth. The lab keeps
# the time of the frames drawn, not of the match's ticks, so which moment a shot catches depends on the machine.
MODELS=pirate,merfolk_trident,merfolk_harpooner,troll
STEPS="
wait 20
lab 20 8 5 1.5 0.9
ticks 110
shot $OUT/ui-reshaped-1.png
ticks 100
shot $OUT/ui-reshaped-2.png
"
LOG="$OUT/ui-reshaped.log"
xvfb-run -a -s "-screen 0 1600x900x24" \
  godot --path game --rendering-driver opengl3 -- --hud=off --plants=off --world=512x64x512 --units=0 --focus=100,276 \
    --lab=reel:$MODELS --lab-gap=2.4 --input="$STEPS" 2>&1 \
  | grep -E "^(UI|Saved|Screenshot|Input script|Lab)" | tee "$LOG"

! grep -q '^Input script' "$LOG" || fail "a scripted step failed: $(grep '^Input script' "$LOG")"
grep -q '^Lab: 4 models' "$LOG" || fail "the lab did not stand the four in a row: $(grep '^Lab:' "$LOG")"
grep -q "^Lab on bones: $MODELS\$" "$LOG" || fail "not every one of the four is on bones: $(grep '^Lab on bones' "$LOG")"
[ "$(grep -c '^Saved screenshot' "$LOG")" -eq 2 ] || fail "missing screenshots"
echo "UI reshaped screenshot test OK: $OUT"
