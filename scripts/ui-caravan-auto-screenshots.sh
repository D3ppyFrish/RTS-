#!/usr/bin/env bash
# Scripted-input screenshot test for automatic caravans (#393). Seed 1234 with a computer opponent: a trade deal is
# agreed with the rival from the top bar, and a caravan is trained at the town hall and selected. J makes it
# automatic: it picks a trade route on its own (the nearest town that pays) and sets off, the unit panel saying it is
# automatic. Then "Auto workers" (Shift+J) is turned on and a second caravan trained: it starts automatic and trades
# on its own too. (Which routes they take is for the unit tests: a lone caravan may not get past the wolf lair east
# of the hall, as in ui-trade-screenshots.sh, so only the caravans still alive are counted.)
# Saves PNGs to OUT_DIR and fails if the UI state is not as expected.
# Usage: scripts/ui-caravan-auto-screenshots.sh [OUT_DIR]
set -euo pipefail
OUT="$(realpath -m "${1:-screenshots/ui}")"
mkdir -p "$OUT"
cd "$(dirname "$0")/.."
dotnet build game/Game.csproj -v q -nologo >/dev/null
[ -d game/.godot ] || godot --headless --path game --import >/dev/null 2>&1 || true

fail() { echo "UI automatic caravan test failed: $1" >&2; exit 1; }
field() { [[ "$1" =~ (^| )$2=([^ ]+) ]] && echo "${BASH_REMATCH[2]}"; }

# Seed 1234: the west start's town hall at 128..134 x 381..387, where a trained caravan steps out at 131,388 (as in
# ui-trade-screenshots.sh); the computer's hall in the east. --goods pays for the caravans and the loads.
STEPS="
wait 20
camera 131,389 45 55 22
wait 5
clickui deal_1
ticks 60
wait 3
print
clickworld 131,g,384
wait 2
clickui train_caravan
ticks 420
camera 131,388 70 30 7
wait 5
clickworld 131,g+1,388
wait 2
key j
ticks 30
camera 133,390 45 50 16
wait 5
print
shot $OUT/ui-caravan-auto.png
clickui auto_button
wait 2
clickworld 131,g,384
wait 2
clickui train_caravan
ticks 460
camera 136,388 45 50 22
wait 5
print
shot $OUT/ui-caravan-auto-spread.png
"
LOG="$OUT/ui-caravan-auto.log"
xvfb-run -a -s "-screen 0 1600x900x24" \
  godot --path game --rendering-driver opengl3 -- --seed=1234 --ai --goods=1000 --houses=4 --input="$STEPS" 2>&1 \
  | grep -E "^(UI|Saved|Screenshot|Input script)" | tee "$LOG"

! grep -q '^Input script' "$LOG" || fail "a scripted step found nothing to click"
mapfile -t UI < <(grep '^UI ' "$LOG")
[ "${#UI[@]}" -eq 3 ] || fail "expected 3 UI lines, got ${#UI[@]}"
[ "$(field "${UI[0]}" deal)" = on ] || fail "the computer did not accept the deal: ${UI[0]}"
[ "$(field "${UI[1]}" caravans)" -eq 1 ] && [ "$(field "${UI[1]}" auto_caravans)" -eq 1 ] \
  || fail "J did not make the caravan automatic: ${UI[1]}"
[ "$(( $(field "${UI[1]}" trading) + $(field "${UI[1]}" markets) ))" -eq 1 ] || fail "the automatic caravan is not trading: ${UI[1]}"
[ "$(field "${UI[2]}" auto_all)" -eq 1 ] || fail "Auto workers did not turn on: ${UI[2]}"
[ "$(field "${UI[2]}" caravans)" -ge 1 ] && [ "$(field "${UI[2]}" auto_caravans)" -eq "$(field "${UI[2]}" caravans)" ] \
  || fail "not every caravan is automatic: ${UI[2]}"
[ "$(( $(field "${UI[2]}" trading) + $(field "${UI[2]}" markets) ))" -eq "$(field "${UI[2]}" caravans)" ] \
  || fail "an automatic caravan is not trading: ${UI[2]}"
[ "$(field "${UI[2]}" wood)" -lt "$(field "${UI[1]}" wood)" ] || [ "$(field "${UI[2]}" food)" -lt "$(field "${UI[1]}" food)" ] \
  || fail "the second caravan was not paid for: ${UI[1]} / ${UI[2]}"
[ "$(grep -c '^Saved screenshot' "$LOG")" -eq 2 ] || fail "missing screenshots"
echo "UI automatic caravan screenshot test OK: $OUT"
