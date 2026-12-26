#!/usr/bin/env bash
# Scripted-input screenshot test for the witch covens (MonsterSystem.Covens.cs). Seed 1234 in test mode: the test panel puts
# a witch coven's cauldron on the open grass south-east of the west start (one placed in test mode brews at once) and 28
# spearmen out on the grass east of it. Its
# three witches gather at the cauldron and brew a curse on the spearmen, the biggest army near (coven_state=brewing), shot close
# up with the cauldron boiling over; then the curse lands on them (coven_curses >= 1), shot as it comes down, and they are hexed
# (hexed_now >= 28), shot close up. Saves PNGs to OUT_DIR and fails if the UI state is not as expected.
# Usage: scripts/ui-coven-screenshots.sh [OUT_DIR]
set -euo pipefail
OUT="$(realpath -m "${1:-screenshots/coven}")"
mkdir -p "$OUT"
cd "$(dirname "$0")/.."
dotnet build game/Game.csproj -v q -nologo >/dev/null
[ -d game/.godot ] || godot --headless --path game --import >/dev/null 2>&1 || true

fail() { echo "UI coven test failed: $1" >&2; exit 1; }
field() { [[ "$1" =~ (^| )$2=([^ ]+) ]] && echo "${BASH_REMATCH[2]}"; }
LOG="$OUT/ui-coven.log"
xvfb-run -a -s "-screen 0 1600x900x24" \
  godot --path game --rendering-driver opengl3 -- --test-mode --input="
wait 20
camera 160,408 30 55 40
wait 5
clickui test_cat_lair
clickui test_place
select test_item Witch
clickworld 172,g,400
spawn spearman 196,404 28
key escape
key f1
ticks 3
print
untilcoven brewing 600
ticks 200
print
camera 172,400 160 34 11
wait 10
shot $OUT/ui-coven-brewing.png
untilcoven cursed 900
ticks 8
lookcurse 200 50 34
shot $OUT/ui-coven-landing.png
ticks 60
print
lookcurse 200 40 14
wait 10
shot $OUT/ui-coven-cursed.png
" 2>&1 | grep -E "^(UI|Saved|Screenshot|Input script)" > "$LOG"
grep -oE "^(Saved.*|Input script.*)|(covens|coven_state|coven_curses|rituals_broken|hexed_now|towns_cursed|food_rotted)=[^ ]+" "$LOG" | tr "\n" " "; echo
! grep -q '^Input script' "$LOG" || fail "a scripted step found nothing to click"
mapfile -t UI < <(grep '^UI ' "$LOG")
[ "${#UI[@]}" -ge 3 ] || fail "expected at least 3 UI lines, got ${#UI[@]}"
[ "$(field "${UI[0]}" covens)" -ge 1 ] || fail "no coven was placed: ${UI[0]}"
[ "$(field "${UI[1]}" coven_state)" = brewing ] || fail "the coven is not brewing: ${UI[1]}"
LAST="${UI[${#UI[@]}-1]}"
[ "$(field "$LAST" coven_curses)" -ge 1 ] || fail "no curse landed: $LAST"
[ "$(field "$LAST" hexed_now)" -ge 28 ] || fail "nobody is hexed: $LAST"
for f in brewing landing cursed; do [ -f "$OUT/ui-coven-$f.png" ] || fail "missing ui-coven-$f.png"; done
echo "UI coven screenshot test OK: $OUT"
