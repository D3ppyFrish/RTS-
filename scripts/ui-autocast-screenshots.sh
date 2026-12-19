#!/usr/bin/env bash
# Scripted-input screenshot test for auto-cast: your army (--battle) is box-selected, its mages are off auto-cast (a
# battle's army is set down, not trained), J switches it on for them, and the army is sent a few columns toward the
# enemy's ranks. Once they stand, the mages open a chasm under the bunched enemy soldiers on their own.
# Saves PNGs to OUT_DIR and fails if the UI state is not as expected.
# Usage: scripts/ui-autocast-screenshots.sh [OUT_DIR]
set -euo pipefail
OUT="$(realpath -m "${1:-screenshots/autocast}")"
mkdir -p "$OUT"
cd "$(dirname "$0")/.."
dotnet build game/Game.csproj -v q -nologo >/dev/null
[ -d game/.godot ] || godot --headless --path game --import >/dev/null 2>&1 || true

# Seed 1234, as ui-chasm-screenshots.sh: your army in two ranks at x 253..254, z 409..423, the enemy's at x 266..267.
STEPS="
wait 20
camera 260,416 300 50 20
wait 5
dragworld 248,g,406 257,g,427
wait 2
print
key j
wait 2
print
shot $OUT/ui-autocast-on.png
clickworld 258,g,416 right
ticks 200
print
camera 264,416 250 35 16
wait 5
shot $OUT/ui-autocast-chasm.png
"
LOG="$OUT/ui-autocast.log"
xvfb-run -a -s "-screen 0 1600x900x24" \
  godot --path game --rendering-driver opengl3 -- --trees=1 --focus=260,416 --battle=16 --input="$STEPS" 2>&1 | grep -E "^(UI|Saved|Screenshot|Input script)" | tee "$LOG"

fail() { echo "UI auto-cast test failed: $1" >&2; exit 1; }
field() { [[ "$1" =~ (^| )$2=([^ ]+) ]] && echo "${BASH_REMATCH[2]}"; }
! grep -q '^Input script' "$LOG" || fail "a scripted step failed: $(grep '^Input script' "$LOG")"
mapfile -t UI < <(grep '^UI ' "$LOG")
[ "${#UI[@]}" -eq 3 ] || fail "expected 3 UI lines, got ${#UI[@]}"
# The army is selected, with mages among it that auto-cast can cast for, all off.
[ "$(field "${UI[0]}" auto_casters)" -ge 2 ] || fail "no casters selected: ${UI[0]}"
[ "$(field "${UI[0]}" auto_cast_on)" -eq 0 ] || fail "auto-cast on before J: ${UI[0]}"
# J switches it on for them, and nothing is cast yet.
[ "$(field "${UI[1]}" auto_cast_on)" -eq "$(field "${UI[0]}" auto_casters)" ] || fail "J did not switch auto-cast on: ${UI[1]}"
# Once they stand near the enemy, the mages open a chasm on their own.
[ "$(field "${UI[2]}" auto_casts)" -ge 1 ] && [ "$(field "${UI[2]}" chasms)" -ge 1 ] || fail "nothing was cast: ${UI[2]}"
[ "$(grep -c '^Saved screenshot' "$LOG")" -eq 2 ] || fail "missing screenshots"
echo "UI auto-cast screenshot test OK: $OUT"
