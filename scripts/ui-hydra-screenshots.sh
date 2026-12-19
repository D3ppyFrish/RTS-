#!/usr/bin/env bash
# Scripted-input screenshot test for the hydra, the map's roaming boss (MonsterSystem.Rampage.cs). Seed 1234 in test mode:
# the test panel puts a hydra's wallow on the open grass south-east of the west start (152..176 x 393..412), and a hydra
# put down in test mode wakes within ten seconds. First it is shot close up in its wallow, asleep (hydra_state=asleep).
# Then it marches on the west town hall at 131,384, fighting the starting army in its way, and smashes the town
# (hydra_rampages >= 1). Saves PNGs to OUT_DIR and fails if the UI state is not as expected.
# Usage: scripts/ui-hydra-screenshots.sh [OUT_DIR]
set -euo pipefail
OUT="$(realpath -m "${1:-screenshots/ui}")"
mkdir -p "$OUT"
cd "$(dirname "$0")/.."
dotnet build game/Game.csproj -v q -nologo >/dev/null
[ -d game/.godot ] || godot --headless --path game --import >/dev/null 2>&1 || true

fail() { echo "UI hydra test failed: $1" >&2; exit 1; }
field() { [[ "$1" =~ (^| )$2=([^ ]+) ]] && echo "${BASH_REMATCH[2]}"; }

STEPS="
wait 20
camera 170,408 30 55 40
wait 5
clickui test_cat_lair
clickui test_place
select test_item Hydra
clickworld 172,g,408
key escape
ticks 3
print
camera 172,409 200 30 14
wait 10
shot $OUT/ui-hydra-lair.png
ticks 900
print
camera 133,382 210 40 26
wait 10
shot $OUT/ui-hydra-rampage.png
"
LOG="$OUT/ui-hydra.log"
xvfb-run -a -s "-screen 0 1600x900x24" \
  godot --path game --rendering-driver opengl3 -- --test-mode --input="$STEPS" 2>&1 \
  | grep -E "^(UI|Saved|Screenshot|Input script)" | tee "$LOG"
! grep -q '^Input script' "$LOG" || fail "a scripted step found nothing to click"
mapfile -t UI < <(grep '^UI ' "$LOG")
[ "${#UI[@]}" -eq 2 ] || fail "expected 2 UI lines, got ${#UI[@]}"
[ "$(field "${UI[0]}" hydra_state)" = "asleep" ] || fail "the hydra is not asleep in its wallow: $(field "${UI[0]}" hydra_state)"
[ "$(field "${UI[1]}" hydra_rampages)" -ge 1 ] || fail "the hydra did not reach the town: $(field "${UI[1]}" hydra_state)"
[ -f "$OUT/ui-hydra-lair.png" ] && [ -f "$OUT/ui-hydra-rampage.png" ] || fail "missing screenshots"
echo "UI hydra screenshot test OK: $OUT"
