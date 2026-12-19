#!/usr/bin/env bash
# Scripted-input screenshot test for the pirates (MonsterSystem.Pirates.cs), in test mode on seed 1234. The map puts a
# pirate cove on the north beach at 344,48, its sloop at the berth at 344,42: it is shot close up first (coves >= 1,
# cove_state=docked). Then a fishing boat of yours is put down on the open sea at 330,28 and the test panel puts a second
# cove on the beach at 318,47, whose sloop sets out as soon as the cove has the crew for it (a fifth pirate, 60 seconds):
# the crew walks aboard and the sloop goes after the fishing boat (cove_state=hunting), shot at sea. Saves PNGs to OUT_DIR
# and fails if the UI state is not as expected.
# Usage: scripts/ui-pirate-screenshots.sh [OUT_DIR]
set -euo pipefail
OUT="$(realpath -m "${1:-screenshots/pirates}")"
mkdir -p "$OUT"
cd "$(dirname "$0")/.."
dotnet build game/Game.csproj -v q -nologo >/dev/null
[ -d game/.godot ] || godot --headless --path game --import >/dev/null 2>&1 || true

fail() { echo "UI pirate test failed: $1" >&2; exit 1; }
field() { [[ "$1" =~ (^| )$2=([^ ]+) ]] && echo "${BASH_REMATCH[2]}"; }

STEPS="
wait 20
camera 344,46 150 38 26
wait 10
print
shot $OUT/ui-pirate-cove.png
clickui test_tab_place
camera 326,40 40 55 30
wait 5
clickui test_cat_unit
clickui test_place
select test_item fishing_boat
clickworld 330,g,28
key escape
ticks 3
clickui test_cat_lair
clickui test_place
select test_item Pirate
clickworld 318,g,47
key escape
ticks 3
print
ticks 1700
print
camera 322,40 160 35 30
wait 10
shot $OUT/ui-pirate-raid.png
"
LOG="$OUT/ui-pirate.log"
xvfb-run -a -s "-screen 0 1600x900x24" \
  godot --path game --rendering-driver opengl3 -- --test-mode --input="$STEPS" 2>&1 \
  | grep -E "^(UI|Saved|Screenshot|Input script)" | tee "$LOG"
! grep -q '^Input script' "$LOG" || fail "a scripted step found nothing to click"
mapfile -t UI < <(grep '^UI ' "$LOG")
[ "${#UI[@]}" -eq 3 ] || fail "expected 3 UI lines, got ${#UI[@]}"
[ "$(field "${UI[0]}" coves)" -ge 1 ] || fail "no pirate cove on the map"
[ "$(field "${UI[0]}" cove_state)" = "docked" ] || fail "the sloop is not at its berth: $(field "${UI[0]}" cove_state)"
[ "$(field "${UI[1]}" coves)" -ge 2 ] || fail "the test panel put down no cove"
UI[1]="${UI[2]}"
# Out after the boat, or back already with its catch (a raid done).
state="$(field "${UI[1]}" cove_state)"
case "$state" in hunting|returning|boarding) ;; *) [ "$(field "${UI[1]}" cove_raids)" -ge 1 ] || fail "the sloop did not set out: $state";; esac
[ -f "$OUT/ui-pirate-cove.png" ] && [ -f "$OUT/ui-pirate-raid.png" ] || fail "missing screenshots"
echo "UI pirate screenshot test OK: $OUT"
