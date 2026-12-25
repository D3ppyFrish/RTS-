#!/usr/bin/env bash
# Scripted-input screenshot test for terrain magic: your army (--battle) is box-selected, the Earth Wall tool
# (Shift+Y) is drawn as a line between the two armies and its three mages raise a wall of earth along it
# together, three columns thick (group spells, issue #39). A second line draws nothing while they all wait, and
# the wall crumbles back into the ground when its time is up. The ground is drawn moving (SpellRenderer.cs): the
# wall heaves up along its line and slumps back down, with a picture of each on its way, and the mages are drawn
# casting it. Saves PNGs to OUT_DIR and fails if the UI state is not as expected.
# Usage: scripts/ui-spell-screenshots.sh [OUT_DIR]
set -euo pipefail
OUT="$(realpath -m "${1:-screenshots/spells}")"
mkdir -p "$OUT"
cd "$(dirname "$0")/.."
dotnet build game/Game.csproj -v q -nologo >/dev/null
[ -d game/.godot ] || godot --headless --path game --import >/dev/null 2>&1 || true

# Seed 1234, west of the map centre (the centre is the gloom forest): open ground. With --battle=16 your army stands in two ranks
# at x 253..254, z 409..423, the enemy's at x 266..267 (they stand their ground until something comes near).
# The wall runs north to south at x 260 (three thick: x 259..261), well within a mage's reach; the second line at x 262
# raises nothing while every mage waits.
# The first, smaller trees (--trees=1): the steps click at places the bigger trees now stand on.
STEPS="
wait 20
camera 260,416 300 50 20
wait 5
dragworld 248,g,406 257,g,427
wait 2
print
key shift+y
wait 2
mouseworld 260,g,412
down here
mouseworld 260,g,419
wait 3
print
shot $OUT/ui-earth-wall-drag.png
up here
ticks 4
print
shot $OUT/ui-earth-wall-rising.png
ticks 50
print
shot $OUT/ui-earth-wall-raised.png
key shift+y
wait 2
dragworld 262,g,411 262,g,420
ticks 4
print
camera 260,416 210 40 22
wait 5
shot $OUT/ui-earth-wall-behind.png
untilspell fall
shot $OUT/ui-earth-wall-crumbling.png
ticks 50
print
camera 260,416 300 50 26
wait 5
shot $OUT/ui-earth-wall-crumbled.png
"
LOG="$OUT/ui-spell.log"
xvfb-run -a -s "-screen 0 1600x900x24" \
  godot --path game --rendering-driver opengl3 -- --trees=1 --focus=260,416 --battle=16 --input="$STEPS" 2>&1 | grep -E "^(UI|Saved|Screenshot|Input script)" | tee "$LOG"

