#!/usr/bin/env bash
# Scripted-input screenshot test for lightning, in test mode in the rain at dusk (no storm, so
# no other bolt falls by chance: test mode calls each one down). A stone tower of yours stands on
# open grass with spearmen at its foot, a lightning rod further east, and a big tree to the south-west. Test mode calls
# down a bolt aimed by the tower: it strikes the tower's top (the tallest thing near) and the spearmen under it. A
# bolt aimed by the rod runs down the rod into the ground, and one aimed at the tree sets it alight. Saves PNGs to
# OUT_DIR and fails if the UI state is not as expected.
# Usage: scripts/ui-lightning-screenshots.sh [OUT_DIR]
set -euo pipefail
OUT="$(realpath -m "${1:-screenshots/lightning}")"
mkdir -p "$OUT"
cd "$(dirname "$0")/.."
dotnet build game/Game.csproj -v q -nologo >/dev/null
[ -d game/.godot ] || godot --headless --path game --import >/dev/null 2>&1 || true

fail() { echo "UI lightning test failed: $1" >&2; exit 1; }
field() { [[ "$1" =~ (^| )$2=([^ ]+) ]] && echo "${BASH_REMATCH[2]}"; }

# Seed 1234, west start: open grass south-east of the town hall (152..176 x 393..412). The tower's corner at 158,398,
# the rod at 174,398 (14 columns' reach: the bolt aimed at 172,399 is its), the tree at 166,414, beyond the reach of both. Each shot is
# taken paused, right after the bolt, and the state printed before going on.
STEPS="
wait 20
building stone_tower 158,398
building lightning_rod 174,398
tree 166,414
spawn spearman 159,402 4
ticks 5
camera 164,404 20 32 40
wait 5
key f1
wait 3
lightning 159,399
ticks 1
key space
wait 3
shot $OUT/ui-lightning-tower.png
print
key space
ticks 40
lightning 172,399
ticks 1
key space
wait 3
shot $OUT/ui-lightning-rod.png
print
key space
ticks 40
lightning 166,414
ticks 1
key space
wait 3
shot $OUT/ui-lightning-tree.png
print
key space
"
LOG="$OUT/ui-lightning.log"
xvfb-run -a -s "-screen 0 1600x900x24" \
  godot --path game --rendering-driver opengl3 -- --test-mode --daynight --weather=rain --time-of-day=18 --input="$STEPS" 2>&1 \
  | grep -E "^(UI|Saved|Screenshot|Input script)" > "$LOG"
grep -E "^(Saved|Screenshot|Input script)" "$LOG" || true

! grep -q '^Input script' "$LOG" || fail "a scripted step found nothing to click"
mapfile -t UI < <(grep '^UI ' "$LOG")
[ "${#UI[@]}" -eq 3 ] || fail "expected 3 UI lines, got ${#UI[@]}"
[ "$(field "${UI[0]}" struck)" -eq 1 ] || fail "no bolt came down by the tower: ${UI[0]}"
[ "$(field "${UI[0]}" burning)" -eq 0 ] || fail "the bolt on the tower set something alight: ${UI[0]}"
[ "$(field "${UI[0]}" damaged)" -ge 1 ] || fail "the tower was not damaged by the bolt: ${UI[0]}"
[ "$(field "${UI[1]}" grounded)" -eq 1 ] || fail "the lightning rod did not take the bolt: ${UI[1]}"
[ "$(field "${UI[2]}" burning)" -ge 1 ] || fail "the struck tree is not burning: ${UI[2]}"
[ "$(field "${UI[2]}" struck)" -eq 3 ] || fail "expected the three bolts called down: ${UI[2]}"
[ "$(grep -c '^Saved screenshot' "$LOG")" -eq 3 ] || fail "missing screenshots"
echo "UI lightning screenshot test OK: $OUT"
