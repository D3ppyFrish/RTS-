#!/usr/bin/env bash
# Scripted-input screenshot test for the werewolves (MonsterSystem.Night.cs). Seed 1234 in test mode with day and night:
# the test panel puts a werewolf den on the open grass south-east of the west start. First at noon: the pack lies asleep
# at its den (dens_asleep=1) and is shot close up. Then a second match at eleven at night: the same den, a torch with a
# worker by it, and a worker out in the dark 40 blocks off; the pack runs past the lit one after the one in the dark
# (night_hunters > 0). Saves PNGs to OUT_DIR and fails if the UI state is not as expected.
# Usage: scripts/ui-werewolf-screenshots.sh [OUT_DIR]
set -euo pipefail
OUT="$(realpath -m "${1:-screenshots/ui}")"
mkdir -p "$OUT"
cd "$(dirname "$0")/.."
dotnet build game/Game.csproj -v q -nologo >/dev/null
[ -d game/.godot ] || godot --headless --path game --import >/dev/null 2>&1 || true

fail() { echo "UI werewolf test failed: $1" >&2; exit 1; }
field() { [[ "$1" =~ (^| )$2=([^ ]+) ]] && echo "${BASH_REMATCH[2]}"; }

PLACE="
wait 20
camera 166,404 30 55 40
wait 5
clickui test_cat_lair
clickui test_place
select test_item Werewolf
clickworld 160,g,404
key escape
ticks 3
"

DAY_STEPS="$PLACE
ticks 60
print
camera 160,406 14 35 12
wait 10
shot $OUT/ui-werewolf-asleep.png
"
LOG="$OUT/ui-werewolf-day.log"
xvfb-run -a -s "-screen 0 1600x900x24" \
  godot --path game --rendering-driver opengl3 -- --test-mode --daynight --time-of-day=12 --input="$DAY_STEPS" 2>&1 \
  | grep -E "^(UI|Saved|Screenshot|Input script)" | tee "$LOG"
! grep -q '^Input script' "$LOG" || fail "a scripted step found nothing to click (day)"
mapfile -t UI < <(grep '^UI ' "$LOG")
[ "${#UI[@]}" -eq 1 ] || fail "expected 1 UI line by day, got ${#UI[@]}"
[ "$(field "${UI[0]}" dens_asleep)" -ge 1 ] || fail "the werewolves are not asleep by day: ${UI[0]}"
[ "$(field "${UI[0]}" units_lying_asleep)" -ge 2 ] || fail "the pack is not drawn curled up asleep on its bones: ${UI[0]}"
[ "$(field "${UI[0]}" night_hunters)" -eq 0 ] || fail "the werewolves hunt by day: ${UI[0]}"

NIGHT_STEPS="$PLACE
building torch 178,398 0
spawn worker 179,400 1 0
spawn worker 200,404 1 0
ticks 40
print
camera 182,404 26 45 30
wait 10
shot $OUT/ui-werewolf-hunt.png
"
LOG="$OUT/ui-werewolf-night.log"
xvfb-run -a -s "-screen 0 1600x900x24" \
  godot --path game --rendering-driver opengl3 -- --test-mode --daynight --time-of-day=23 --input="$NIGHT_STEPS" 2>&1 \
  | grep -E "^(UI|Saved|Screenshot|Input script)" | tee "$LOG"
! grep -q '^Input script' "$LOG" || fail "a scripted step found nothing to click (night)"
mapfile -t UI < <(grep '^UI ' "$LOG")
[ "${#UI[@]}" -eq 1 ] || fail "expected 1 UI line by night, got ${#UI[@]}"
[ "$(field "${UI[0]}" dens_asleep)" -eq 0 ] || fail "the werewolves sleep by night: ${UI[0]}"
[ "$(field "${UI[0]}" night_hunters)" -ge 1 ] || fail "the werewolves do not hunt by night: ${UI[0]}"
[ -f "$OUT/ui-werewolf-asleep.png" ] && [ -f "$OUT/ui-werewolf-hunt.png" ] || fail "missing screenshots"
echo "UI werewolf screenshot test OK: $OUT"
