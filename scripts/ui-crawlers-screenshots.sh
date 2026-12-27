#!/usr/bin/env bash
# Scripted-input screenshot test for how those on many legs move (Detail/DetailedUnits.Crawlers.cs,
# Sculpted.Crawlers.cs): the Deepfolk's skitterling, spitter, burrower and brood champion, the giant spider and the
# giant crab.
# First a real fight: one of each of yours set on an enemy spearman a column off (--duels), watched from close by, so
# each is drawn on its own bones with what the match says it is doing: the frames one was drawn in a blow are
# counted. Then the six are put through everything in turn in a row (--lab=reel): standing, walking, blows, a
# flinch and their death, and the frames drawn walking (with the feet on the ground and those swinging forward),
# striking and going over dead are counted. Last, with --crawlers=off, none has bones and each is drawn in one piece
# as before. Saves PNGs to OUT_DIR and fails if the UI state is not as expected.
# Usage: scripts/ui-crawlers-screenshots.sh [OUT_DIR]
set -euo pipefail
OUT="$(realpath -m "${1:-screenshots/crawlers}")"
mkdir -p "$OUT"
cd "$(dirname "$0")/.."
dotnet build game/Game.csproj -v q -nologo >/dev/null
[ -d game/.godot ] || godot --headless --path game --import >/dev/null 2>&1 || true

fail() { echo "UI crawlers test failed: $1" >&2; exit 1; }
field() { [[ "$1" =~ (^| )$2=([^ ]+) ]] && echo "${BASH_REMATCH[2]}"; }

# Seed 1234, the open grass south-east of the west start: the skitterling at 140,404 with its spearman at 141,404,
# the others' pairs four columns south of each other. Each bites, spits, hammers, stabs or pinches every second or so
# for as long as it lives, from the match's first second, and the camera starts close enough for them to be drawn on
# their bones: the frames one was drawn in a blow are counted from the start, so however long the game takes to come
# up there are some by the end.
STEPS="
wait 20
camera 141,414 20 32 10
ticks 6
shot $OUT/ui-crawlers-fight.png
ticks 120
print
"
LOG="$OUT/ui-crawlers.log"
xvfb-run -a -s "-screen 0 1600x900x24" \
  godot --path game --rendering-driver opengl3 -- --hud=off --plants=off --focus=140,404 --duels=skitterling:spearman,spitter:spearman,burrower:spearman,brood_champion:spearman,giant_spider:spearman,giant_crab:spearman --input="$STEPS" 2>&1 \
  | grep -E "^(UI|Saved|Screenshot|Input script)" | tee "$LOG"

! grep -q '^Input script' "$LOG" || fail "a scripted step failed: $(grep '^Input script' "$LOG")"
mapfile -t UI < <(grep '^UI ' "$LOG")
[ "${#UI[@]}" -eq 1 ] || fail "expected 1 UI line, got ${#UI[@]}"
# The six here, and the brood mother and the cave crawler, which ui-bigbeasts-screenshots.sh sees move.
[ "$(field "${UI[0]}" crawler_rigs)" = "8" ] || fail "expected 8 crawler rigs read: ${UI[0]}"
[ "$(field "${UI[0]}" crawler_blows)" -gt 0 ] || fail "none was drawn striking on its bones: ${UI[0]}"
[ "$(grep -c '^Saved screenshot' "$LOG")" -eq 1 ] || fail "missing screenshots"

# The lab's row stands on level ground near the focus, three columns from one to the next and turned half away, so
# a camera at yaw 0 sees each from its side and its front. A round of the reel is 12 seconds: standing, walking,
# four blows, two flinches, rearing over its kill, and its death. The ants have five legs as they are modelled, the
# burrower six, the spider eight and the crab five and its two claws.
STEPS="
wait 20
lab 0 14 7
ticks 60
print
shot $OUT/ui-crawlers-reel-1.png
ticks 200
print
shot $OUT/ui-crawlers-reel-2.png
"
LOG2="$OUT/ui-crawlers-reel.log"
xvfb-run -a -s "-screen 0 1600x900x24" \
  godot --path game --rendering-driver opengl3 -- --hud=off --plants=off --world=512x64x512 --units=0 --focus=100,276 \
    --lab=reel:skitterling,spitter,burrower,brood_champion,giant_spider,giant_crab --lab-gap=3 --lab-turn=55 --input="$STEPS" 2>&1 \
  | grep -E "^(UI|Saved|Screenshot|Input script)" | tee "$LOG2"

! grep -q '^Input script' "$LOG2" || fail "a scripted step failed: $(grep '^Input script' "$LOG2")"
mapfile -t UI < <(grep '^UI ' "$LOG2")
[ "${#UI[@]}" -eq 2 ] || fail "expected 2 UI lines from the reel, got ${#UI[@]}"
[ "$(field "${UI[0]}" crawlers)" = "6" ] || fail "the six were not drawn on their bones: ${UI[0]}"
[ "$(field "${UI[0]}" crawler_legs)" = "34" ] || fail "expected 34 legs between the six: ${UI[0]}"
[ "$(field "${UI[0]}" crawler_steps)" -gt 0 ] || fail "none was drawn walking on its legs: ${UI[0]}"
[ "$(field "${UI[0]}" crawler_feet_planted)" -gt 0 ] || fail "no foot was drawn on the ground in a step: ${UI[0]}"
[ "$(field "${UI[0]}" crawler_feet_lifted)" -gt 0 ] || fail "no foot was drawn swinging forward in a step: ${UI[0]}"
[ "$(field "${UI[1]}" crawler_blows)" -gt 0 ] || fail "none was drawn striking in the reel: ${UI[1]}"
[ "$(field "${UI[1]}" crawler_falls)" -gt 0 ] || fail "none was drawn going over dead: ${UI[1]}"
[ "$(grep -c '^Saved screenshot' "$LOG2")" -eq 2 ] || fail "missing screenshots"

# With --crawlers=off none is given its bones: each is drawn in one piece, as before.
STEPS="
wait 20
lab 0 14 7
ticks 20
print
shot $OUT/ui-crawlers-off.png
"
LOG3="$OUT/ui-crawlers-off.log"
xvfb-run -a -s "-screen 0 1600x900x24" \
  godot --path game --rendering-driver opengl3 -- --hud=off --plants=off --world=512x64x512 --units=0 --focus=100,276 --crawlers=off \
    --lab=reel:skitterling,spitter,burrower,brood_champion,giant_spider,giant_crab --lab-gap=3 --lab-turn=55 --input="$STEPS" 2>&1 \
  | grep -E "^(UI|Saved|Screenshot|Input script)" | tee "$LOG3"

! grep -q '^Input script' "$LOG3" || fail "a scripted step failed: $(grep '^Input script' "$LOG3")"
mapfile -t UI < <(grep '^UI ' "$LOG3")
[ "${#UI[@]}" -eq 1 ] || fail "expected 1 UI line with --crawlers=off, got ${#UI[@]}"
[ "$(field "${UI[0]}" crawler_rigs)" = "0" ] || fail "a crawler rig was read with --crawlers=off: ${UI[0]}"
[ "$(field "${UI[0]}" crawlers)" = "0" ] || fail "one was drawn on its bones with --crawlers=off: ${UI[0]}"
[ "$(grep -c '^Saved screenshot' "$LOG3")" -eq 1 ] || fail "missing screenshots"
echo "UI crawlers screenshot test OK: $OUT"
