#!/usr/bin/env bash
# Scripted-input screenshot test for the two-tier navy, in test mode: you get every tech, goods and instant training;
# the test panel puts up a dock of yours on the north coast, which builds a schooner (the small fast ship that hauls
# goods between docks and raids boats; your houses have room for one more unit); the schooner is selected so its
# panel shows. Saves PNGs to OUT_DIR and fails if the UI state is not as expected.
# Usage: scripts/ui-schooner-screenshots.sh [OUT_DIR]
set -euo pipefail
OUT="$(realpath -m "${1:-screenshots/schooner}")"
mkdir -p "$OUT"
cd "$(dirname "$0")/.."
dotnet build game/Game.csproj -v q -nologo >/dev/null
[ -d game/.godot ] || godot --headless --path game --import >/dev/null 2>&1 || true

fail() { echo "UI schooner test failed: $1" >&2; exit 1; }
field() { [[ "$1" =~ (^| )$2=([^ ]+) ]] && echo "${BASH_REMATCH[2]}"; }

# Seed 1234: the north sea is open water up to z = 42, the beach running along it from z = 43 at x = 286..330 (as in
# ui-bombard-screenshots.sh). The dock goes up on the beach at x = 300.
STEPS="
wait 20
camera 300,44 24 50 30
wait 5
print
clickui test_tab_world
clickui test_techs_0
clickui test_goods_0
clickui test_tab_cheats
clickui test_cheat_instanttrain_0
clickui test_tab_place
clickui test_cat_building
select test_item dock
clickui test_place
clickworld 300,g,45
key escape
ticks 10
clickworld 300,g,45
wait 2
clickui train_schooner
ticks 60
print
camera 302,40 22 50 30
wait 3
clickunit
wait 2
print
shot $OUT/ui-schooner-fleet.png
camera 300,40 10 50 25
wait 3
shot $OUT/ui-schooner-close.png
"
LOG="$OUT/ui-schooner.log"
xvfb-run -a -s "-screen 0 1600x900x24" \
  godot --path game --rendering-driver opengl3 -- --test-mode --input="$STEPS" 2>&1 \
  | grep -E "^(UI|Saved|Screenshot|Input script)" | tee "$LOG"

! grep -q '^Input script' "$LOG" || fail "a scripted step failed: $(grep '^Input script' "$LOG")"
mapfile -t UI < <(grep '^UI ' "$LOG")
[ "${#UI[@]}" -eq 3 ] || fail "expected 3 UI lines, got ${#UI[@]}"
[ "$(field "${UI[0]}" ships)" -eq 0 ] || fail "nobody starts with a ship: ${UI[0]}"
[ "$(field "${UI[1]}" ships)" -eq 1 ] || fail "the sea dock did not build a schooner: ${UI[1]}"
[ "$(field "${UI[2]}" selected)" -eq 1 ] && [ "$(field "${UI[2]}" unit)" = schooner ] || fail "the schooner is not selected: ${UI[2]}"
[ "$(grep -c '^Saved screenshot' "$LOG")" -eq 2 ] || fail "missing screenshots"
echo "UI schooner screenshot test OK: $OUT"
