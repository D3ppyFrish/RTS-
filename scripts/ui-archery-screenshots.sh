#!/usr/bin/env bash
# Scripted-input screenshot test for what archers hold as they shoot (DetailedUnits.Skeleton.cs, Nock): an archer
# and a crossbowman of yours each shoot at a knight standing its ground six columns off (--duels), watched from as
# close as the camera goes. The archer takes an arrow from the quiver, lays it on the bow and draws it on a string
# that bends back to the hand; the crossbowman cranks, takes a bolt from the belt and lays it on the stock. Every
# arrow, bolt and stretch of bowstring drawn is counted. Saves PNGs to OUT_DIR and fails if the UI state is not as
# expected.
# Usage: scripts/ui-archery-screenshots.sh [OUT_DIR]
set -euo pipefail
OUT="$(realpath -m "${1:-screenshots/archery}")"
mkdir -p "$OUT"
cd "$(dirname "$0")/.."
dotnet build game/Game.csproj -v q -nologo >/dev/null
[ -d game/.godot ] || godot --headless --path game --import >/dev/null 2>&1 || true

fail() { echo "UI archery test failed: $1" >&2; exit 1; }
field() { [[ "$1" =~ (^| )$2=([^ ]+) ]] && echo "${BASH_REMATCH[2]}"; }

# Seed 1234, the open grass south-east of the west start: the archer stands at 137,404 and the crossbowman at
# 137,408, their knights at 143. Arrows, bolts and strings are only drawn, and so only counted, for units drawn in
# detail: the camera is as close as it goes. The archer shoots every 24 ticks and the crossbowman every 40, so
# by 70 ticks each has loaded more than once; the picture is taken with a shaft in each one's hand.
STEPS="
wait 20
camera 136,404 -25 30 6
ticks 6
print
ticks 64
print
shot $OUT/ui-archery.png
"
LOG="$OUT/ui-archery.log"
xvfb-run -a -s "-screen 0 1600x900x24" \
  godot --path game --rendering-driver opengl3 -- --hud=off --focus=140,404 --duels=archer:knight:6,crossbowman:knight:6 --input="$STEPS" 2>&1 \
  | grep -E "^(UI|Saved|Screenshot|Input script)" | tee "$LOG"

! grep -q '^Input script' "$LOG" || fail "a scripted step failed: $(grep '^Input script' "$LOG")"
mapfile -t UI < <(grep '^UI ' "$LOG")
[ "${#UI[@]}" -eq 2 ] || fail "expected 2 UI lines, got ${#UI[@]}"
[ "$(field "${UI[0]}" bowstrings)" -ge 1 ] || fail "the archer's bow has no string: ${UI[0]}"
[ "$(field "${UI[1]}" effects)" -ge 3 ] || fail "the archer and the crossbowman did not shoot: ${UI[1]}"
[ "$(field "${UI[1]}" held_arrows)" -gt "$(field "${UI[0]}" held_arrows)" ] || fail "the archer held no arrow as it loaded: ${UI[1]}"
[ "$(field "${UI[1]}" held_bolts)" -gt "$(field "${UI[0]}" held_bolts)" ] || fail "the crossbowman held no bolt as it loaded: ${UI[1]}"
[ "$(field "${UI[1]}" bowstrings)" -gt "$(field "${UI[0]}" bowstrings)" ] || fail "the bowstring stopped being drawn: ${UI[1]}"
[ "$(field "${UI[1]}" held_darts)" -eq 0 ] || fail "a dart was held with no blowpiper about: ${UI[1]}"
[ "$(grep -c '^Saved screenshot' "$LOG")" -eq 1 ] || fail "missing screenshots"
echo "UI archery screenshot test OK: $OUT"
