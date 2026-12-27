#!/usr/bin/env bash
# Scripted-input screenshot test for wings on the back (Detail/DetailedUnits.Wings.cs; the backwings hint of
# scripts/rig-lowpoly.py) and for the big monsters given bones along with them.
# First the Fey with wings (the sprite, wisp, thorn knight, enchanter and their own worker, healer and sapper) are
# put through everything in turn in a row (--lab=reel): standing, walking, blows, a flinch and their death. All
# seven must be on the bones of their rig files, every one drawn with its wings on bones of their own, and the
# beats of their wings are counted. Then, with --wings=off, the same row holds its wings as the models have them:
# none is counted. Last the stone giant, dusk warden, bog horror and treant (rigged as people) and the blight brute
# and blight horror (rigged as four-legged beasts) go through the same reel: the four on their rig files' bones, the
# two on a beast's, with a blow and a death drawn. Saves PNGs to OUT_DIR and fails if the UI state is not as expected.
# Usage: scripts/ui-wings-screenshots.sh [OUT_DIR]
set -euo pipefail
OUT="$(realpath -m "${1:-screenshots/wings}")"
mkdir -p "$OUT"
cd "$(dirname "$0")/.."
dotnet build game/Game.csproj -v q -nologo >/dev/null
[ -d game/.godot ] || godot --headless --path game --import >/dev/null 2>&1 || true

fail() { echo "UI wings test failed: $1" >&2; exit 1; }
field() { [[ "$1" =~ (^| )$2=([^ ]+) ]] && echo "${BASH_REMATCH[2]}"; }

# The lab's row stands on level ground near the focus, two columns from one to the next and turned half away, so a
# camera at yaw 0 sees each from its side and its front, wings and all. A round of the reel is 12 seconds; the wings
# beat seven and a half times a second on the move and fan slowly as they stand, the wisp's (which has no legs, and
# is held up by them) two and a half times a second all the time.
FEY=sprite,wisp,thorn_knight,enchanter,fey/worker,fey/healer,fey/sapper
STEPS="
wait 20
lab 0 14 6
ticks 60
print
shot $OUT/ui-wings-reel-1.png
ticks 200
print
shot $OUT/ui-wings-reel-2.png
"
LOG="$OUT/ui-wings.log"
xvfb-run -a -s "-screen 0 1600x900x24" \
  godot --path game --rendering-driver opengl3 -- --hud=off --plants=off --world=512x64x512 --units=0 --focus=100,276 \
    --lab=reel:$FEY --lab-gap=2 --lab-turn=55 --input="$STEPS" 2>&1 \
  | grep -E "^(UI|Saved|Screenshot|Input script|Lab)" | tee "$LOG"

! grep -q '^Input script' "$LOG" || fail "a scripted step failed: $(grep '^Input script' "$LOG")"
grep -q "^Lab on bones: $FEY\$" "$LOG" || fail "not every winged Fey is on bones: $(grep '^Lab on bones' "$LOG")"
mapfile -t UI < <(grep '^UI ' "$LOG")
[ "${#UI[@]}" -eq 2 ] || fail "expected 2 UI lines from the reel, got ${#UI[@]}"
[ "$(field "${UI[0]}" winged)" = "7" ] || fail "the seven were not drawn with their wings on bones: ${UI[0]}"
[ "$(field "${UI[0]}" wing_beats)" -gt 0 ] || fail "no wing was drawn beating: ${UI[0]}"
[ "$(field "${UI[1]}" wing_beats)" -gt "$(field "${UI[0]}" wing_beats)" ] || fail "the wings stopped beating: ${UI[1]}"
[ "$(grep -c '^Saved screenshot' "$LOG")" -eq 2 ] || fail "missing screenshots"

# With --wings=off the wings are held as the models have them: none is moved, none is counted.
STEPS="
wait 20
lab 0 14 6
ticks 60
print
shot $OUT/ui-wings-off.png
"
LOG2="$OUT/ui-wings-off.log"
xvfb-run -a -s "-screen 0 1600x900x24" \
  godot --path game --rendering-driver opengl3 -- --hud=off --plants=off --world=512x64x512 --units=0 --focus=100,276 --wings=off \
    --lab=reel:$FEY --lab-gap=2 --lab-turn=55 --input="$STEPS" 2>&1 \
  | grep -E "^(UI|Saved|Screenshot|Input script|Lab)" | tee "$LOG2"

! grep -q '^Input script' "$LOG2" || fail "a scripted step failed: $(grep '^Input script' "$LOG2")"
mapfile -t UI < <(grep '^UI ' "$LOG2")
[ "${#UI[@]}" -eq 1 ] || fail "expected 1 UI line with --wings=off, got ${#UI[@]}"
[ "$(field "${UI[0]}" winged)" = "0" ] || fail "a wing was moved with --wings=off: ${UI[0]}"
[ "$(field "${UI[0]}" wing_beats)" = "0" ] || fail "a wing beat with --wings=off: ${UI[0]}"
[ "$(grep -c '^Saved screenshot' "$LOG2")" -eq 1 ] || fail "missing screenshots"

# The big monsters, five columns from one to the next and seen from the front and a little to one side: the four that
# stand like people on the bones of their rig files, the blight brute and the blight horror, which walk on four legs,
# on a beast's.
PEOPLE=stone_giant,dusk_warden,bog_horror,treant
STEPS="
wait 20
lab 35 12 14 2.5 1.4
ticks 60
print
shot $OUT/ui-wings-monsters-1.png
ticks 200
print
shot $OUT/ui-wings-monsters-2.png
"
LOG3="$OUT/ui-wings-monsters.log"
xvfb-run -a -s "-screen 0 1600x900x24" \
  godot --path game --rendering-driver opengl3 -- --hud=off --plants=off --world=512x64x512 --units=0 --focus=100,276 \
    --lab=reel:$PEOPLE,blight_brute,blight_horror --lab-gap=5 --input="$STEPS" 2>&1 \
  | grep -E "^(UI|Saved|Screenshot|Input script|Lab)" | tee "$LOG3"

! grep -q '^Input script' "$LOG3" || fail "a scripted step failed: $(grep '^Input script' "$LOG3")"
grep -q "^Lab on bones: $PEOPLE\$" "$LOG3" || fail "not every monster that stands like a person is on bones: $(grep '^Lab on bones' "$LOG3")"
mapfile -t UI < <(grep '^UI ' "$LOG3")
[ "${#UI[@]}" -eq 2 ] || fail "expected 2 UI lines from the monsters' reel, got ${#UI[@]}"
[ "$(field "${UI[0]}" beasts)" = "2" ] || fail "the blight brute and horror were not drawn on a beast's bones: ${UI[0]}"
[ "$(field "${UI[0]}" winged)" = "0" ] || fail "a monster without wings was drawn with some: ${UI[0]}"
[ "$(field "${UI[1]}" beast_blows)" -gt 0 ] || fail "neither blight beast was drawn striking: ${UI[1]}"
[ "$(field "${UI[1]}" beast_falls)" -gt 0 ] || fail "neither blight beast was drawn falling dead: ${UI[1]}"
[ "$(grep -c '^Saved screenshot' "$LOG3")" -eq 2 ] || fail "missing screenshots"
echo "UI wings screenshot test OK: $OUT"
