#!/usr/bin/env bash
# Scripted-input screenshot test for herbs (issue #414): a clump of pale green herb plants on the swamp's mud east of
# the west start, the starting workers sent to pick them, and the herbs they carry home counted in the top bar.
# Saves PNGs to OUT_DIR and fails if the UI state is not as expected.
# Usage: scripts/ui-herbs-screenshots.sh [OUT_DIR]
set -euo pipefail
OUT="$(realpath -m "${1:-screenshots/herbs}")"
mkdir -p "$OUT"
cd "$(dirname "$0")/.."
dotnet build game/Game.csproj -v q -nologo >/dev/null
[ -d game/.godot ] || godot --headless --path game --import >/dev/null 2>&1 || true

# Seed 1234, west start: town hall at 128..134 x 381..387, starting units in rows just south of it. A clump of herbs
# grows on the swamp's mud round 343..346,79,222..227. The match starts in the morning (--time-of-day=9) so the werewolf
# pack denned at 293,233, by the workers' way there, is asleep and leaves them be.
STEPS="
wait 20
camera 344,224 20 58 14
wait 5
print
shot $OUT/ui-herbs-clump.png
camera 131,389 45 55 22
wait 5
down 520,260
mouse 800,450
mouse 1080,640
up 1080,640
wait 2
camera 344,226 35 45 26
wait 5
clickworld 345,g,225 right
key plus*2
ticks 2400
print
camera 344,224 20 58 14
wait 5
shot $OUT/ui-herbs-picking.png
ticks 4800
print
"
LOG="$OUT/ui-herbs.log"
xvfb-run -a -s "-screen 0 1600x900x24" \
  godot --path game --rendering-driver opengl3 -- --time-of-day=9 --input="$STEPS" 2>&1 | grep -E "^(UI|Saved|Screenshot|Input script)" | tee "$LOG"

fail() { echo "UI herbs test failed: $1" >&2; exit 1; }
field() { [[ "$1" =~ (^| )$2=([^ ]+) ]] && echo "${BASH_REMATCH[2]}"; }
! grep -q '^Input script' "$LOG" || fail "a scripted step failed: $(grep '^Input script' "$LOG")"
mapfile -t UI < <(grep '^UI ' "$LOG")
[ "${#UI[@]}" -eq 3 ] || fail "expected 3 UI lines, got ${#UI[@]}"
[ "$(field "${UI[0]}" herbs)" -eq 0 ] || fail "nobody starts with herbs: ${UI[0]}"
[ "$(field "${UI[1]}" picking_herbs)" -ge 2 ] || fail "the workers should be picking herbs: ${UI[1]}"
[ "$(field "${UI[2]}" herbs)" -gt 0 ] || fail "no herbs reached storage: ${UI[2]}"
[ "$(field "${UI[2]}" herbal_heals)" -eq 1 ] || fail "with herbs in storage the healers should heal with them: ${UI[2]}"
[ "$(grep -c '^Saved screenshot' "$LOG")" -eq 2 ] || fail "missing screenshots"
echo "UI herbs screenshot test OK: $OUT"
