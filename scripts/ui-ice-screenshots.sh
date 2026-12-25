#!/usr/bin/env bash
# Scripted-input screenshot test for the Ice Bridge: your army (--battle) stands on the west bank of the river,
# the enemy's on the east bank. The army is box-selected, the Ice Bridge tool (Shift+') is drawn from bank to
# bank and a mage freezes a level way of ice across. The army crosses it to fight, the ice cracks in its last
# seconds and then melts, dropping whoever is still on it into the river. The ice is drawn coming and going
# (SpellRenderer.cs): the freeze runs across the water from the mages' bank, and the thaw breaks the ice into floes
# that tip and go under, with a picture of each on its way. Saves PNGs to OUT_DIR and fails if the UI state is not
# as expected.
# Usage: scripts/ui-ice-screenshots.sh [OUT_DIR]
set -euo pipefail
OUT="$(realpath -m "${1:-screenshots/ice}")"
mkdir -p "$OUT"
cd "$(dirname "$0")/.."
dotnet build game/Game.csproj -v q -nologo >/dev/null
[ -d game/.godot ] || godot --headless --path game --import >/dev/null 2>&1 || true

# Seed 1234: at row z 342 the river runs from x 407 to 419, two blocks deep, between sand ledges (x 406 and
# 420) and flat ground where units stand at level 19 (x 405 and x 421). With --battle=16 at x 413 each army
# stands on its own bank, those that would be in the water a column further out. The ice is drawn from x 405
# to 421: 15 columns need it (x 406 to 420). The army's three mages freeze it together (group spells, issue
# #39): seven wide, 103 columns where the ground is lower than the deck.
STEPS="
wait 20
camera 413,342 0 55 30
wait 5
dragworld 401,g,333 409,g,351
wait 2
print
key shift+apostrophe
wait 2
mouseworld 405,g,342
down here
mouseworld 421,g,342
wait 3
print
shot $OUT/ui-ice-drag.png
up here
untilspell freeze
ticks 5
print
shot $OUT/ui-ice-forming.png
ticks 40
shot $OUT/ui-ice-frozen.png
clickworld 430,g,342 right
ticks 100
camera 413,342 230 40 22
wait 5
shot $OUT/ui-ice-crossing.png
ticks 340
print
camera 413,342 300 55 14
wait 5
shot $OUT/ui-ice-cracking.png
untilspell thaw
ticks 8
print
shot $OUT/ui-ice-breaking.png
ticks 80
print
camera 413,342 300 50 26
wait 5
shot $OUT/ui-ice-melted.png
"
LOG="$OUT/ui-ice.log"
xvfb-run -a -s "-screen 0 1600x900x24" \
  godot --path game --rendering-driver opengl3 -- --focus=413,342 --battle=16 --input="$STEPS" 2>&1 | grep -E "^(UI|Saved|Screenshot|Input script)" | tee "$LOG"

fail() { echo "UI ice test failed: $1" >&2; exit 1; }
field() { [[ "$1" =~ (^| )$2=([^ ]+) ]] && echo "${BASH_REMATCH[2]}"; }
! grep -q '^Input script' "$LOG" || fail "a scripted step failed: $(grep '^Input script' "$LOG")"
mapfile -t UI < <(grep '^UI ' "$LOG")
[ "${#UI[@]}" -eq 6 ] || fail "expected 6 UI lines, got ${#UI[@]}"
# The army is selected, with mages among it that can freeze water, ready.
[ "$(field "${UI[0]}" own)" -ge 12 ] || fail "the army is not selected: ${UI[0]}"
[ "$(field "${UI[0]}" ice_casters)" -ge 2 ] && [ "$(field "${UI[0]}" caster_ready)" -eq 1 ] || fail "no ready mages selected: ${UI[0]}"
# Dragging the tool from bank to bank previews 15 columns of ice, seven wide; nothing is frozen yet.
[ "$(field "${UI[1]}" tool)" = IceBridge ] || fail "the Ice Bridge tool is not on: ${UI[1]}"
[ "$(field "${UI[1]}" wall_preview)" -eq 103 ] || fail "the preview does not span the river: ${UI[1]}"
[ "$(field "${UI[1]}" ice_bridges)" -eq 0 ] || fail "ice formed before letting go: ${UI[1]}"
# Letting go freezes the way across, and the tool is put away.
[ "$(field "${UI[2]}" ice_bridges)" -eq 1 ] && [ "$(field "${UI[2]}" ice_blocks)" -eq 103 ] || fail "the ice did not form: ${UI[2]}"
[ "$(field "${UI[2]}" tool)" = Select ] || fail "the tool stayed on: ${UI[2]}"
# It is drawn freezing across: a piece of the ice made for it and coming up out of the water (the low-poly ground
# only: not with RTS_ARGS=--terrain=voxel or blocks).
PIECES=1
[[ "${RTS_ARGS:-}" != *--terrain=* || "${RTS_ARGS:-}" == *--terrain=lowpoly* ]] || PIECES=0
[ "$(field "${UI[2]}" ice_forms)" -eq 1 ] && [ "$(field "${UI[2]}" spell_pieces)" -eq $PIECES ] && [ "$(field "${UI[2]}" spell_moving)" -eq $PIECES ] || fail "the ice is not drawn forming: ${UI[2]}"
# In its last seconds it cracks; by then the ice that formed has long been handed back to the chunks, its mages
# were drawn casting, and it came with its light and mist.
[ "$(field "${UI[3]}" ice_bridges)" -eq 1 ] && [ "$(field "${UI[3]}" ice_cracking)" -eq 1 ] || fail "the ice is not cracking: ${UI[3]}"
[ "$(field "${UI[3]}" spell_moving)" -eq 0 ] && [ "$(field "${UI[3]}" spell_veiled)" -eq 0 ] || fail "the formed ice was not handed back to the chunks: ${UI[3]}"
[ "$(field "${UI[3]}" conjured)" -ge 1 ] || fail "no mage was drawn casting: ${UI[3]}"
[ "$(field "${UI[3]}" spell_effects)" -ge 1 ] || fail "the ice formed without its light and mist: ${UI[3]}"
# Then it melts, drawn breaking up into floes that go under, and nothing of it is left.
[ "$(field "${UI[4]}" ice_bridges)" -eq 0 ] && [ "$(field "${UI[4]}" ice_thaws)" -eq 1 ] || fail "the ice did not thaw: ${UI[4]}"
[ "$(field "${UI[4]}" spell_pieces)" -eq $((2 * PIECES)) ] && [ "$(field "${UI[4]}" spell_moving)" -eq $PIECES ] || fail "the ice is not drawn breaking up: ${UI[4]}"
[ "$(field "${UI[5]}" ice_bridges)" -eq 0 ] && [ "$(field "${UI[5]}" ice_blocks)" -eq 0 ] || fail "the ice did not melt: ${UI[5]}"
[ "$(field "${UI[5]}" spell_moving)" -eq 0 ] && [ "$(field "${UI[5]}" spell_veiled)" -eq 0 ] || fail "the floes are still drawn: ${UI[5]}"
[ "$(field "${UI[5]}" spell_effects)" -ge 2 ] || fail "the ice broke up without its spray and mist: ${UI[5]}"
[ "$(grep -c '^Saved screenshot' "$LOG")" -eq 7 ] || fail "missing screenshots"
echo "UI ice screenshot test OK: $OUT"
