#!/usr/bin/env bash
# Scripted-input screenshot test for allies (see Rts.Sim.AllianceSystem). First the start screen with four sides on two
# teams (--teams=0,1,0,1): the rivals' Side choices say who is your ally. Then a 2 against 2 match, seed 1234, you
# with a computer ally (player 2): the Allies button under the top bar opens its menu; 100 food is sent to the ally,
# wood asked of it, and the ally called to help your town. Each answer comes back as an alert that says yes or no
# and why, in the ally leader's words. Saves PNGs to OUT_DIR and fails if the UI state is not as expected.
# Usage: scripts/ui-allies-screenshots.sh [OUT_DIR]
set -euo pipefail
OUT="$(realpath -m "${1:-screenshots/ui}")"
mkdir -p "$OUT"
cd "$(dirname "$0")/.."
dotnet build game/Game.csproj -v q -nologo >/dev/null
[ -d game/.godot ] || godot --headless --path game --import >/dev/null 2>&1 || true

fail() { echo "UI allies test failed: $1" >&2; exit 1; }
field() { [[ "$1" =~ (^| )$2=([^ ]+) ]] && echo "${BASH_REMATCH[2]}"; }

# The start screen: four sides, you and rival 2 on one team.
LOG="$OUT/ui-allies-start.log"
xvfb-run -a -s "-screen 0 1600x900x24" \
  godot --path game --rendering-driver opengl3 -- --menu --players=4 --teams=0,1,0,1 --input="
wait 10
print
shot $OUT/ui-allies-start.png
" 2>&1 | grep -E "^(UI|Saved|Screenshot|Input script)" | tee "$LOG"
mapfile -t UI < <(grep '^UI ' "$LOG")
[ "${#UI[@]}" -eq 1 ] || fail "expected 1 UI line on the start screen, got ${#UI[@]}"
[ "$(field "${UI[0]}" teams)" = "0,1,0,1" ] || fail "the start screen lost the teams: ${UI[0]}"

STEPS="
wait 20
camera start0 45 50 70
wait 5
print
shot $OUT/ui-allies-bar.png
clickui allies_button
wait 3
print
shot $OUT/ui-allies-menu.png
clickui ally_2_send_food
ticks 30
wait 2
print
clickui ally_2_ask_wood
ticks 120
wait 2
print
clickui ally_help
ticks 120
wait 3
print
shot $OUT/ui-allies-answers.png
"
LOG="$OUT/ui-allies.log"
xvfb-run -a -s "-screen 0 1600x900x24" \
  godot --path game --rendering-driver opengl3 -- --seed=1234 --ai --players=4 --teams=0,1,0,1 --fog --input="$STEPS" 2>&1 \
  | grep -E "^(UI|Saved|Screenshot|Input script)" | tee "$LOG"

! grep -q '^Input script' "$LOG" || fail "a scripted step found nothing to click"
mapfile -t UI < <(grep '^UI ' "$LOG")
[ "${#UI[@]}" -eq 5 ] || fail "expected 5 UI lines, got ${#UI[@]}"
[ "$(field "${UI[0]}" allies)" = 1 ] || fail "you have no ally: ${UI[0]}"
[ "$(field "${UI[0]}" truce)" = open ] || fail "a truce with the first rival (an enemy) cannot be offered: ${UI[0]}"
[ "$(field "${UI[1]}" ally_menu)" = 1 ] || fail "the Allies menu did not open: ${UI[1]}"
[ "$(field "${UI[2]}" ally_gifts)" = 1 ] || fail "the food was not sent: ${UI[2]}"
[ "$(field "${UI[3]}" ally_calls)" -ge 1 ] || fail "no call for goods was made: ${UI[3]}"
answered=$(( $(field "${UI[3]}" ally_agreed) + $(field "${UI[3]}" ally_refused) ))
[ "$answered" -ge 1 ] || fail "the ally did not answer the call for wood: ${UI[3]}"
[[ ",$(field "${UI[3]}" alert_kinds)," == *,AllyAnswered,* ]] || fail "no alert for the ally's answer: ${UI[3]}"
[ "$(field "${UI[4]}" ally_calls)" -ge 2 ] || fail "the call for help was not made: ${UI[4]}"
answered=$(( $(field "${UI[4]}" ally_agreed) + $(field "${UI[4]}" ally_refused) ))
[ "$answered" -ge 2 ] || fail "the ally did not answer the call for help: ${UI[4]}"
[ "$(cat "$OUT"/ui-allies-start.log "$OUT"/ui-allies.log | grep -c '^Saved screenshot')" -ge 4 ] || fail "missing screenshots"
echo "UI allies screenshot test OK: $OUT"
