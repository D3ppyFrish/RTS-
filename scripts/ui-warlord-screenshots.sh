#!/usr/bin/env bash
# Scripted-input screenshot test for the warlord (MonsterSystem.Warlord.cs). Seed 1234 in test mode: the test panel puts a
# warlord's war camp on the open grass south-east of the west start (one placed in test mode has his whole warband at once
# and sets out soon). The camp is shot close up with him and his warband mustering in it; then he sets out hunting
# (warlord_state=hunting), shot on the march with his name over him; then he is wounded and runs for his camp
# (warlord_state=fleeing), shot as he goes, and the taunts he gave are counted. Saves PNGs to OUT_DIR and fails if the UI
# state is not as expected.
# Usage: scripts/ui-warlord-screenshots.sh [OUT_DIR]
set -euo pipefail
OUT="$(realpath -m "${1:-screenshots/warlord}")"
mkdir -p "$OUT"
cd "$(dirname "$0")/.."
dotnet build game/Game.csproj -v q -nologo >/dev/null
[ -d game/.godot ] || godot --headless --path game --import >/dev/null 2>&1 || true

fail() { echo "UI warlord test failed: $1" >&2; exit 1; }
field() { [[ "$1" =~ (^| )$2=([^ ]+) ]] && echo "${BASH_REMATCH[2]}"; }
LOG="$OUT/ui-warlord.log"
xvfb-run -a -s "-screen 0 1600x900x24" \
  godot --path game --rendering-driver opengl3 -- --test-mode --input="
wait 20
camera 160,408 30 55 40
wait 5
clickui test_cat_lair
clickui test_place
select test_item Warlord
clickworld 176,g,404
key escape
key f1
ticks 3
print
camera 176,404 160 40 9
wait 10
shot $OUT/ui-warlord-camp.png
untilwarlord hunting 900
ticks 60
print
lookwarlord 200 34 18
wait 10
shot $OUT/ui-warlord-hunting.png
hurtwarlord
untilwarlord fleeing 300
ticks 30
print
lookwarlord 230 36 18
wait 10
shot $OUT/ui-warlord-fleeing.png
" 2>&1 | grep -E "^(UI|Saved|Screenshot|Input script)" > "$LOG"
grep -oE "^(Saved.*|Input script.*)|(warlords|warlord_state|warband|warlord_escapes|warlord_taunts)=[^ ]+" "$LOG" | tr "\n" " "; echo
! grep -q '^Input script' "$LOG" || fail "a scripted step found nothing to click"
mapfile -t UI < <(grep '^UI ' "$LOG")
[ "${#UI[@]}" -ge 3 ] || fail "expected at least 3 UI lines, got ${#UI[@]}"
[ "$(field "${UI[0]}" warlords)" -ge 1 ] || fail "no warlord was placed: ${UI[0]}"
[ "$(field "${UI[1]}" warlord_state)" = hunting ] || fail "the warlord is not hunting: ${UI[1]}"
[ "$(field "${UI[1]}" warband)" -ge 4 ] || fail "the warlord has no warband: ${UI[1]}"
LAST="${UI[${#UI[@]}-1]}"
[ "$(field "$LAST" warlord_state)" = fleeing ] || fail "the wounded warlord is not running for his camp: $LAST"
[ "$(field "$LAST" warlord_taunts)" -ge 2 ] || fail "the warlord gave fewer than two taunts: $LAST"
for f in camp hunting fleeing; do [ -f "$OUT/ui-warlord-$f.png" ] || fail "missing ui-warlord-$f.png"; done
echo "UI warlord screenshot test OK: $OUT"
