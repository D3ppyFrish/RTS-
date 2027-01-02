#!/usr/bin/env bash
# Scripted-input screenshot test for the Settlers' Forced march. In test mode as the Settlers with every tech, by day:
# spearmen and archers on open grass are selected (the Forced march button shows) and sent off east, then pushed on a
# forced march with its button: they march (the unit panel says so), and once the march is over they are winded. Saves
# PNGs to OUT_DIR and fails if the UI state is not as expected.
# Usage: scripts/ui-march-screenshots.sh [OUT_DIR]
set -euo pipefail
OUT="$(realpath -m "${1:-screenshots/march}")"
mkdir -p "$OUT"
cd "$(dirname "$0")/.."
dotnet build game/Game.csproj -v q -nologo >/dev/null
[ -d game/.godot ] || godot --headless --path game --import >/dev/null 2>&1 || true

fail() { echo "UI forced march test failed: $1" >&2; exit 1; }
field() { [[ "$1" =~ (^| )$2=([^ ]+) ]] && echo "${BASH_REMATCH[2]}"; }

STEPS="
wait 20
clickui test_tab_world
clickui test_techs_0
spawn spearman 156,400 4
spawn archer 156,403 3
ticks 20
camera 160,401 330 44 16
wait 3
dragworld 148,g,394 164,g,410
wait 2
print
clickworld 230,g,401 right
ticks 2
clickui forced_march
ticks 3
print
ticks 60
mouse 800,200
camera 182,404 330 40 14
wait 3
shot $OUT/ui-march-marching.png
ticks 600
print
lookunit archer 330 48 11
wait 3
shot $OUT/ui-march-winded.png
"
LOG="$OUT/ui-march.log"
xvfb-run -a -s "-screen 0 1600x900x24" \
  godot --path game --rendering-driver opengl3 -- --test-mode --factions=settlers,orcs --input="$STEPS" 2>&1 \
  | grep -E "^(UI|Saved|Screenshot|Input script)" | tee "$LOG"

! grep -q '^Input script' "$LOG" || fail "a scripted step failed: $(grep '^Input script' "$LOG")"
mapfile -t UI < <(grep '^UI ' "$LOG")
[ "${#UI[@]}" -eq 3 ] || fail "expected 3 UI lines, got ${#UI[@]}"
[ "$(field "${UI[0]}" marchers)" -ge 5 ] || fail "the soldiers cannot march: ${UI[0]}"
[ "$(field "${UI[0]}" marching)" -eq 0 ] || fail "marching before the order: ${UI[0]}"
[ "$(field "${UI[1]}" marching)" -ge 5 ] || fail "the soldiers are not on a forced march: ${UI[1]}"
[ "$(field "${UI[1]}" forced_marches)" -ge 5 ] || fail "no forced marches counted: ${UI[1]}"
[ "$(field "${UI[2]}" marching)" -eq 0 ] || fail "still marching after the march: ${UI[2]}"
[ "$(field "${UI[2]}" winded)" -ge 5 ] || fail "the soldiers are not winded after the march: ${UI[2]}"
[ "$(field "${UI[2]}" winded_now)" -ge 5 ] || fail "the winded do not show it: ${UI[2]}"
[ "$(field "${UI[2]}" winded_breaths)" -ge 5 ] || fail "the winded were not drawn breathing hard: ${UI[2]}"
[ "$(grep -c '^Saved screenshot' "$LOG")" -eq 2 ] || fail "missing screenshots"
echo "UI forced march screenshot test OK: $OUT"
