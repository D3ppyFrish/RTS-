#!/usr/bin/env bash
# Scripted-input screenshot test for prisoners and ransom (Units/PrisonerSystem.cs), in test mode playing the Settlers:
# five rival spearmen are put down on open grass south-east of the town hall against five of yours, and broken on their
# last hit point. Struck down, they throw down their weapons and kneel with their hands up; your box selection shows the
# prisoner buttons; then they are marched off, hands bound, to your town hall and held there.
# Saves PNGs to OUT_DIR and fails if the UI state is not as expected.
# Usage: scripts/ui-prisoner-screenshots.sh [OUT_DIR]
set -euo pipefail
OUT="$(realpath -m "${1:-screenshots/prisoners}")"
mkdir -p "$OUT"
cd "$(dirname "$0")/.."
dotnet build game/Game.csproj -v q -nologo >/dev/null
[ -d game/.godot ] || godot --headless --path game --import >/dev/null 2>&1 || true

fail() { echo "UI prisoner test failed: $1" >&2; exit 1; }
field() { [[ "$1" =~ (^| )$2=([^ ]+) ]] && echo "${BASH_REMATCH[2]}"; }

# Seed 1234, west start: open grass south-east of the town hall (152..176 x 393..412), as in the befriend script.
STEPS="
wait 20
spawn spearman 163,402 5 1
spawn spearman 158,402 5
ticks 5
break 1
ticks 50
lookprisoners 30 35 9
wait 4
print
shot $OUT/ui-prisoners-yield.png
drag 600,300 1000,600
wait 3
print
shot $OUT/ui-prisoners-buttons.png
ticks 80
lookprisoners 200 35 11
wait 4
print
shot $OUT/ui-prisoners-marching.png
ticks 900
camera start0 210 40 20
wait 4
print
shot $OUT/ui-prisoners-held.png
"
LOG="$OUT/ui-prisoners.log"
xvfb-run -a -s "-screen 0 1600x900x24" \
  godot --path game --rendering-driver opengl3 -- --test-mode --factions=settlers,orcs --input="$STEPS" 2>&1 \
  | grep -E "^(UI|Saved|Screenshot|Input script)" | tee "$LOG"

! grep -q '^Input script' "$LOG" || fail "a scripted step found nothing to click"
mapfile -t UI < <(grep '^UI ' "$LOG")
[ "${#UI[@]}" -eq 4 ] || fail "expected 4 UI lines, got ${#UI[@]}"
[ "$(field "${UI[0]}" prisoners_taken)" -ge 1 ] || fail "a broken rival struck down should give up: ${UI[0]}"
[ "$(field "${UI[1]}" prisoner_row)" -eq 1 ] || fail "selecting your prisoners should show the prisoner buttons: ${UI[1]}"
[[ "$(field "${UI[1]}" alert_kinds)" == *PrisonerTaken* ]] || fail "taking a prisoner should come up as an alert: ${UI[1]}"
[ "$(field "${UI[2]}" prisoners_marching)" -ge 1 ] || fail "the prisoners should be marched off: ${UI[2]}"
[ "$(field "${UI[3]}" prisoners_held)" -ge 1 ] || fail "the prisoners should be held at the town hall: ${UI[3]}"
[ "$(grep -c '^Saved screenshot' "$LOG")" -eq 4 ] || fail "missing screenshots"
echo "UI prisoner screenshot test OK: $OUT"
