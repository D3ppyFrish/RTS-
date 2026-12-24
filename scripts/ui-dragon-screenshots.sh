#!/usr/bin/env bash
# Scripted-input screenshot test for the dragon (MonsterSystem.Dragon.cs, CombatSystem.Dragon.cs). Seed 1234 in test mode:
# the test panel puts the dragon's lair on the open grass south-east of the west start (as ui-hydra-screenshots.sh puts
# the hydra's), and a roaming boss put down in test mode wakes within ten seconds. First it is shot close up asleep on
# its hoard (dragon_state=asleep). Then it takes wing (dragon_flying=1) and flies at the west town hall at 131,384,
# burning on the way and smashing the town (hydra_rampages, which counts every roaming boss's visits, >= 1).
# Saves PNGs to OUT_DIR and fails if the UI state is not as expected.
# Usage: scripts/ui-dragon-screenshots.sh [OUT_DIR]
set -euo pipefail
OUT="$(realpath -m "${1:-screenshots/ui}")"
mkdir -p "$OUT"
cd "$(dirname "$0")/.."
dotnet build game/Game.csproj -v q -nologo >/dev/null
[ -d game/.godot ] || godot --headless --path game --import >/dev/null 2>&1 || true

fail() { echo "UI dragon test failed: $1" >&2; exit 1; }
field() { [[ "$1" =~ (^| )$2=([^ ]+) ]] && echo "${BASH_REMATCH[2]}"; }

STEPS="
wait 20
camera 170,408 30 55 40
wait 5
clickui test_cat_lair
clickui test_place
select test_item Dragon
clickworld 172,g,408
key escape
ticks 3
print
camera 172,409 200 25 10
wait 10
shot $OUT/ui-dragon-lair.png
ticks 240
print
lookdragon 200 30 30
wait 10
shot $OUT/ui-dragon-flying.png
ticks 600
print
lookdragon 210 35 22
wait 10
shot $OUT/ui-dragon-rampage.png
"
LOG="$OUT/ui-dragon.log"
xvfb-run -a -s "-screen 0 1600x900x24" \
  godot --path game --rendering-driver opengl3 -- --test-mode --input="$STEPS" 2>&1 \
  | grep -E "^(UI|Saved|Screenshot|Input script)" > "$LOG"
grep -oE "^(Saved.*|Input script.*)|(dragon_[a-z]+|hydra_rampages)=[^ ]+" "$LOG" | tr "\n" " "; echo
! grep -q '^Input script' "$LOG" || fail "a scripted step found nothing to click"
mapfile -t UI < <(grep '^UI ' "$LOG")
[ "${#UI[@]}" -eq 3 ] || fail "expected 3 UI lines, got ${#UI[@]}"
[ "$(field "${UI[0]}" dragon_state)" = "asleep" ] || fail "the dragon is not asleep on its hoard: $(field "${UI[0]}" dragon_state)"
[ "$(field "${UI[1]}" dragon_flying)" = "1" ] || fail "the dragon has not taken wing: $(field "${UI[1]}" dragon_state)"
[ "$(field "${UI[2]}" hydra_rampages)" -ge 1 ] || fail "the dragon did not reach the town: $(field "${UI[2]}" dragon_state)"
for f in lair flying rampage; do [ -f "$OUT/ui-dragon-$f.png" ] || fail "missing ui-dragon-$f.png"; done
echo "UI dragon screenshot test OK: $OUT"
