#!/usr/bin/env bash
# Scripted-input screenshot test for field works. In test mode as the Settlers: spearmen on open grass are selected,
# the works button is set to stakes and Dig in has them drive in a row of stakes facing north, caught half done and
# then finished; archers behind them dig a trench; then Orc wolf riders to the north are shot at, charge, and run onto
# the stakes. Saves PNGs to OUT_DIR and fails if the UI state is not as expected.
# Usage: scripts/ui-fieldworks-screenshots.sh [OUT_DIR]
set -euo pipefail
OUT="$(realpath -m "${1:-screenshots/fieldworks}")"
mkdir -p "$OUT"
cd "$(dirname "$0")/.."
dotnet build game/Game.csproj -v q -nologo >/dev/null
[ -d game/.godot ] || godot --headless --path game --import >/dev/null 2>&1 || true

fail() { echo "UI field works test failed: $1" >&2; exit 1; }
field() { [[ "$1" =~ (^| )$2=([^ ]+) ]] && echo "${BASH_REMATCH[2]}"; }

# Open grass south-east of the west town hall (152..176 x 393..412).
STEPS="
wait 20
spawn spearman 160,401 5
ticks 5
camera 160,402 330 40 14
wait 3
dragworld 155,g,398 165,g,404
wait 2
print
clickui dig_kind
ticks 1
clickui dig_in
ticks 1
key v
ticks 50
print
camera 160,402 315 32 8
wait 3
shot $OUT/ui-fieldworks-digging.png
ticks 90
spawn archer 160,406 4
ticks 5
camera 160,405 330 40 14
wait 3
dragworld 155,g,404 165,g,409
wait 2
clickui dig_kind
ticks 1
clickui dig_in
ticks 220
print
camera 160,400 320 36 11
wait 3
shot $OUT/ui-fieldworks-dug-in.png
spawn wolf_rider 165,389 4 1
ticks 2
charge 1 165,389 160,402
ticks 40
print
ticks 120
print
camera 160,402 330 34 10
wait 3
shot $OUT/ui-fieldworks-charge.png
"
LOG="$OUT/ui-fieldworks.log"
xvfb-run -a -s "-screen 0 1600x900x24" \
  godot --path game --rendering-driver opengl3 -- --test-mode --factions=settlers,orcs --input="$STEPS" 2>&1 \
  | grep -E "^(UI|Saved|Screenshot|Input script)" | tee "$LOG"

! grep -q '^Input script' "$LOG" || fail "a scripted step failed: $(grep '^Input script' "$LOG")"
mapfile -t UI < <(grep '^UI ' "$LOG")
[ "${#UI[@]}" -eq 5 ] || fail "expected 5 UI lines, got ${#UI[@]}"
[ "$(field "${UI[0]}" selected)" -ge 1 ] || fail "no spearmen selected: ${UI[0]}"
[ "$(field "${UI[0]}" works_begun)" -eq 0 ] || fail "works begun before the button: ${UI[0]}"
[ "$(field "${UI[1]}" works_begun)" -ge 1 ] || fail "Dig in began no works: ${UI[1]}"
[ "$(field "${UI[1]}" works_digging)" -ge 1 ] || fail "nobody digging in: ${UI[1]}"
[ "$(field "${UI[2]}" works_finished)" -ge 2 ] || fail "the works were not finished: ${UI[2]}"
[ "$(field "${UI[4]}" stake_stops)" -ge 1 ] || fail "no rider ran onto the stakes: ${UI[4]}"
[ "$(grep -c '^Saved screenshot' "$LOG")" -eq 3 ] || fail "missing screenshots"
echo "UI field works screenshot test OK: $OUT"
