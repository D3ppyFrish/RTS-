#!/usr/bin/env bash
# Scripted-input screenshot test for the biggest beasts on their bones: the war mammoth and the swamp leviathan, which
# carry a howdah and a cabin with their crews (told from the beast by scripts/rig-beast.py's load hint and carried in
# one piece), the brood mother, who drags herself along on two great arms (a crawler with two legs: the bunch hint
# of scripts/rig-crawler.py), and the cave crawler on its twenty legs (the most bones a crawler has).
# The four are put through everything in turn in a row (--lab=reel): standing, walking, blows, a flinch and their
# death. The mammoth and the leviathan must be on a beast's bones and the other two on a crawler's, with their legs
# counted, and the frames one was drawn walking, striking and going over dead are counted, with those the leviathan
# walked as a lizard does, its back bending from side to side. Then, with --beasts=off and --crawlers=off, all four
# are drawn in one piece as before. Saves PNGs to OUT_DIR and fails if the UI state is not as expected.
# Usage: scripts/ui-bigbeasts-screenshots.sh [OUT_DIR]
set -euo pipefail
OUT="$(realpath -m "${1:-screenshots/bigbeasts}")"
mkdir -p "$OUT"
cd "$(dirname "$0")/.."
dotnet build game/Game.csproj -v q -nologo >/dev/null
[ -d game/.godot ] || godot --headless --path game --import >/dev/null 2>&1 || true

fail() { echo "UI big beasts test failed: $1" >&2; exit 1; }
field() { [[ "$1" =~ (^| )$2=([^ ]+) ]] && echo "${BASH_REMATCH[2]}"; }

# The lab's row stands on open ground near the focus, seven columns from one to the next and turned half away, so a
# camera at yaw 0 sees each from its side and its front. So long a row finds no ground that is level all along it:
# the lab stands it where the ground is within a block or two of level and no tree stands between it and the camera.
# A round of the reel is 12 seconds: standing, walking, four blows, two flinches, rearing over its kill, and its
# death. The brood mother has two legs and the cave crawler twenty.
FOUR=war_mammoth,swamp_leviathan,brood_mother,cave_crawler
STEPS="
wait 20
lab 0 20 11 1.5 1.2
ticks 60
print
shot $OUT/ui-bigbeasts-reel-1.png
ticks 200
print
shot $OUT/ui-bigbeasts-reel-2.png
"
LOG="$OUT/ui-bigbeasts.log"
xvfb-run -a -s "-screen 0 1600x900x24" \
  godot --path game --rendering-driver opengl3 -- --hud=off --plants=off --world=512x64x512 --units=0 --focus=100,276 \
    --lab=reel:$FOUR --lab-gap=7 --lab-turn=55 --input="$STEPS" 2>&1 \
  | grep -E "^(UI|Saved|Screenshot|Input script|Lab)" | tee "$LOG"

! grep -q '^Input script' "$LOG" || fail "a scripted step failed: $(grep '^Input script' "$LOG")"
grep -Eq '^Lab: 4 models, reel, .* on ground for 32 of 32 columns' "$LOG" || fail "the lab found no open ground as wide as the row: $(grep '^Lab:' "$LOG")"
mapfile -t UI < <(grep '^UI ' "$LOG")
[ "${#UI[@]}" -eq 2 ] || fail "expected 2 UI lines from the reel, got ${#UI[@]}"
[ "$(field "${UI[0]}" beasts)" = "2" ] || fail "the mammoth and the leviathan were not drawn on a beast's bones: ${UI[0]}"
[ "$(field "${UI[0]}" beast_riders)" = "0" ] || fail "a crew in its howdah was taken for a rider: ${UI[0]}"
[ "$(field "${UI[0]}" crawlers)" = "2" ] || fail "the brood mother and the cave crawler were not drawn on a crawler's bones: ${UI[0]}"
[ "$(field "${UI[0]}" crawler_legs)" = "22" ] || fail "expected 22 legs between the brood mother and the cave crawler: ${UI[0]}"
[ "$(field "${UI[0]}" crawler_steps)" -gt 0 ] || fail "neither crawler was drawn walking on its legs: ${UI[0]}"
walked=0
for gait in walks trots canters gallops; do walked=$((walked + $(field "${UI[0]}" beast_$gait))); done
[ "$walked" -gt 0 ] || fail "neither beast was drawn walking on its legs: ${UI[0]}"
[ "$(field "${UI[0]}" beast_waddles)" -gt 0 ] || fail "the leviathan was not drawn walking as a lizard does: ${UI[0]}"
[ "$(field "${UI[1]}" beast_blows)" -gt 0 ] || fail "neither beast was drawn striking: ${UI[1]}"
[ "$(field "${UI[1]}" beast_falls)" -gt 0 ] || fail "neither beast was drawn falling dead: ${UI[1]}"
[ "$(field "${UI[1]}" crawler_blows)" -gt 0 ] || fail "neither crawler was drawn striking: ${UI[1]}"
[ "$(field "${UI[1]}" crawler_falls)" -gt 0 ] || fail "neither crawler was drawn going over dead: ${UI[1]}"
[ "$(grep -c '^Saved screenshot' "$LOG")" -eq 2 ] || fail "missing screenshots"

# With --beasts=off and --crawlers=off none is given its bones: each is drawn in one piece, as before.
STEPS="
wait 20
lab 0 20 11 1.5 1.2
ticks 20
print
shot $OUT/ui-bigbeasts-off.png
"
LOG2="$OUT/ui-bigbeasts-off.log"
xvfb-run -a -s "-screen 0 1600x900x24" \
  godot --path game --rendering-driver opengl3 -- --hud=off --plants=off --world=512x64x512 --units=0 --focus=100,276 --beasts=off --crawlers=off \
    --lab=reel:$FOUR --lab-gap=7 --lab-turn=55 --input="$STEPS" 2>&1 \
  | grep -E "^(UI|Saved|Screenshot|Input script|Lab)" | tee "$LOG2"

! grep -q '^Input script' "$LOG2" || fail "a scripted step failed: $(grep '^Input script' "$LOG2")"
mapfile -t UI < <(grep '^UI ' "$LOG2")
[ "${#UI[@]}" -eq 1 ] || fail "expected 1 UI line with the bones off, got ${#UI[@]}"
[ "$(field "${UI[0]}" beasts)" = "0" ] || fail "a beast was drawn on its bones with --beasts=off: ${UI[0]}"
[ "$(field "${UI[0]}" crawlers)" = "0" ] || fail "a crawler was drawn on its bones with --crawlers=off: ${UI[0]}"
[ "$(grep -c '^Saved screenshot' "$LOG2")" -eq 1 ] || fail "missing screenshots"
echo "UI big beasts screenshot test OK: $OUT"
