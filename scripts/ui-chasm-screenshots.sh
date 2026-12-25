#!/usr/bin/env bash
# Scripted-input screenshot test for the Chasm spell: your army (--battle) is box-selected, the Chasm tool
# (Shift+Z) is drawn as a line under the enemy's ranks, and its three mages walk into reach and open the ground
# there together, three columns wide. The enemy soldiers standing on it fall in, and the ground closes and lifts
# them out when its time is up. The ground is drawn moving (SpellRenderer.cs): it caves in along the crack with
# the soldiers on it and comes up again under them, with a picture of each on its way. Saves PNGs to OUT_DIR and
# fails if the UI state is not as expected.
# Usage: scripts/ui-chasm-screenshots.sh [OUT_DIR]
set -euo pipefail
OUT="$(realpath -m "${1:-screenshots/chasm}")"
mkdir -p "$OUT"
cd "$(dirname "$0")/.."
dotnet build game/Game.csproj -v q -nologo >/dev/null
[ -d game/.godot ] || godot --headless --path game --import >/dev/null 2>&1 || true

# Seed 1234, west of the map centre (the centre is the gloom forest): open ground. With --battle=16 your army stands in two ranks
# at x 253..254, z 409..423, the enemy's at x 266..267 (they stand their ground until something comes near).
# The chasm runs north to south at x 266 (three wide: x 265..267), under both enemy ranks; the mages walk a
# block or two to have it in reach.
STEPS="
wait 20
camera 260,416 300 50 20
wait 5
dragworld 248,g,406 257,g,427
wait 2
print
key shift+z
wait 2
mouseworld 266,g,412
down here
mouseworld 266,g,419
wait 3
print
shot $OUT/ui-chasm-drag.png
up here
camera 266,416 250 35 16
untilspell open
print
shot $OUT/ui-chasm-opening.png
ticks 80
print
shot $OUT/ui-chasm-open.png
untilspell close
shot $OUT/ui-chasm-closing.png
ticks 60
print
shot $OUT/ui-chasm-closed.png
"
LOG="$OUT/ui-chasm.log"
xvfb-run -a -s "-screen 0 1600x900x24" \
  godot --path game --rendering-driver opengl3 -- --trees=1 --focus=260,416 --battle=16 --input="$STEPS" 2>&1 | grep -E "^(UI|Saved|Screenshot|Input script)" | tee "$LOG"

fail() { echo "UI chasm test failed: $1" >&2; exit 1; }
field() { [[ "$1" =~ (^| )$2=([^ ]+) ]] && echo "${BASH_REMATCH[2]}"; }
! grep -q '^Input script' "$LOG" || fail "a scripted step failed: $(grep '^Input script' "$LOG")"
mapfile -t UI < <(grep '^UI ' "$LOG")
[ "${#UI[@]}" -eq 5 ] || fail "expected 5 UI lines, got ${#UI[@]}"
# The army is selected, with mages among it that can open chasms.
[ "$(field "${UI[0]}" chasm_casters)" -ge 2 ] && [ "$(field "${UI[0]}" caster_ready)" -eq 1 ] || fail "no ready mages selected: ${UI[0]}"
# Dragging the tool previews the line's 8 columns, three wide for three mages; nothing has opened yet.
[ "$(field "${UI[1]}" tool)" = Chasm ] || fail "the Chasm tool is not on: ${UI[1]}"
[ "$(field "${UI[1]}" wall_preview)" -eq 24 ] || fail "the preview does not show the line: ${UI[1]}"
[ "$(field "${UI[1]}" chasms)" -eq 0 ] || fail "the ground opened before letting go: ${UI[1]}"
# Letting go opens the chasm once the mages have it in reach, enemy soldiers fall in, and the tool is put away.
# It is drawn caving in: a piece of the ground as it lay made for it and moving (the low-poly ground only: not with
# RTS_ARGS=--terrain=voxel or blocks), its mages found.
PIECES=1
[[ "${RTS_ARGS:-}" != *--terrain=* || "${RTS_ARGS:-}" == *--terrain=lowpoly* ]] || PIECES=0
[ "$(field "${UI[2]}" chasms)" -eq 1 ] && [ "$(field "${UI[2]}" chasm_open)" -ge 60 ] || fail "the chasm did not open: ${UI[2]}"
[ "$(field "${UI[2]}" chasm_opens)" -eq 1 ] && [ "$(field "${UI[2]}" spell_pieces)" -eq $PIECES ] && [ "$(field "${UI[2]}" spell_moving)" -eq $PIECES ] || fail "the chasm is not drawn opening: ${UI[2]}"
[ "$(field "${UI[2]}" spell_casts)" -ge 1 ] || fail "the chasm's casters were not found: ${UI[2]}"
# Four seconds on it lies open: the piece is gone, and its light, dust and stones were drawn.
[ "$(field "${UI[3]}" in_chasm)" -ge 4 ] || fail "nobody fell in: ${UI[3]}"
[ "$(field "${UI[3]}" tool)" = Select ] || fail "the tool stayed on: ${UI[3]}"
[ "$(field "${UI[3]}" spell_moving)" -eq 0 ] || fail "the fallen ground is still drawn: ${UI[3]}"
[ "$(field "${UI[3]}" conjured)" -ge 1 ] || fail "no mage was drawn casting: ${UI[3]}"
[ "$(field "${UI[3]}" spell_effects)" -ge 1 ] || fail "the chasm opened without its light and dust: ${UI[3]}"
# The ground closes when its time is up, drawn coming up again, and is handed back to the chunks.
[ "$(field "${UI[4]}" chasms)" -eq 0 ] && [ "$(field "${UI[4]}" in_chasm)" -eq 0 ] || fail "the chasm did not close: ${UI[4]}"
[ "$(field "${UI[4]}" chasm_closes)" -eq 1 ] && [ "$(field "${UI[4]}" spell_pieces)" -eq $((2 * PIECES)) ] || fail "the chasm is not drawn closing: ${UI[4]}"
[ "$(field "${UI[4]}" spell_moving)" -eq 0 ] && [ "$(field "${UI[4]}" spell_veiled)" -eq 0 ] || fail "the closed ground was not handed back to the chunks: ${UI[4]}"
[ "$(grep -c '^Saved screenshot' "$LOG")" -eq 5 ] || fail "missing screenshots"
echo "UI chasm screenshot test OK: $OUT"
