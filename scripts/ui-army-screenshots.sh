#!/usr/bin/env bash
# Scripted-input screenshot test for the army panel (issue #344, rules in #327). Seed 1234, a battle setup
# (--battle=8) at 260,416: you select your eight soldiers and press F8, and they form army 1; the Army rows show
# its goal, setup and battle calls. Siege plan and Adapts are on for a new army and toggle off and on, and Way in steps from its own choice to over the wall (Adapts stays off
# through the battle, so its outcome is the plain one the checks below expect, and comes back on at the end). Fall back steps to 25%, Keep strength keeps it at its eight (#444), and the stance to hold and back. Guard a road takes two
# clicks, one for each end. Then Attack a town on the enemy house to the north: the army marches on it by itself
# (red goal flag). Retreat sends it home and Charge! out again. Defend the towns (#415) posts it by the soldiers' start,
# Guard caravans (#421) posts it a little west of there, and Clear the lairs (#427) a little west again. Leave it takes them out (the army is gone); F8
# forms it again, and your town hall's Reinforce button sends what it trains to the army. Saves PNGs to OUT_DIR
# and fails if the UI state is not as expected.
# Usage: scripts/ui-army-screenshots.sh [OUT_DIR]
set -euo pipefail
OUT="$(realpath -m "${1:-screenshots/army-goals}")"
mkdir -p "$OUT"
cd "$(dirname "$0")/.."
dotnet build game/Game.csproj -v q -nologo >/dev/null
[ -d game/.godot ] || godot --headless --path game --import >/dev/null 2>&1 || true

fail() { echo "UI army test failed: $1" >&2; exit 1; }
field() { [[ "$1" =~ (^| )$2=([^ ]+) ]] && echo "${BASH_REMATCH[2]}"; }

# Your soldiers stand at x 254, z 409..423; the enemy's at x 266; the enemy house about 14 columns north of 260,416.
STEPS="
wait 20
camera 252,410 0 55 34
wait 5
dragworld 248,g,404 258,g,428
wait 2
print
key f8
ticks 2
wait 2
print
clickui army_more
ticks 2
clickui army_fall_back
ticks 2
clickui army_siege
ticks 2
clickui army_siege
ticks 2
clickui army_siege
ticks 2
clickui army_keep
ticks 2
clickui army_tactics
ticks 2
clickui army_stance
ticks 2
print
clickui army_siege
ticks 2
clickui army_way
ticks 2
clickui army_way
ticks 2
clickui army_stance
ticks 2
clickui army_stance
ticks 2
clickui army_goal_road
wait 2
clickworld 246,g,406
wait 2
print
clickworld 246,g,424
ticks 2
wait 2
print
clickui army_goal_attack
wait 2
mouseworld 260,g,402
wait 3
print
shot $OUT/ui-army-formed.png
clickworld 260,g,402
ticks 2
ticks 240
wait 2
print
shot $OUT/ui-army-marching.png
clickui army_retreat
ticks 120
print
clickui army_charge
ticks 30
print
clickui army_goal_defend
wait 2
clickworld 250,g,416
ticks 2
wait 2
print
shot $OUT/ui-army-defend.png
clickui army_goal_escort
wait 2
clickworld 244,g,416
ticks 2
wait 2
print
shot $OUT/ui-army-escort.png
clickui army_goal_lairs
wait 2
clickworld 238,g,416
ticks 2
clickui army_tactics
ticks 2
wait 2
print
shot $OUT/ui-army-lairs.png
clickui army_leave
ticks 2
wait 2
print
key f8
ticks 2
camera 131,384 0 55 34
wait 5
clickworld 131,g,384
wait 2
clickui rally_army
ticks 2
wait 2
print
"
LOG="$OUT/ui-army.log"
xvfb-run -a -s "-screen 0 1600x900x24" \
  godot --path game --rendering-driver opengl3 -- --seed=1234 --focus=260,416 --battle=8 --input="$STEPS" 2>&1 \
  | grep -E "^(UI|Saved|Screenshot|Input script)" | tee "$LOG"