fail() { echo "UI spell test failed: $1" >&2; exit 1; }
field() { [[ "$1" =~ (^| )$2=([^ ]+) ]] && echo "${BASH_REMATCH[2]}"; }
! grep -q '^Input script' "$LOG" || fail "a scripted step failed: $(grep '^Input script' "$LOG")"
mapfile -t UI < <(grep '^UI ' "$LOG")
[ "${#UI[@]}" -eq 6 ] || fail "expected 6 UI lines, got ${#UI[@]}"
# The army is selected, with at least two mages among it, both ready.
[ "$(field "${UI[0]}" own)" -ge 12 ] || fail "the army is not selected: ${UI[0]}"
[ "$(field "${UI[0]}" casters)" -ge 2 ] && [ "$(field "${UI[0]}" caster_ready)" -eq 1 ] || fail "no ready mages selected: ${UI[0]}"
# Dragging the tool previews the line's 8 columns, three thick for three mages; nothing has risen yet.
[ "$(field "${UI[1]}" tool)" = EarthWall ] || fail "the Earth Wall tool is not on: ${UI[1]}"
[ "$(field "${UI[1]}" wall_preview)" -eq 24 ] || fail "the preview does not show the line: ${UI[1]}"
[ "$(field "${UI[1]}" earth_walls)" -eq 0 ] || fail "earth rose before letting go: ${UI[1]}"
# Letting go raises the wall: 24 columns, 3 blocks each, every mage then waits, and the tool is put away.
[ "$(field "${UI[2]}" earth_walls)" -eq 1 ] && [ "$(field "${UI[2]}" earth_blocks)" -eq 72 ] || fail "the wall did not rise: ${UI[2]}"
[ "$(field "${UI[2]}" tool)" = Select ] || fail "the tool stayed on: ${UI[2]}"
[ "$(field "${UI[2]}" caster_ready)" -eq 0 ] || fail "a mage did not join the group spell: ${UI[2]}"
# It is drawn on its way up: a piece of ground made for it and moving, the chunks still drawing the open air where
# it will stand (the low-poly ground only: not with RTS_ARGS=--terrain=voxel or blocks), its three mages found.
PIECES=1
[[ "${RTS_ARGS:-}" != *--terrain=* || "${RTS_ARGS:-}" == *--terrain=lowpoly* ]] || PIECES=0
[ "$(field "${UI[2]}" wall_rises)" -eq 1 ] && [ "$(field "${UI[2]}" spell_pieces)" -eq $PIECES ] && [ "$(field "${UI[2]}" spell_moving)" -eq $PIECES ] || fail "the wall is not drawn rising: ${UI[2]}"
[ "$(field "${UI[2]}" spell_veiled)" -eq $((72 * PIECES)) ] || fail "the chunks do not wait for the wall: ${UI[2]}"
[ "$(field "${UI[2]}" spell_casts)" -eq 3 ] || fail "the wall's casters were not found: ${UI[2]}"
# Two and a half seconds on it is up: the piece is gone, the chunks draw the wall themselves, and the mages were
# drawn casting it, with the light, the dust and the clods of it.
[ "$(field "${UI[3]}" spell_moving)" -eq 0 ] && [ "$(field "${UI[3]}" spell_veiled)" -eq 0 ] || fail "the risen wall was not handed back to the chunks: ${UI[3]}"
[ "$(field "${UI[3]}" conjured)" -ge 3 ] || fail "no mage was drawn casting: ${UI[3]}"
[ "$(field "${UI[3]}" spell_effects)" -ge 1 ] || fail "the wall rose without its light and dust: ${UI[3]}"
# With every mage waiting, a second line raises nothing.
[ "$(field "${UI[4]}" earth_walls)" -eq 1 ] && [ "$(field "${UI[4]}" earth_blocks)" -eq 72 ] || fail "a second wall rose: ${UI[4]}"
[ "$(field "${UI[4]}" wall_rises)" -eq 1 ] || fail "a second wall was drawn rising: ${UI[4]}"
# It crumbles when its time is up, drawn slumping back into the ground.
[ "$(field "${UI[5]}" earth_walls)" -eq 0 ] && [ "$(field "${UI[5]}" earth_blocks)" -eq 0 ] || fail "the wall did not crumble: ${UI[5]}"
[ "$(field "${UI[5]}" wall_falls)" -eq 1 ] && [ "$(field "${UI[5]}" spell_pieces)" -eq $((2 * PIECES)) ] || fail "the wall is not drawn crumbling: ${UI[5]}"
[ "$(field "${UI[5]}" spell_moving)" -eq 0 ] && [ "$(field "${UI[5]}" spell_veiled)" -eq 0 ] || fail "the crumbled wall's ground was not handed back: ${UI[5]}"
[ "$(field "${UI[5]}" spell_effects)" -ge 2 ] || fail "the wall crumbled without its dust: ${UI[5]}"
[ "$(grep -c '^Saved screenshot' "$LOG")" -eq 6 ] || fail "missing screenshots"
echo "UI spell screenshot test OK: $OUT"
