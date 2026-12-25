#!/usr/bin/env bash
# Scripted-input screenshot test for the Grow Forest spell: your army (--battle) is box-selected, the Grow Forest
# tool (Shift+L) is drawn as a line between the two armies, and its mages grow trees along it together: three rows,
# the side rows' trees on the middle row's gaps. The trees stay. They are drawn growing (SpellRenderer.Trees.cs):
# each shoots up out of the ground with a bud of leaves on its tip that swells into its crown, one tree after
# another away from the mages, with a picture of them on their way. Saves PNGs to OUT_DIR and fails if the UI state
# is not as expected.
# Usage: scripts/ui-grove-screenshots.sh [OUT_DIR]
set -euo pipefail
OUT="$(realpath -m "${1:-screenshots/grove}")"
mkdir -p "$OUT"
cd "$(dirname "$0")/.."
dotnet build game/Game.csproj -v q -nologo >/dev/null
[ -d game/.godot ] || godot --headless --path game --import >/dev/null 2>&1 || true

# Seed 1234, west of the map centre (the centre is the gloom forest): open ground. With --battle=16 your army stands in two ranks
# at x 253..254, z 409..423, the enemy's at x 266..267 (they stand their ground until something comes near).
# The grove runs north to south at x 260, between them (rows at x 258, 260 and 262 for three mages).
STEPS="
wait 20
camera 260,416 300 50 20
wait 5
dragworld 248,g,406 257,g,427
wait 2
print
key shift+l
wait 2
mouseworld 260,g,412
down here
mouseworld 260,g,419
wait 3
print
shot $OUT/ui-grove-drag.png
up here
camera 260,416 250 35 18
untilspell grow
ticks 12
print
shot $OUT/ui-grove-growing.png
ticks 70
print
shot $OUT/ui-grove-grown.png
ticks 1200
print
camera 252,416 270 25 22
wait 5
shot $OUT/ui-grove-later.png
"
LOG="$OUT/ui-grove.log"
xvfb-run -a -s "-screen 0 1600x900x24" \
  godot --path game --rendering-driver opengl3 -- --trees=1 --focus=260,416 --battle=16 --input="$STEPS" 2>&1 | grep -E "^(UI|Saved|Screenshot|Input script)" | tee "$LOG"

fail() { echo "UI grove test failed: $1" >&2; exit 1; }
field() { [[ "$1" =~ (^| )$2=([^ ]+) ]] && echo "${BASH_REMATCH[2]}"; }
! grep -q '^Input script' "$LOG" || fail "a scripted step failed: $(grep '^Input script' "$LOG")"
mapfile -t UI < <(grep '^UI ' "$LOG")
[ "${#UI[@]}" -eq 5 ] || fail "expected 5 UI lines, got ${#UI[@]}"
# The army is selected, with mages among it that can grow forests.
[ "$(field "${UI[0]}" grove_casters)" -ge 2 ] && [ "$(field "${UI[0]}" caster_ready)" -eq 1 ] || fail "no ready mages selected: ${UI[0]}"
# Dragging the tool previews a tree on every other column of the line's 8, in three rows for three mages.
[ "$(field "${UI[1]}" tool)" = GrowForest ] || fail "the Grow Forest tool is not on: ${UI[1]}"
[ "$(field "${UI[1]}" wall_preview)" -eq 12 ] || fail "the preview does not show the grove: ${UI[1]}"
[ "$(field "${UI[1]}" grove_trees)" -eq 0 ] || fail "trees grew before letting go: ${UI[1]}"
# Letting go grows the trees, and the tool is put away.
[ "$(field "${UI[2]}" grove_trees)" -ge 8 ] || fail "the grove did not grow: ${UI[2]}"
[ "$(field "${UI[2]}" tool)" = Select ] || fail "the tool stayed on: ${UI[2]}"
# They are drawn growing: every tree of the grove noted and on its way up, as a piece made for them (the low-poly
# look only: not with RTS_ARGS=--terrain=voxel or blocks, or --plants=off).
PIECES=1
[[ "${RTS_ARGS:-}" != *--terrain=* || "${RTS_ARGS:-}" == *--terrain=lowpoly* ]] || PIECES=0
[[ "${RTS_ARGS:-}" != *--plants=off* ]] || PIECES=0
[ "$(field "${UI[2]}" tree_grows)" -eq 1 ] && [ "$(field "${UI[2]}" trees_sprung)" = "$(field "${UI[2]}" grove_trees)" ] || fail "the grove's trees were not noted as they sprang up: ${UI[2]}"
[ "$(field "${UI[2]}" spell_pieces)" -eq $PIECES ] && [ "$(field "${UI[2]}" spell_moving)" -eq $PIECES ] || fail "the trees are not drawn growing: ${UI[2]}"
# Grown, they are handed back to the chunks; their mages were drawn casting, and they came with their light and leaves.
[ "$(field "${UI[3]}" grove_trees)" = "$(field "${UI[2]}" grove_trees)" ] || fail "the count changed: ${UI[3]}"
[ "$(field "${UI[3]}" spell_moving)" -eq 0 ] && [ "$(field "${UI[3]}" spell_veiled)" -eq 0 ] || fail "the grown trees were not handed back to the chunks: ${UI[3]}"
[ "$(field "${UI[3]}" conjured)" -ge 1 ] || fail "no mage was drawn casting: ${UI[3]}"
[ "$(field "${UI[3]}" spell_effects)" -ge 1 ] || fail "the trees grew without their light and leaves: ${UI[3]}"
# A minute later the trees are still there (nobody has felled them), and none was drawn growing again.
[ "$(field "${UI[4]}" grove_trees)" = "$(field "${UI[2]}" grove_trees)" ] || fail "the count changed: ${UI[4]}"
[ "$(field "${UI[4]}" tree_grows)" -eq 1 ] || fail "trees were drawn growing again: ${UI[4]}"
[ "$(grep -c '^Saved screenshot' "$LOG")" -eq 4 ] || fail "missing screenshots"
echo "UI grove screenshot test OK: $OUT"
