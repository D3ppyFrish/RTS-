#!/usr/bin/env bash
# Scripted-input screenshot test for the necromancers (MonsterSystem.Necromancers.cs). Seed 1234 in test mode: the test
# panel puts a necromancer's grave-stones on the open grass south-east of the west start (one placed in test mode looks
# for a battlefield at once) and spills a battlefield's worth of blood west of it. He walks there with his guard of the
# dead (the lair shot first, close up) and stands over it raising its dead (necro_state=raising), shot close up; then six of the dead have risen
# (necro_raised >= 6) and march on the west town (risen_marching >= 4), shot on their way. Saves PNGs to OUT_DIR and fails if the
# UI state is not as expected.
# Usage: scripts/ui-necromancer-screenshots.sh [OUT_DIR]
set -euo pipefail
OUT="$(realpath -m "${1:-screenshots/necromancer}")"
mkdir -p "$OUT"
cd "$(dirname "$0")/.."
dotnet build game/Game.csproj -v q -nologo >/dev/null
[ -d game/.godot ] || godot --headless --path game --import >/dev/null 2>&1 || true

fail() { echo "UI necromancer test failed: $1" >&2; exit 1; }
field() { [[ "$1" =~ (^| )$2=([^ ]+) ]] && echo "${BASH_REMATCH[2]}"; }
LOG="$OUT/ui-necromancer.log"
xvfb-run -a -s "-screen 0 1600x900x24" \
  godot --path game --rendering-driver opengl3 -- --test-mode --input="
wait 20
camera 160,408 30 55 40
wait 5
clickui test_cat_lair
clickui test_place
select test_item Necromancer
clickworld 168,g,404
clickui test_cat_blood
spin test_size 3
clickworld 146,g,412
key escape
key f1
ticks 3
print
camera 168,404 160 34 9
wait 10
shot $OUT/ui-necro-lair.png
untilnecro raising 900
print
camera 146,412 200 32 10
wait 10
shot $OUT/ui-necro-raising.png
untilnecro returning 600
ticks 80
print
looknecro 230 36 12
wait 10
shot $OUT/ui-necro-risen.png
" 2>&1 | grep -E "^(UI|Saved|Screenshot|Input script)" > "$LOG"
grep -oE "^(Saved.*|Input script.*)|(necromancers|necro_state|raisings|necro_raised|risen|risen_marching)=[^ ]+" "$LOG" | tr "\n" " "; echo
! grep -q '^Input script' "$LOG" || fail "a scripted step found nothing to click"
mapfile -t UI < <(grep '^UI ' "$LOG")
[ "${#UI[@]}" -ge 3 ] || fail "expected at least 3 UI lines, got ${#UI[@]}"
[ "$(field "${UI[0]}" necromancers)" -ge 1 ] || fail "no necromancer was placed: ${UI[0]}"
[ "$(field "${UI[1]}" necro_state)" = raising ] || fail "the necromancer is not raising the dead: ${UI[1]}"
LAST="${UI[${#UI[@]}-1]}"
[ "$(field "$LAST" necro_raised)" -ge 6 ] || fail "fewer than six of the dead rose: $LAST"
[ "$(field "$LAST" risen_marching)" -ge 4 ] || fail "the dead are not marching on the town: $LAST"
for f in lair raising risen; do [ -f "$OUT/ui-necro-$f.png" ] || fail "missing ui-necro-$f.png"; done
echo "UI necromancer screenshot test OK: $OUT"
