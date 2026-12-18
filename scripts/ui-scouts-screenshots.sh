#!/usr/bin/env bash
# Scripted-input screenshot test for the scouts' buttons (issue #345, rules in #320). Seed 1234, a battle setup
# (--battle=8) at 260,416: you select the northern half of your soldiers and press Explore (F9), so they walk off
# to ground you have never seen; then the southern half, press Patrol an area and drag out an area to the west, so
# they walk rounds of it (its edge shows on the ground while they are selected). The army (F2) leaves them all out (fog is on, so there is ground to explore),
# and the Scouts button (Ctrl+F2) selects them; pressing Patrol an area again stops the patrol and they are army
# again, while the explorers stay scouts. Saves PNGs to OUT_DIR and fails if the UI state is not as expected.
# Usage: scripts/ui-scouts-screenshots.sh [OUT_DIR]
set -euo pipefail
OUT="$(realpath -m "${1:-screenshots/scouts}")"
mkdir -p "$OUT"
cd "$(dirname "$0")/.."
dotnet build game/Game.csproj -v q -nologo >/dev/null
[ -d game/.godot ] || godot --headless --path game --import >/dev/null 2>&1 || true

fail() { echo "UI scouts test failed: $1" >&2; exit 1; }
field() { [[ "$1" =~ (^| )$2=([^ ]+) ]] && echo "${BASH_REMATCH[2]}"; }

# Your soldiers stand at x 254, z 409..423; the enemy's at x 266. The patrollers are kept as control group 1 and called
# back with 1 to stop them, since the fight leaves them wherever it carries them.
STEPS="
wait 20
camera 248,416 0 55 40
wait 5
dragworld 248,g,404 258,g,415
wait 2
print
clickui explore
ticks 2
wait 2
print
shot $OUT/ui-scouts-explore.png
dragworld 248,g,416 258,g,428
wait 2
key ctrl+1
print
clickui patrol_area
wait 2
print
dragworld 232,g,410 244,g,424
ticks 2
wait 2
print
ticks 120
wait 2
shot $OUT/ui-scouts-patrol.png
key f2
wait 2
print
key ctrl+f2
wait 2
print
shot $OUT/ui-scouts-selected.png
key escape
wait 2
key 1
wait 2
clickui patrol_area
ticks 2
wait 2
print
"
LOG="$OUT/ui-scouts.log"
xvfb-run -a -s "-screen 0 1600x900x24" \
  godot --path game --rendering-driver opengl3 -- --seed=1234 --focus=260,416 --battle=8 --fog --input="$STEPS" 2>&1 | grep -E "^(UI|Saved|Screenshot)" | tee "$LOG"

mapfile -t UI < <(grep '^UI ' "$LOG")
[ "${#UI[@]}" -eq 8 ] || fail "expected 8 UI lines, got ${#UI[@]}"
north="$(field "${UI[0]}" own)"
[ "$north" -ge 2 ] || fail "the northern soldiers are not selected: ${UI[0]}"
[ "$(field "${UI[0]}" scouts)" -eq 0 ] || fail "scouts before any order: ${UI[0]}"
[ "$(field "${UI[1]}" exploring)" -eq "$north" ] || fail "the selected soldiers are not exploring: ${UI[1]}"
[ "$(field "${UI[1]}" scouts)" -eq "$north" ] || fail "the explorers are not scouts: ${UI[1]}"
army="$(field "${UI[0]}" army)"
[ "$(field "${UI[1]}" army)" -eq $((army - north)) ] || fail "the explorers are still in the army: ${UI[1]}"
south="$(field "${UI[2]}" own)"
[ "$south" -ge 2 ] || fail "the southern soldiers are not selected: ${UI[2]}"
[ "$(field "${UI[3]}" tool)" = "PatrolArea" ] || fail "the patrol-area tool is not on: ${UI[3]}"
# (An explorer that walked into the second box is sent on the area patrol with the rest.)
[ "$(field "${UI[4]}" patrolling_area)" -eq "$south" ] || fail "the selected soldiers do not patrol the area: ${UI[4]}"
[ "$(field "${UI[4]}" tool)" = "Select" ] || fail "the tool stayed on after the area: ${UI[4]}"
scouts="$(field "${UI[4]}" scouts)"
[ "$scouts" -eq $(( $(field "${UI[4]}" exploring) + south )) ] || fail "not every scout counted: ${UI[4]}"
# F2 selects the army, leaving every scout out; Ctrl+F2 selects every scout.
[ "$(field "${UI[5]}" own)" -eq "$(field "${UI[5]}" army)" ] || fail "F2 did not select the army: ${UI[5]}"
[ "$(field "${UI[5]}" selected_scouts)" -eq 0 ] || fail "F2 selected scouts: ${UI[5]}"
[ "$(field "${UI[6]}" own)" -eq "$(field "${UI[6]}" scouts)" ] || fail "Ctrl+F2 did not select the scouts: ${UI[6]}"
[ "$(field "${UI[6]}" selected_scouts)" -eq "$(field "${UI[6]}" own)" ] || fail "Ctrl+F2 selected others too: ${UI[6]}"
# Patrol an area again on the patrolling soldiers stops them: they are army again, the explorers are still scouts.
[ "$(field "${UI[7]}" patrolling_area)" -eq 0 ] || fail "the area patrol did not stop: ${UI[7]}"
[ "$(field "${UI[7]}" scouts)" -eq "$(field "${UI[7]}" exploring)" ] || fail "the stopped soldiers are still scouts: ${UI[7]}"
[ "$(field "${UI[7]}" exploring)" -ge 1 ] || fail "the explorers stopped too: ${UI[7]}"
[ "$(grep -c '^Saved screenshot' "$LOG")" -eq 3 ] || fail "missing screenshots"
echo "UI scouts screenshot test OK: $OUT"