! grep -q '^Input script' "$LOG" || fail "a scripted step found nothing to click"
mapfile -t UI < <(grep '^UI ' "$LOG")
[ "${#UI[@]}" -eq 14 ] || fail "expected 14 UI lines, got ${#UI[@]}"
[ "$(field "${UI[0]}" own)" -eq 8 ] && [ "$(field "${UI[0]}" army_id)" -eq 0 ] || fail "the soldiers were not selected, or are in an army: ${UI[0]}"
[ "$(field "${UI[1]}" army_id)" -ge 1 ] && [ "$(field "${UI[1]}" army_size)" -eq 8 ] || fail "F8 did not form an army of the eight: ${UI[1]}"
[ "$(field "${UI[1]}" army_formation)" -eq 1 ] && [ "$(field "${UI[1]}" army_goal)" = none ] || fail "a new army is not in formation with no goal: ${UI[1]}"
[ "$(field "${UI[2]}" army_fall_back)" -eq 25 ] && [ "$(field "${UI[2]}" army_stance)" = hold ] || fail "Fall back or Stance did not step: ${UI[2]}"
[ "$(field "${UI[1]}" army_siege)" -eq 1 ] || fail "the siege plan is not on for a new army: ${UI[1]}"
[ "$(field "${UI[2]}" army_siege)" -eq 0 ] || fail "Siege plan did not turn off: ${UI[2]}"
[ "$(field "${UI[3]}" army_siege)" -eq 1 ] || fail "Siege plan did not turn back on: ${UI[3]}"
[ "$(field "${UI[1]}" army_way)" = auto ] || fail "a new army does not pick its own way into a town: ${UI[1]}"
[ "$(field "${UI[3]}" army_way)" = escalade ] || fail "Way in did not step to over the wall: ${UI[3]}"
[ "$(field "${UI[1]}" army_adapts)" -eq 1 ] || fail "adapting to the enemy is not on for a new army: ${UI[1]}"
[ "$(field "${UI[2]}" army_adapts)" -eq 0 ] || fail "Adapts did not turn off: ${UI[2]}"
[ "$(field "${UI[11]}" army_adapts)" -eq 1 ] || fail "Adapts did not turn back on: ${UI[11]}"
[ "$(field "${UI[2]}" army_kept)" -eq 8 ] || fail "Keep strength did not keep the army at its eight (#444): ${UI[2]}"
[ "$(field "${UI[3]}" tool)" = ArmyGoal ] && [ "$(field "${UI[3]}" goal_tool)" = guardroad ] && [ "$(field "${UI[3]}" road_end)" -eq 1 ] \
  || fail "the guard-road tool did not take the first end: ${UI[3]}"
[ "$(field "${UI[3]}" army_stance)" = aggressive ] || fail "Stance did not step back round to aggressive: ${UI[3]}"
[ "$(field "${UI[4]}" army_goal)" = guardroad ] && [ "$(field "${UI[4]}" tool)" = Select ] || fail "the second click did not set the road to guard: ${UI[4]}"
[ "$(field "${UI[5]}" tool)" = ArmyGoal ] && [ "$(field "${UI[5]}" goal_tool)" = attacktown ] || fail "no attack-a-town tool: ${UI[5]}"
[ "$(field "${UI[6]}" army_goal)" = attacktown ] || fail "the army was not sent to attack the town: ${UI[6]}"
IFS=, read -r gx gz <<<"$(field "${UI[6]}" army_goal_at)"
[ "$gz" -le 408 ] || fail "the town to attack is not the one clicked, north of the army: ${UI[6]}"
IFS=, read -r ax az <<<"$(field "${UI[6]}" army_at)"
[ "$az" -lt 414 ] || fail "the army did not march north toward the house: ${UI[6]}"
[ "$(field "${UI[7]}" army_state)" = retreating ] || fail "Retreat did not call the army home: ${UI[7]}"
[ "$(field "${UI[8]}" army_state)" = advancing ] || fail "Charge! did not end the retreat: ${UI[8]}"
[ "$(field "${UI[9]}" army_goal)" = defendtowns ] && [ "$(field "${UI[9]}" army_goal_at)" = 250,416 ] \
  || fail "the army was not posted to defend the towns where clicked: ${UI[9]}"
[ "$(field "${UI[10]}" army_goal)" = guardcaravans ] && [ "$(field "${UI[10]}" army_goal_at)" = 244,416 ] \
  || fail "the army was not posted to guard the caravans where clicked: ${UI[10]}"
[ "$(field "${UI[11]}" army_goal)" = clearlairs ] && [ "$(field "${UI[11]}" army_goal_at)" = 238,416 ] \
  || fail "the army was not posted to clear the lairs where clicked: ${UI[11]}"
[ "$(field "${UI[12]}" army_id)" -eq 0 ] && [ "$(field "${UI[12]}" armies)" -eq 0 ] || fail "Leave it did not take the soldiers out: ${UI[12]}"
[ "$(field "${UI[13]}" building)" = town_hall ] && [ "$(field "${UI[13]}" rally_army)" -ge 1 ] || fail "the town hall does not reinforce the army: ${UI[13]}"
[ "$(grep -c '^Saved screenshot' "$LOG")" -eq 5 ] || fail "missing screenshots"
echo "UI army screenshot test OK: $OUT"
