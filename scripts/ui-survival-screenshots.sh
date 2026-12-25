#!/usr/bin/env bash
# Scripted-input screenshot test for Survival (--survival): you alone hold your town against waves of the wild. The first
# shot is of the town with the wave button counting down to wave 1; the second of where wave 1 is told to come from,
# 40 seconds before it comes; the third of the wolves coming for the town; the last after the wave is beaten, the next
# counting down, with the three boon cards dealt; then with the boon taken in the row under the top bar; the last of
# wave 3 told of, with its twist. Saves PNGs to OUT_DIR and fails if the UI state is not as expected.
# Usage: scripts/ui-survival-screenshots.sh [OUT_DIR]
set -euo pipefail
OUT="$(realpath -m "${1:-screenshots/survival}")"
mkdir -p "$OUT"
cd "$(dirname "$0")/.."
dotnet build game/Game.csproj -v q -nologo >/dev/null
[ -d game/.godot ] || godot --headless --path game --import >/dev/null 2>&1 || true

# Wave 1 comes 3 minutes in and is told 40 seconds before; the match is sped up while it waits.
STEPS="
wait 20
ticks 20
print
shot $OUT/ui-survival-start.png
key plus*2
untilwave warned
key minus*2
lookwave 30 50 45
wait 5
print
shot $OUT/ui-survival-warned.png
key plus*2
untilwave out
ticks 200
key minus*2
lookwave 30 50 40
wait 5
print
shot $OUT/ui-survival-wave.png
key plus*2
untilwave beaten 1
key minus*2
wait 5
print
shot $OUT/ui-survival-after.png
clickui boon_pick_1
wait 5
print
shot $OUT/ui-survival-boon.png
key plus*2
untilwave beaten 2
untilwave warned
key minus*2
wait 5
print
shot $OUT/ui-survival-twist.png
"
LOG="$OUT/ui-survival.log"
xvfb-run -a -s "-screen 0 1600x900x24" \
  godot --path game --rendering-driver opengl3 -- --survival --input="$STEPS" 2>&1 | grep -E "^(UI|Saved|Screenshot)" | tee "$LOG"

fail() { echo "UI survival test failed: $1" >&2; exit 1; }
field() { [[ "$1" =~ (^| )$2=([^ ]+) ]] && echo "${BASH_REMATCH[2]}"; }
mapfile -t UI < <(grep '^UI ' "$LOG")
[ "${#UI[@]}" -eq 6 ] || fail "expected 6 UI lines, got ${#UI[@]}"
[ "$(field "${UI[0]}" survival)" -eq 0 ] || fail "player 0 should be holding out: ${UI[0]}"
[ "$(field "${UI[0]}" waves_came)" -eq 0 ] || fail "no wave should have come yet: ${UI[0]}"
[ "$(field "${UI[0]}" hall_up)" -eq 1 ] || fail "your town hall should be up: ${UI[0]}"
[ "$(field "${UI[1]}" wave_warned)" -eq 1 ] || fail "you should have been told of wave 1: ${UI[1]}"
[ "$(field "${UI[1]}" wave_from)" -ge 0 ] || fail "wave 1 should have somewhere to come from: ${UI[1]}"
[ "$(field "${UI[2]}" waves_came)" -eq 1 ] || fail "wave 1 should have come: ${UI[2]}"
[ "$(field "${UI[3]}" waves_beaten)" -ge 1 ] || fail "wave 1 should be beaten: ${UI[3]}"
[ "$(field "${UI[3]}" match_over)" -eq 0 ] || fail "the town should still stand: ${UI[3]}"
[ "$(field "${UI[3]}" boons_offered)" -eq 3 ] || fail "three boons should be dealt once wave 1 is beaten: ${UI[3]}"
[ "$(field "${UI[4]}" boons_held)" -eq 1 ] || fail "the boon clicked should be held: ${UI[4]}"
[ "$(field "${UI[4]}" boons_offered)" -eq 0 ] || fail "no boons should be left to pick: ${UI[4]}"
[ "$(field "${UI[5]}" waves_beaten)" -ge 2 ] || fail "wave 2 should be beaten: ${UI[5]}"
[ "$(field "${UI[5]}" next_twists)" -ge 1 ] || fail "wave 3 should come with a twist: ${UI[5]}"
[ "$(grep -c '^Saved screenshot' "$LOG")" -eq 6 ] || fail "missing screenshots"
echo "UI survival screenshot test OK: $OUT"
