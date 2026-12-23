#!/usr/bin/env bash
# Scripted-input screenshot test for scout reports. Seed 1234, a battle setup (--battle=8) at 260,416 with fog on:
# you select the northern half of your soldiers and press Explore (F9); they walk off to ground you have never seen,
# running from what chases them, and each lair, enemy town or city-state they come upon for the first time shows as
# a "Scouts found ..." alert. Clicking the newest alert moves the camera there. Saves PNGs to OUT_DIR and fails if
# the UI state is not as expected.
# Usage: scripts/ui-scout-reports-screenshots.sh [OUT_DIR]
set -euo pipefail
OUT="$(realpath -m "${1:-screenshots/scout-reports}")"
mkdir -p "$OUT"
cd "$(dirname "$0")/.."
dotnet build game/Game.csproj -v q -nologo >/dev/null
[ -d game/.godot ] || godot --headless --path game --import >/dev/null 2>&1 || true

fail() { echo "UI scout reports test failed: $1" >&2; exit 1; }
field() { [[ "$1" =~ (^| )$2=([^ ]+) ]] && echo "${BASH_REMATCH[2]}"; }

STEPS="
wait 20
camera 248,416 0 55 40
wait 5
dragworld 248,g,404 258,g,415
wait 2
clickui explore
ticks 2
wait 2
print
ticks 800
wait 2
print
ticks 1600
wait 4
print
shot $OUT/ui-scout-reports.png
clickui alert_0
wait 6
print
shot $OUT/ui-scout-report-clicked.png
"
LOG="$OUT/ui-scout-reports.log"
xvfb-run -a -s "-screen 0 1600x900x24" \
  godot --path game --rendering-driver opengl3 -- --seed=1234 --focus=260,416 --battle=8 --fog --input="$STEPS" 2>&1 | grep -E "^(UI|Saved|Screenshot)" | tee "$LOG"

mapfile -t UI < <(grep '^UI ' "$LOG")
[ "${#UI[@]}" -eq 4 ] || fail "expected 4 UI lines, got ${#UI[@]}"
[ "$(field "${UI[0]}" exploring)" -ge 1 ] || fail "nobody is exploring: ${UI[0]}"
# A report shows for a while and then goes: one among the alerts at either look will do (which lairs the scouts come
# upon first, and when, changes as the wilds do).
[[ "$(field "${UI[1]}" alert_kinds)" == *Sighted* || "$(field "${UI[2]}" alert_kinds)" == *Sighted* ]] ||
  fail "no scout report among the alerts: ${UI[1]} ${UI[2]}"
[ "$(grep -c '^Saved screenshot' "$LOG")" -eq 2 ] || fail "missing screenshots"
echo "UI scout reports screenshot test OK: $OUT"
