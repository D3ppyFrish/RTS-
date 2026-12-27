#!/usr/bin/env bash
# Scripted-input screenshot test for a building brought down in a fight, seen close up, in test mode: six of your
# spearmen are sent at an Orc house on the open grass by the start, a well behind it (no torch takes within a well's
# reach, see "Sacking a town" in docs/rules.md: without it their first blow would set the house alight and it would
# burn down, which scripts/ui-sack-screenshots.sh shows). Hacked at from the west it loses blocks (its
# model is drawn without them and smokes from the breaches), then caves in: the roof goes in from the side the
# blows land on and the walls fold in after it, each piece a piece of the house as it stood, with dust and chips
# where it lands, and a heap of broken timbers is left. The fire and smoke it had on it go down with it and on in
# the heap for a while. Saves PNGs to OUT_DIR and fails if the UI state is not as expected.
# scripts/ui-collapse-screenshots.sh checks every way a building comes down.
# Usage: scripts/ui-collapse-detail-screenshots.sh [OUT_DIR]
set -euo pipefail
OUT="$(realpath -m "${1:-screenshots/collapse-detail}")"
mkdir -p "$OUT"
cd "$(dirname "$0")/.."
dotnet build game/Game.csproj -v q -nologo >/dev/null
[ -d game/.godot ] || godot --headless --path game --import >/dev/null 2>&1 || true

fail() { echo "UI collapse detail test failed: $1" >&2; exit 1; }
field() { [[ "$1" =~ (^| )$2=([^ ]+) ]] && echo "${BASH_REMATCH[2]}"; }

# Seed 1234, west start: the meadow south-east of the town hall. The Orcs' house (player 1) at 166..169 x 402..405,
# their well north-east of it, and your spearmen west of it, seen from the south. They are selected and sent at it and the camera goes in close;
# once it has lost 60% of what it can take it is looked at, and then followed down six ticks at a time, each shot
# taken paused.
STEPS="
wait 20
building house 166,402 1
building well 171,398 1
spawn spearman 160,404 6
ticks 5
key f1
key f5
camera 166,404 15 38 13
wait 5
dragworld 156,g,400 164,g,408
wait 2
clickworld 167,g,403 right
camera 167,404 15 38 9
untilcollapse hurt 167,403 60
key space
wait 3
shot $OUT/ui-collapse-damaged.png
print
key space
untilcollapse wreck
key space
wait 3
shot $OUT/ui-collapse-1.png
print
key space
ticks 6
key space
wait 3
shot $OUT/ui-collapse-2.png
key space
ticks 6
key space
wait 3
shot $OUT/ui-collapse-3.png
key space
ticks 6
key space
wait 3
shot $OUT/ui-collapse-4.png
key space
ticks 6
key space
wait 3
shot $OUT/ui-collapse-5.png
key space
ticks 6
key space
wait 3
shot $OUT/ui-collapse-6.png
key space
untilcollapse down
ticks 40
shot $OUT/ui-collapse-rubble.png
print
camera 167,404 200 30 7
wait 5
shot $OUT/ui-collapse-rubble-close.png
"
LOG="$OUT/ui-collapse-detail.log"
xvfb-run -a -s "-screen 0 1600x900x24" \
  godot --path game --rendering-driver opengl3 -- --test-mode --input="$STEPS" 2>&1 | grep -E "^(UI|Saved|Screenshot|Input script)" | tee "$LOG"

! grep -q '^Input script' "$LOG" || fail "a scripted step found nothing to click, or gave up waiting"
mapfile -t UI < <(grep '^UI ' "$LOG")
[ "${#UI[@]}" -eq 3 ] || fail "expected 3 UI lines, got ${#UI[@]}"

# Hacked at: still standing, with blocks gone, drawn as its model without them, smoking from the breaches.
[ "$(field "${UI[0]}" selected)" -eq 6 ] || fail "the six spearmen are not selected: ${UI[0]}"
[ "$(field "${UI[0]}" collapses)" = 0,0,0,0,0,0,0 ] || fail "the house fell too soon: ${UI[0]}"
[ "$(field "${UI[0]}" wrecks)" -eq 0 ] || fail "the house is coming down already: ${UI[0]}"
[ "$(field "${UI[0]}" torches_lit)" -eq 0 ] || fail "a torch was put to the house in the well's reach: ${UI[0]}"
[ "$(field "${UI[0]}" broken_models)" -ge 1 ] || fail "the damaged house is not drawn as its model with blocks gone: ${UI[0]}"
[ "$(field "${UI[0]}" building_smokes)" -ge 1 ] || fail "no smoke from the damaged house: ${UI[0]}"

# Hacked down: it caves in (the second of the ways a building falls in collapses=), as a wreck coming down in pieces.
[ "$(field "${UI[1]}" collapses)" = 0,1,0,0,0,0,0 ] || fail "the house did not cave in: ${UI[1]}"
[ "$(field "${UI[1]}" wrecks)" -eq 1 ] || fail "the house is not coming down in pieces: ${UI[1]}"
# The fire it had on it is not put out by its fall: it goes on in the wreck.
[ "$(field "${UI[1]}" fires_carried)" -eq 1 ] || fail "the house's fire did not go on into its wreck: ${UI[1]}"
[ "$(field "${UI[1]}" blazes)" -ge 1 ] || fail "nothing burns or smokes on the house as it comes down: ${UI[1]}"

# Down: a heap, every landing drawn.
[ "$(field "${UI[2]}" collapses)" = 0,1,0,0,0,0,0 ] || fail "something else fell: ${UI[2]}"
[ "$(field "${UI[2]}" wrecks)" -eq 0 ] || fail "the house is still coming down: ${UI[2]}"
[ "$(field "${UI[2]}" falling)" -eq 0 ] || fail "pieces are still falling: ${UI[2]}"
[ "$(field "${UI[2]}" going_over)" -eq 0 ] || fail "a wall is still folding in: ${UI[2]}"
[ "$(field "${UI[2]}" falls)" -eq 1 ] || fail "the fall was not drawn: ${UI[2]}"
[ "$(field "${UI[2]}" thuds)" -ge 4 ] || fail "few landings drawn as the house came down: ${UI[2]}"
[ "$(field "${UI[2]}" tips)" -ge 1 ] || fail "no wall drawn folding in: ${UI[2]}"
# Two seconds after the last of it landed, smoke still rises from the heap, thinning.
[ "$(field "${UI[2]}" building_smokes)" -ge 1 ] || fail "no smoke left over the heap: ${UI[2]}"
[ "$(field "${UI[2]}" skin_pieces)" -ge 1 ] || fail "its pieces were not drawn as pieces of its model: ${UI[2]}"
# What stood of it was changed where it was drawn as each block went, its model not made again each time.
[ "$(field "${UI[2]}" model_updates)" -ge 1 ] || fail "what stood of the house was not changed in place as it came down: ${UI[2]}"
[ "$(field "${UI[2]}" model_boxes)" -le 8 ] || fail "the house's model was made again and again as it came down: ${UI[2]}"
[ "$(grep -c '^Saved screenshot' "$LOG")" -eq 9 ] || fail "missing screenshots"
echo "UI collapse detail screenshot test OK: $OUT"
