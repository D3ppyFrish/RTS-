#!/usr/bin/env bash
# Scripted-input screenshot test for battle plans (ArmySystem.Plans.cs). Seed 1234, a battle setup (--battle=8) at
# 260,416: you select your eight soldiers and press F8, and they form an army with no plan. Cautious gives it the
# ready-made cautious rules; Edit rules opens them, a click steps the first rule's "do", Up moves the second rule to the
# top, X takes the last out and Add a rule puts one back, so the plan is your own (the mouse moves off between clicks,
# so the last button's tooltip does not cover the next). Aggressive picks that plan instead;
# the army is sent to hold the place where the enemy stands, and the panel says which rule it acts on as the fight goes
# (read the moment it first acts on one: `untilacting`).
# No plan takes the plan away. Saves PNGs to OUT_DIR and fails if the UI state is not as expected.
# Usage: scripts/ui-army-plan-screenshots.sh [OUT_DIR]
set -euo pipefail
OUT="$(realpath -m "${1:-screenshots/army-plans}")"
mkdir -p "$OUT"
cd "$(dirname "$0")/.."
dotnet build game/Game.csproj -v q -nologo >/dev/null
[ -d game/.godot ] || godot --headless --path game --import >/dev/null 2>&1 || true

fail() { echo "UI army plan test failed: $1" >&2; exit 1; }
field() { [[ "$1" =~ (^| )$2=([^ ]+) ]] && echo "${BASH_REMATCH[2]}"; }

# Your soldiers stand at x 254, z 409..423; the enemy's at x 266.
STEPS="
wait 20
camera 252,410 0 55 34
wait 5
dragworld 248,g,404 258,g,428
wait 2
key f8
ticks 2
wait 2
print
clickui army_more
ticks 2
clickui army_plan_cautious
ticks 2
wait 2
print
mouseworld 300,g,416
ticks 2
wait 2
clickui army_plan_edit
wait 2
shot $OUT/ui-army-plan-cautious.png
clickui army_rule_0_do
mouseworld 300,g,416
ticks 2
wait 2
clickui army_rule_1_up
mouseworld 300,g,416
ticks 2
wait 2
clickui army_rule_4_drop
mouseworld 300,g,416
ticks 2
wait 2
clickui army_rule_add
ticks 2
wait 2
print
shot $OUT/ui-army-plan-edited.png
clickui army_plan_aggressive
ticks 2
clickui army_goal_hold
wait 2
clickworld 266,g,416
ticks 2
untilacting
print
shot $OUT/ui-army-plan-acting.png
clickui army_plan_none
ticks 2
wait 2
print
"
LOG="$OUT/ui-army-plan.log"
xvfb-run -a -s "-screen 0 1600x900x24" \
  godot --path game --rendering-driver opengl3 -- --seed=1234 --focus=260,416 --battle=8 --input="$STEPS" 2>&1 \
  | grep -E "^(UI|Saved|Screenshot|Input script)" | tee "$LOG"

! grep -q '^Input script' "$LOG" || fail "a scripted step found nothing to click"
mapfile -t UI < <(grep '^UI ' "$LOG")
[ "${#UI[@]}" -eq 5 ] || fail "expected 5 UI lines, got ${#UI[@]}"
[ "$(field "${UI[0]}" army_size)" -eq 8 ] && [ "$(field "${UI[0]}" army_plan)" = none ] || fail "a new army of eight has a plan: ${UI[0]}"
[ "$(field "${UI[1]}" army_plan)" = cautious ] && [ "$(field "${UI[1]}" army_rules)" -eq 5 ] || fail "Cautious did not give the cautious plan: ${UI[1]}"
[ "$(field "${UI[1]}" army_rule_list)" = "hurt:fallbacktown+outnumbered:fallbacktower+losing:regroup+riderscharge:spearwall+areaattack:spread" ] \
  || fail "the cautious rules are not as expected: ${UI[1]}"
[ "$(field "${UI[2]}" army_plan)" = custom ] && [ "$(field "${UI[2]}" army_rules)" -eq 5 ] || fail "editing the rules did not make the plan your own: ${UI[2]}"
[ "$(field "${UI[2]}" army_rule_list)" = outnumbered:fallbacktower+hurt:regroup+losing:regroup+riderscharge:spearwall+archersshoot:rush ] \
  || fail "the rule edits (step, up, drop, add) are not as expected: ${UI[2]}"
[ "$(field "${UI[3]}" army_plan)" = aggressive ] && [ "$(field "${UI[3]}" army_goal)" = hold ] || fail "Aggressive or the goal did not take: ${UI[3]}"
# Read the moment it acts on one (untilacting): how long each rule holds comes down to the fight's luck.
[ "$(field "${UI[3]}" army_acting)" != none ] || fail "in the fight the army acted on no rule of its plan: ${UI[3]}"
[ "$(field "${UI[4]}" army_plan)" = none ] && [ "$(field "${UI[4]}" army_rules)" -eq 0 ] || fail "No plan did not take the plan away: ${UI[4]}"
[ "$(grep -c '^Saved screenshot' "$LOG")" -eq 3 ] || fail "missing screenshots"
echo "UI army plan screenshot test OK: $OUT"
