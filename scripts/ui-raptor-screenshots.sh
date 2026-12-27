#!/usr/bin/env bash
# Scripted-input screenshot test for the raptor rider on its bones (Detail/DetailedUnits.Beasts.cs, Sculpted.Beasts.cs):
# the one beast that goes on two legs. scripts/rig-beast.py follows its arms up from their claws as it does a leg from
# its foot, and gives the lizard on its back a bone for his own tail; the game walks and runs it on its hind legs, its
# arms hanging from its chest, its tail and its rider's trailing behind.
# First a real fight (seed 1234): two raptor riders, each set on an enemy spearman a column off (--duels), watched
# from close by (the southern pair, with the northern one beyond it). Both must be drawn on two legs with their
# riders' tails on bones, and the frames one was drawn in a blow and its rider with it are counted. Then one is run
# through its paces seen side-on (--lab=paces), from a slow walk up to its full speed and back: it must be drawn
# walking and running, and at none of the gaits of a beast on four legs. Last, with --beasts=off, it is drawn in one
# piece as before.
# Saves PNGs to OUT_DIR and fails if the UI state is not as expected.
# Usage: scripts/ui-raptor-screenshots.sh [OUT_DIR]
set -euo pipefail
OUT="$(realpath -m "${1:-screenshots/raptor}")"
mkdir -p "$OUT"
cd "$(dirname "$0")/.."
dotnet build game/Game.csproj -v q -nologo >/dev/null
[ -d game/.godot ] || godot --headless --path game --import >/dev/null 2>&1 || true

fail() { echo "UI raptor test failed: $1" >&2; exit 1; }
field() { [[ "$1" =~ (^| )$2=([^ ]+) ]] && echo "${BASH_REMATCH[2]}"; }

# The open grass south-east of the west start: one raptor rider at 140,404 with its spearman at 141,404, the other
# pair four columns south. Each bites and stabs every second for as long as it lives, from the match's first second:
# the frames one was drawn in a blow are counted from the start, so there are some by the end however long the game
# takes to come up.
STEPS="
wait 20
lab 25 14 3.4 1 0.5
ticks 6
print
shot $OUT/ui-raptor-fight.png
ticks 100
print
"
LOG="$OUT/ui-raptor.log"
xvfb-run -a -s "-screen 0 1600x900x24" \
  godot --path game --rendering-driver opengl3 -- --hud=off --plants=off --focus=140,404 --duels=raptor_rider:spearman,raptor_rider:spearman ${RTS_ARGS:-} --input="$STEPS" 2>&1 \
  | grep -E "^(UI|Saved|Screenshot|Input script)" | tee "$LOG"

! grep -q '^Input script' "$LOG" || fail "a scripted step failed: $(grep '^Input script' "$LOG")"
mapfile -t UI < <(grep '^UI ' "$LOG")
[ "${#UI[@]}" -eq 2 ] || fail "expected 2 UI lines, got ${#UI[@]}"
# (Other beasts of the match are in sight behind them, riders among them: at least the two, then.)
[ "$(field "${UI[0]}" two_legged)" -ge 2 ] || fail "the two raptors were not drawn on two legs: ${UI[0]}"
[ "$(field "${UI[0]}" rider_tails)" -ge 2 ] || fail "their riders' tails were not drawn on bones: ${UI[0]}"
[ "$(field "${UI[0]}" beast_riders)" -ge 2 ] || fail "their riders were not drawn on bones: ${UI[0]}"
[ "$(field "${UI[1]}" beast_blows)" -gt 0 ] || fail "no raptor was drawn striking on its bones: ${UI[1]}"
[ "$(field "${UI[1]}" rider_blows)" -gt 0 ] || fail "no rider was drawn striking from its raptor: ${UI[1]}"
[ "$(grep -c '^Saved screenshot' "$LOG")" -eq 1 ] || fail "missing screenshots"

# The paces: two and a half seconds at each of a fifth, 45%, 70% and all of the lab's speed (8 blocks a second, its
# own), then round again. The raptor stands on level ground near the focus turned to face east, seen side-on.
run() {  # run LOG STEPS [EXTRA ARGS]
  xvfb-run -a -s "-screen 0 1600x900x24" \
    godot --path game --rendering-driver opengl3 -- --hud=off --plants=off --world=512x64x512 --units=0 --focus=100,276 \
      --lab=paces:raptor_rider --lab-speed=8 --lab-turn=90 ${3:-} --input="$2" 2>&1 \
    | grep -E "^(UI|Saved|Screenshot|Input script)" | tee "$1"
  ! grep -q '^Input script' "$1" || fail "a scripted step failed: $(grep '^Input script' "$1")"
}
STEPS="
wait 20
lab 0 10 3
ticks 4
print
ticks 60
shot $OUT/ui-raptor-walk.png
ticks 100
shot $OUT/ui-raptor-run.png
ticks 60
print
"
LOG2="$OUT/ui-raptor-paces.log"
run "$LOG2" "$STEPS"
mapfile -t UI < <(grep '^UI ' "$LOG2")
[ "${#UI[@]}" -eq 2 ] || fail "expected 2 UI lines from the paces, got ${#UI[@]}"
[ "$(field "${UI[0]}" two_legged)" = "1" ] || fail "the raptor was not drawn on two legs: ${UI[0]}"
[ "$(field "${UI[1]}" two_leg_walks)" -gt "$(field "${UI[0]}" two_leg_walks)" ] || fail "the raptor was not drawn walking: ${UI[1]}"
[ "$(field "${UI[1]}" two_leg_runs)" -gt "$(field "${UI[0]}" two_leg_runs)" ] || fail "the raptor was not drawn running: ${UI[1]}"
for gait in walks trots canters gallops; do
  [ "$(field "${UI[1]}" beast_$gait)" = "0" ] || fail "the raptor was drawn at a gait on four legs ($gait): ${UI[1]}"
done
[ "$(field "${UI[1]}" beast_falls)" = "0" ] || fail "the raptor was drawn falling dead in the paces: ${UI[1]}"
[ "$(grep -c '^Saved screenshot' "$LOG2")" -eq 2 ] || fail "missing screenshots"

# With --beasts=off no beast is on bones: the raptor and its rider in one piece, as before.
STEPS="
wait 20
lab 0 10 3
ticks 40
print
shot $OUT/ui-raptor-off.png
"
LOG3="$OUT/ui-raptor-off.log"
run "$LOG3" "$STEPS" --beasts=off
mapfile -t UI < <(grep '^UI ' "$LOG3")
[ "${#UI[@]}" -eq 1 ] || fail "expected 1 UI line with --beasts=off, got ${#UI[@]}"
[ "$(field "${UI[0]}" beasts)" = "0" ] || fail "a beast was drawn on bones with --beasts=off: ${UI[0]}"
[ "$(field "${UI[0]}" two_legged)" = "0" ] || fail "the raptor was drawn on two legs with --beasts=off: ${UI[0]}"
[ "$(grep -c '^Saved screenshot' "$LOG3")" -eq 1 ] || fail "missing screenshots"
echo "UI raptor screenshot test OK: $OUT"
