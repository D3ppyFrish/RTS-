#!/usr/bin/env bash
# Scripted-input screenshot test for sea watch (fleet automation), in test mode: you get every tech, goods and instant
# training; the test panel puts up a dock of yours on the north coast, which builds a schooner; with the schooner
# selected the Sea watch button puts it on watch (it keeps station and goes after enemy boats on its own), and the
# unit panel says so; then the Blockade button and a click on the water set it blockading there. Saves PNGs to OUT_DIR and fails if the UI state is not as expected.
# Usage: scripts/ui-seawatch-screenshots.sh [OUT_DIR]
set -euo pipefail
OUT="$(realpath -m "${1:-screenshots/seawatch}")"
mkdir -p "$OUT"
cd "$(dirname "$0")/.."
dotnet build game/Game.csproj -v q -nologo >/dev/null
[ -d game/.godot ] || godot --headless --path game --import >/dev/null 2>&1 || true

fail() { echo "UI sea watch test failed: $1" >&2; exit 1; }
field() { [[ "$1" =~ (^| )$2=([^ ]+) ]] && echo "${BASH_REMATCH[2]}"; }

# Seed 1234: the north sea is open water up to z = 42 by the beach at x = 286..330 (as in ui-schooner-screenshots.sh).
STEPS="
wait 20
camera 300,44 24 50 30
wait 5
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
camera 302,40 22 50 30
wait 3
clickunit
wait 2
print
clickui sea_watch
ticks 30
print
shot $OUT/ui-seawatch-on.png
clickui fleet_blockade
wait 2
clickworld 312,g,34
ticks 60
wait 3
print
shot $OUT/ui-seawatch-blockade.png
"
LOG="$OUT/ui-seawatch.log"
xvfb-run -a -s "-screen 0 1600x900x24" \
  godot --path game --rendering-driver opengl3 -- --test-mode --input="$STEPS" 2>&1 \
  | grep -E "^(UI|Saved|Screenshot|Input script)" | tee "$LOG"

! grep -q '^Input script' "$LOG" || fail "a scripted step failed: $(grep '^Input script' "$LOG")"
mapfile -t UI < <(grep '^UI ' "$LOG")
[ "${#UI[@]}" -eq 3 ] || fail "expected 3 UI lines, got ${#UI[@]}"
[ "$(field "${UI[0]}" unit)" = schooner ] || fail "the schooner is not selected: ${UI[0]}"
[ "$(field "${UI[0]}" sea_watch)" -eq 0 ] || fail "nothing starts on sea watch: ${UI[0]}"
[ "$(field "${UI[1]}" sea_watch)" -eq 1 ] || fail "the Sea watch button did not put the schooner on watch: ${UI[1]}"
[ "$(field "${UI[2]}" sea_blockade)" -eq 1 ] || fail "the Blockade button and a click on the water did not set the schooner blockading: ${UI[2]}"
[ "$(grep -c '^Saved screenshot' "$LOG")" -eq 2 ] || fail "missing screenshot"
echo "UI sea watch screenshot test OK: $OUT"
