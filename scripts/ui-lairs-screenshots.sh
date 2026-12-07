#!/usr/bin/env bash
# Scripted-input screenshot test for the dens of the monster lairs (issue #307): each kind of monster's den has its own
# look. Seed 1234 in test mode: the test panel puts down a lair of every kind in two rows on the open grass south-east
# of the west start (wolves, boar, stone giant, bog horrors, giant crabs; cave crawlers, cave wyrm, shade stalkers,
# giant spiders, giant hornets), the game is paused and the rows are shot from the front and close up. Saves PNGs to
# OUT_DIR and fails if a den is not drawn or two kinds share a look.
# Usage: scripts/ui-lairs-screenshots.sh [OUT_DIR]
set -euo pipefail
OUT="$(realpath -m "${1:-screenshots/ui}")"
mkdir -p "$OUT"
cd "$(dirname "$0")/.."
dotnet build game/Game.csproj -v q -nologo >/dev/null
[ -d game/.godot ] || godot --headless --path game --import >/dev/null 2>&1 || true

fail() { echo "UI lairs test failed: $1" >&2; exit 1; }
field() { [[ "$1" =~ (^| )$2=([^ ]+) ]] && echo "${BASH_REMATCH[2]}"; }

KINDS="Wolf Wild_boar Stone_giant Bog_horror Giant_crab Cave_crawler Cave_wyrm Shade_stalker Giant_spider Giant_hornet"
STEPS="
wait 20
camera 166,404 30 55 40
wait 5
print
clickui test_cat_lair
clickui test_place
"
k=0
for kind in $KINDS; do
  x=$((148 + (k % 5) * 9)); z=$((396 + (k / 5) * 12))
  STEPS+="select test_item $kind
clickworld $x,g,$z
"
  k=$((k + 1))
done
STEPS+="key escape
ticks 3
key space
wait 3
camera 166,402 20 50 44
wait 10
print
shot $OUT/ui-lairs-all.png
camera 157,396 20 40 20
wait 10
shot $OUT/ui-lairs-near-row.png
camera 157,408 20 40 20
wait 10
shot $OUT/ui-lairs-far-row.png
"
LOG="$OUT/ui-lairs.log"
xvfb-run -a -s "-screen 0 1600x900x24" \
  godot --path game --rendering-driver opengl3 -- --test-mode --input="$STEPS" 2>&1 \
  | grep -E "^(UI|Saved|Screenshot|Input script)" | tee "$LOG"

! grep -q '^Input script' "$LOG" || fail "a scripted step found nothing to click"
mapfile -t UI < <(grep '^UI ' "$LOG")
[ "${#UI[@]}" -eq 2 ] || fail "expected 2 UI lines, got ${#UI[@]}"
lairs0="$(field "${UI[0]}" lairs_all)"; dens0="$(field "${UI[0]}" dens)"
[ "$(field "${UI[1]}" lairs_all)" -eq $((lairs0 + 10)) ] || fail "not every lair was placed: ${UI[1]}"
[ "$(field "${UI[1]}" dens)" -eq $((dens0 + 10)) ] || fail "a placed lair has no den drawn: ${UI[1]}"
[ "$(field "${UI[1]}" den_looks)" -ge 10 ] || fail "the kinds of den do not each have their own look: ${UI[1]}"
[ "$(grep -c '^Saved screenshot' "$LOG")" -eq 3 ] || fail "missing screenshots"
echo "UI lairs screenshot test OK: $OUT"
