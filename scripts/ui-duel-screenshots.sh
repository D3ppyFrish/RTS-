#!/usr/bin/env bash
# Scripted-input screenshot test for hero duels (CombatSystem.Duels.cs, CombatRenderer.Duels.cs): a Marshal of yours and
# an enemy master ninja meet six columns apart (--duels). The Marshal, the stronger, calls the ninja out and the ninja
# takes it up: a ring of gold closes round the two as they square off, then they fight in it, parrying now and then,
# until one lands the finishing move. Saves PNGs to OUT_DIR and fails if the UI state is not as expected.
# Usage: scripts/ui-duel-screenshots.sh [OUT_DIR]
set -euo pipefail
OUT="$(realpath -m "${1:-screenshots/duels}")"
mkdir -p "$OUT"
cd "$(dirname "$0")/.."
dotnet build game/Game.csproj -v q -nologo >/dev/null
[ -d game/.godot ] || godot --headless --path game --import >/dev/null 2>&1 || true

fail() { echo "UI duel test failed: $1" >&2; exit 1; }
field() { [[ "$1" =~ (^| )$2=([^ ]+) ]] && echo "${BASH_REMATCH[2]}"; }

# Seed 1234, the open grass south-east of the west start: the Marshal at 137,404, the ninja at 143,404.
STEPS="
wait 20
camera 140,404 -25 35 12
ticks 14
print
shot $OUT/ui-duel-square-off.png
ticks 60
print
shot $OUT/ui-duel-fight.png
untilduelend 1200
ticks 4
print
shot $OUT/ui-duel-finish.png
"
LOG="$OUT/ui-duel.log"
xvfb-run -a -s "-screen 0 1600x900x24" \
  godot --path game --rendering-driver opengl3 -- --hud=off --focus=140,404 --duels=marshal:master_ninja:6 --input="$STEPS" 2>&1 \
  | grep -E "^(UI|Saved|Screenshot|Input script)" | tee "$LOG"

! grep -q '^Input script' "$LOG" || fail "a scripted step failed: $(grep '^Input script' "$LOG")"
mapfile -t UI < <(grep '^UI ' "$LOG")
[ "${#UI[@]}" -eq 3 ] || fail "expected 3 UI lines, got ${#UI[@]}"
[ "$(field "${UI[0]}" duels)" -eq 1 ] || fail "no duel began: ${UI[0]}"
[ "$(field "${UI[1]}" duels)" -eq 1 ] || fail "the duel did not go on: ${UI[1]}"
[ "$(field "${UI[2]}" duels)" -eq 0 ] && [ "$(field "${UI[2]}" duel_falls)" -eq 1 ] || fail "the duel did not end in a fall: ${UI[2]}"
[ "$(field "${UI[2]}" duel_finishers)" -eq 1 ] || fail "no finishing move: ${UI[2]}"
[ "$(grep -c '^Saved screenshot' "$LOG")" -eq 3 ] || fail "missing screenshots"
echo "UI duel screenshot test OK: $OUT"
