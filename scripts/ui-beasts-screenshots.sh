#!/usr/bin/env bash
# Scripted-input screenshot test for how four-legged beasts move (Detail/DetailedUnits.Beasts.cs, Sculpted.Beasts.cs),
# the ridden ones and the centaurs too.
# First a real fight: a wolf, a boar and a blight hound of yours, then a lancer, a wolf rider and a centaur lancer,
# each set on an enemy spearman a column off (--duels), watched from close by, so each is drawn on its own bones
# with what the match says it is doing: the frames one was drawn in a blow are counted, and those a rider's mount
# and a centaur were. Then the six beasts with no rider (wolf, boar, deer, shade stalker, blight hound, pack pony),
# a lancer, a wolf rider and a centaur lancer are run through their paces in a row seen side-on
# (--lab=paces): from a slow walk up to a wolf's full speed and back, so that between them they walk, trot, canter
# and gallop, and the frames drawn at each gait are counted. Saves PNGs to OUT_DIR and fails if the UI state is not
# as expected.
# Usage: scripts/ui-beasts-screenshots.sh [OUT_DIR]
set -euo pipefail
OUT="$(realpath -m "${1:-screenshots/beasts}")"
mkdir -p "$OUT"
cd "$(dirname "$0")/.."
dotnet build game/Game.csproj -v q -nologo >/dev/null
[ -d game/.godot ] || godot --headless --path game --import >/dev/null 2>&1 || true

fail() { echo "UI beasts test failed: $1" >&2; exit 1; }
field() { [[ "$1" =~ (^| )$2=([^ ]+) ]] && echo "${BASH_REMATCH[2]}"; }

# Seed 1234, the open grass south-east of the west start: the wolf at 140,404 with its spearman at 141,404, the
# boar's pair four columns south of them, the hound's four more, then the lancer's, the wolf rider's and the centaur
# lancer's. Each bites, gores or strikes every second or so for as long as it lives, from the match's first second,
# and the camera starts close enough for them to be drawn on their bones: the frames one was drawn in a blow are
# counted from the start, so however long the game takes to come up there are some by the end, whichever way the
# lanes go.
STEPS="
wait 20
camera 141,414 20 32 10
ticks 6
shot $OUT/ui-beasts-fight.png
ticks 120
print
"
LOG="$OUT/ui-beasts.log"
xvfb-run -a -s "-screen 0 1600x900x24" \
  godot --path game --rendering-driver opengl3 -- --hud=off --plants=off --focus=140,404 --duels=wolf:spearman,boar:spearman,blight_hound:spearman,lancer:spearman,wolf_rider:spearman,centaur_lancer:spearman --input="$STEPS" 2>&1 \
  | grep -E "^(UI|Saved|Screenshot|Input script)" | tee "$LOG"

! grep -q '^Input script' "$LOG" || fail "a scripted step failed: $(grep '^Input script' "$LOG")"
mapfile -t UI < <(grep '^UI ' "$LOG")
[ "${#UI[@]}" -eq 1 ] || fail "expected 1 UI line, got ${#UI[@]}"
# Ten beasts (the blight brute and the blight horror, which walk on four legs, among them: ui-wings-screenshots.sh
# sees those two move; and the war mammoth and the swamp leviathan under their howdahs: ui-bigbeasts-screenshots.sh
# sees those), eleven with a rider (the Sandwolves' three ride the Settlers' models again), two centaurs, the hydra
# (ui-hydra-heads-screenshots.sh) and the raptor rider, which goes on two legs (ui-raptor-screenshots.sh).
[ "$(field "${UI[0]}" beast_rigs)" = "25" ] || fail "expected 25 beast rigs read: ${UI[0]}"
[ "$(field "${UI[0]}" beast_blows)" -gt 0 ] || fail "no beast was drawn striking on its bones: ${UI[0]}"
[ "$(field "${UI[0]}" rider_blows)" -gt 0 ] || fail "no rider was drawn striking from its mount: ${UI[0]}"
[ "$(field "${UI[0]}" centaur_blows)" -gt 0 ] || fail "no centaur was drawn striking on its bones: ${UI[0]}"
[ "$(grep -c '^Saved screenshot' "$LOG")" -eq 1 ] || fail "missing screenshots"

# The lab's row stands on level ground near the focus, each beast 4.5 columns from the next and turned to face east,
# so a camera at yaw 0 sees them side-on, the riders and the centaur at the end of it. A round of the paces is 10 seconds: two and a half at each of a fifth, 45%,
# 70% and all of the lab's speed (7 blocks a second, a wolf's). At those speeds the wolf and the boar go through all
# four gaits and the long-legged deer the first three.
STEPS="
wait 20
lab 0 10 12
ticks 4
print
ticks 220
print
shot $OUT/ui-beasts-paces.png
"
LOG2="$OUT/ui-beasts-paces.log"
xvfb-run -a -s "-screen 0 1600x900x24" \
  godot --path game --rendering-driver opengl3 -- --hud=off --plants=off --world=512x64x512 --units=0 --focus=100,276 \
    --lab=paces:wolf,boar,deer,shade_stalker,blight_hound,pack_pony,lancer,wolf_rider,centaur_lancer --lab-speed=7 --lab-gap=4.5 --lab-turn=90 --input="$STEPS" 2>&1 \
  | grep -E "^(UI|Saved|Screenshot|Input script)" | tee "$LOG2"

! grep -q '^Input script' "$LOG2" || fail "a scripted step failed: $(grep '^Input script' "$LOG2")"
mapfile -t UI < <(grep '^UI ' "$LOG2")
[ "${#UI[@]}" -eq 2 ] || fail "expected 2 UI lines from the paces, got ${#UI[@]}"
[ "$(field "${UI[0]}" beasts)" -ge 9 ] || fail "the nine beasts were not drawn on their bones: ${UI[0]}"
[ "$(field "${UI[0]}" beast_riders)" -ge 2 ] || fail "the two riders were not drawn on their mounts' bones: ${UI[0]}"
[ "$(field "${UI[0]}" centaurs)" -ge 1 ] || fail "the centaur was not drawn on its bones: ${UI[0]}"
for gait in walks trots canters gallops; do
  [ "$(field "${UI[1]}" beast_$gait)" -gt "$(field "${UI[0]}" beast_$gait)" ] || fail "no beast was drawn at this gait ($gait): ${UI[1]}"
done
[ "$(field "${UI[1]}" beast_falls)" = "0" ] || fail "a beast was drawn falling dead in the paces: ${UI[1]}"
[ "$(grep -c '^Saved screenshot' "$LOG2")" -eq 1 ] || fail "missing screenshots"
echo "UI beasts screenshot test OK: $OUT"
