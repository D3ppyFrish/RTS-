#!/usr/bin/env bash
# Scripted-input screenshot test for armies fighting as one (rules: "Fighting as one" under Armies in docs/rules.md,
# ArmySystem.Joint.cs). Seed 1234, test mode at 260,416: two groups of five of your soldiers are put down there, one south and
# one north, with two enemy houses to the west. Each group is
# formed into an army (F8), then both are selected and Join forces makes one host of the two. Attack a town on the
# houses is given to the north army alone and the south army takes it up too; each marches to a side of its own, they
# wait for each other and strike together. Saves PNGs to OUT_DIR and fails if the UI state is not as expected.
# Usage: scripts/ui-joint-screenshots.sh [OUT_DIR]
set -euo pipefail
OUT="$(realpath -m "${1:-screenshots/joint}")"
mkdir -p "$OUT"
cd "$(dirname "$0")/.."
dotnet build game/Game.csproj -v q -nologo >/dev/null
[ -d game/.godot ] || godot --headless --path game --import >/dev/null 2>&1 || true

fail() { echo "UI joint army test failed: $1" >&2; exit 1; }
field() { [[ "$1" =~ (^| )$2=([^ ]+) ]] && echo "${BASH_REMATCH[2]}"; }

# Two groups of five of yours are put down at 260,396 and 260,436, two enemy houses to the west at 226,408 and 220,422.
STEPS="
wait 20
building house 226,408 1
building house 220,422 1
spawn spearman 258,436 3
spawn archer 262,438 2
spawn spearman 258,396 3
spawn archer 262,394 2
ticks 2
key f1
camera 236,414 0 60 40
wait 5
dragworld 250,g,428 272,g,446
wait 2
key f8
ticks 2
dragworld 250,g,386 272,g,404
wait 2
key f8
ticks 2
wait 2
print
dragworld 250,g,386 272,g,446
wait 2
print
clickui army_host
ticks 2
wait 2
print
shot $OUT/ui-joint-host.png
dragworld 250,g,386 272,g,404
wait 2
clickui army_goal_attack
wait 2
clickworld 228,g,410
ticks 2
ticks 120
wait 2
print
shot $OUT/ui-joint-closing.png
ticks 300
wait 2
print
shot $OUT/ui-joint-strike.png
"
LOG="$OUT/ui-joint.log"
xvfb-run -a -s "-screen 0 1600x900x24" \
  godot --path game --rendering-driver opengl3 -- --seed=1234 --focus=260,416 --test-mode --input="$STEPS" 2>&1 \
  | grep -E "^(UI|Saved|Screenshot|Input script)" | tee "$LOG"

! grep -q '^Input script' "$LOG" || fail "a scripted step found nothing to click"
mapfile -t UI < <(grep '^UI ' "$LOG")
[ "${#UI[@]}" -eq 5 ] || fail "expected 5 UI lines, got ${#UI[@]}"
[ "$(field "${UI[0]}" armies)" -eq 2 ] && [ "$(field "${UI[0]}" army_size)" -eq 5 ] || fail "the soldiers were not formed into two armies of five: ${UI[0]}"
[ "$(field "${UI[1]}" armies_selected)" -eq 2 ] && [ "$(field "${UI[1]}" hosts)" -eq 0 ] || fail "both armies are not selected, or already a host: ${UI[1]}"
[ "$(field "${UI[2]}" hosts)" -eq 1 ] || fail "Join forces did not make a host of the two armies: ${UI[2]}"
[ "$(field "${UI[3]}" army_goal)" = attacktown ] && [ "$(field "${UI[3]}" army_host)" -ge 1 ] || fail "the army in the host was not sent at the town: ${UI[3]}"
case "$(field "${UI[3]}" army_joint)" in closing|waiting|striking) ;; *) fail "the army is not in the joint attack: ${UI[3]}" ;; esac
[ "$(field "${UI[4]}" army_joint)" = striking ] || [ "$(field "${UI[4]}" army_goal)" = hold ] || fail "the host did not strike together: ${UI[4]}"
[ "$(grep -c '^Saved screenshot' "$LOG")" -eq 3 ] || fail "missing screenshots"
echo "UI joint army screenshot test OK: $OUT"
