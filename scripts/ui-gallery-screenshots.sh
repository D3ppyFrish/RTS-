#!/usr/bin/env bash
# Scripted-input screenshot test for mine galleries under walls, in test mode: an Orc stone wall is put up on the
# open grass south-east of the town hall, three of your sappers are put down west of it, box-selected, and Shift+M
# sends them to undermine it. They dig in from a mouth outside the wall (spoil thrown up out of it), prop the gallery
# under it with timber, fire the props (fire down the mouth, smoke pouring out of it and seeping up along the wall's
# feet), and the wall comes down over it. Saves PNGs to OUT_DIR and fails if the UI state is not as expected.
# Usage: scripts/ui-gallery-screenshots.sh [OUT_DIR]
set -euo pipefail
OUT="$(realpath -m "${1:-screenshots/galleries}")"
mkdir -p "$OUT"
cd "$(dirname "$0")/.."
dotnet build game/Game.csproj -v q -nologo >/dev/null
[ -d game/.godot ] || godot --headless --path game --import >/dev/null 2>&1 || true

fail() { echo "UI gallery test failed: $1" >&2; exit 1; }
field() { [[ "$1" =~ (^| )$2=([^ ]+) ]] && echo "${BASH_REMATCH[2]}"; }

# Seed 1234, west start: open grass south-east of the town hall (152..176 x 393..412). The Orc wall runs along z at
# x = 171 to 173 (a stone wall with its facings) from z = 394 to 406, owned by the Orcs (player 1); the sappers are
# put down at x = 163, west of it.
STEPS="
wait 20
clickui test_tab_world
clickui test_techs_0
key f1
building stone_facing 171,394 1 171,406
building stone_wall 172,394 1 172,406
building stone_facing 173,394 1 173,406
spawn sapper 163,400 3
ticks 10
camera 163,400 70 60 24
wait 3
dragworld 159,g,396 167,g,404
wait 2
print
camera 168,400 70 45 24
wait 3
key shift+m
wait 2
mouseworld 172,g,400
wait 2
print
shot $OUT/ui-gallery-tool.png
clickworld 172,g,400
ticks 200
camera 168,400 60 38 16
wait 5
print
shot $OUT/ui-gallery-digging.png
key plus*3
untilmine fired
key minus*3
ticks 30
camera 169,400 60 32 15
wait 5
print
shot $OUT/ui-gallery-burning.png
ticks 120
wait 5
print
shot $OUT/ui-gallery-smoke.png
ticks 200
wait 10
print
shot $OUT/ui-gallery-down.png
"
LOG="$OUT/ui-gallery.log"
xvfb-run -a -s "-screen 0 1600x900x24" \
  godot --path game --rendering-driver opengl3 -- --test-mode --input="$STEPS" 2>&1 \
  | grep -E "^(UI|Saved|Screenshot|Input script)" | tee "$LOG"

! grep -q '^Input script' "$LOG" || fail "a scripted step found nothing to click"
mapfile -t UI < <(grep '^UI ' "$LOG")
[ "${#UI[@]}" -eq 6 ] || fail "expected 6 UI lines, got ${#UI[@]}"
[ "$(field "${UI[0]}" miners)" -eq 3 ] || fail "the sappers are not selected: ${UI[0]}"
[ "$(field "${UI[1]}" tool)" = Undermine ] || fail "Shift+M did not take up the undermine tool: ${UI[1]}"
[ "$(field "${UI[2]}" galleries)" -eq 1 ] && [ "$(field "${UI[2]}" undermining)" -ge 2 ] || fail "nobody is digging the gallery: ${UI[2]}"
[ "$(field "${UI[2]}" gallery_dust)" -gt 0 ] || fail "no spoil was drawn while digging: ${UI[2]}"
[ "$(field "${UI[3]}" gallery_smoke)" -gt 0 ] && [ "$(field "${UI[3]}" gallery_flames)" -gt 0 ] || fail "the burning props were not drawn: ${UI[3]}"
[ "$(field "${UI[5]}" galleries_brought)" -eq 1 ] || fail "the wall did not come down: ${UI[5]}"
[ "$(grep -c '^Saved screenshot' "$LOG")" -eq 5 ] || fail "missing screenshots"
echo "UI gallery screenshot test OK: $OUT"
