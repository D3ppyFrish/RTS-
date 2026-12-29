#!/usr/bin/env bash
# Scripted-input screenshot test for the harpies (UnitMovement.Flight.cs, CombatSystem.Flight.cs, MonsterSystem.Flyers.cs).
# Seed 1234 in test mode: the test panel puts a harpy eyrie on the grass east of the west start (an eyrie placed in test
# mode sends its first raid within seconds; lairs check whether to raid once a second, in a phase set by the lair's id,
# so the raid can set off a second later when more lairs are placed with the map: the check waits 140 ticks to be sure). Three harpies take wing and fly at the west town, high over the ground
# (flying >= 3), shot on the way, over the town's soldiers and workers; then they take goods from its storage
# (flyer_loads >= 1) and are shot flying them home.
# Saves PNGs to OUT_DIR and fails if the UI state is not as expected.
# Usage: scripts/ui-harpy-screenshots.sh [OUT_DIR]
set -euo pipefail
OUT="$(realpath -m "${1:-screenshots/ui}")"
mkdir -p "$OUT"
cd "$(dirname "$0")/.."
dotnet build game/Game.csproj -v q -nologo >/dev/null
[ -d game/.godot ] || godot --headless --path game --import >/dev/null 2>&1 || true

fail() { echo "UI harpy test failed: $1" >&2; exit 1; }
field() { [[ "$1" =~ (^| )$2=([^ ]+) ]] && echo "${BASH_REMATCH[2]}"; }
LOG="$OUT/ui-harpy.log"
xvfb-run -a -s "-screen 0 1600x900x24" \
  godot --path game --rendering-driver opengl3 -- --test-mode --input="
wait 20
camera 166,404 30 55 40
wait 5
clickui test_cat_lair
clickui test_place
select test_item Harpy
clickworld 165,g,404
key escape
key f1
ticks 140
print
lookflyers 210 20 24
wait 10
shot $OUT/ui-harpy-flying.png
untilloot 1 3600
print
lookflyers 210 20 26
wait 10
shot $OUT/ui-harpy-loot.png
" 2>&1 | grep -E "^(UI|Saved|Screenshot|Input script)" > "$LOG"
grep -oE "^(Saved.*|Input script.*)|(flyers|flying|snatched|flyer_loads|flyers_raiding)=[^ ]+" "$LOG" | tr "\n" " "; echo
! grep -q '^Input script' "$LOG" || fail "a scripted step found nothing to click"
mapfile -t UI < <(grep '^UI ' "$LOG")
[ "${#UI[@]}" -eq 2 ] || fail "expected 2 UI lines, got ${#UI[@]}"
[ "$(field "${UI[0]}" flyers_raiding)" -ge 3 ] && [ "$(field "${UI[0]}" flying)" -ge 3 ] || fail "fewer than three harpies are out raiding in the air: ${UI[0]}"
[ "$(field "${UI[1]}" flyer_loads)" -ge 1 ] || fail "no harpy is carrying off goods: ${UI[1]}"
for f in flying loot; do [ -f "$OUT/ui-harpy-$f.png" ] || fail "missing ui-harpy-$f.png"; done
echo "UI harpy screenshot test OK: $OUT"
