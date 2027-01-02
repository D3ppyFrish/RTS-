#!/usr/bin/env bash
# Scripted-input screenshot test for locust swarms (World/WorldEventSystem.Locusts.cs, game/scripts/LocustRenderer.cs).
# A match with world events on and a locust swarm announced 5 seconds in (--event=locust_swarm, at tick 100); test
# mode lays three ripe farms of yours round where it will rise:
#   1. gathering: a thin dark wisp over the marked spot while the warning runs down;
#   2. flying: the risen cloud wheeling over the land on its way to the nearest field, its shadow under it;
#   3. feeding: sunk low and churning over the field, the rows going one by one;
#   4. stripped: the field left as chewed stalks, the swarm making for the next;
#   5. smoke: a smudge fire lit by the next field turns it away to the last.
# Saves PNGs to OUT_DIR and fails if the UI state is not as expected.
# Usage: scripts/ui-locust-screenshots.sh [OUT_DIR]
set -euo pipefail
OUT="$(realpath -m "${1:-screenshots/locusts}")"
mkdir -p "$OUT"
cd "$(dirname "$0")/.."
dotnet build game/Game.csproj -v q -nologo >/dev/null
[ -d game/.godot ] || godot --headless --path game --import >/dev/null 2>&1 || true

fail() { echo "UI locust test failed: $1" >&2; exit 1; }
field() { [[ "$1" =~ (^| )$2=([^ ]+) ]] && echo "${BASH_REMATCH[2]}"; }

STEPS="
wait 20
ticks 120
building farm event14,-3
building farm event-16,8
building farm event18,10
ripen
ticks 900
lookevent 45 40 46
mouse 800,850
wait 8
print
shot $OUT/ui-locust-gathering.png
ticks 900
ticks 60
lookevent 40 32 52
wait 8
print
shot $OUT/ui-locust-flying.png
ticks 140
lookevent 40 38 40
wait 8
print
shot $OUT/ui-locust-feeding.png
ticks 140
building smudge_fire event25,12
building smudge_fire event-19,4
ticks 40
lookevent 35 45 56
wait 8
print
shot $OUT/ui-locust-stripped.png
ticks 160
lookevent 60 45 62
wait 8
print
shot $OUT/ui-locust-smoke.png
"
xvfb-run -a -s "-screen 0 1600x900x24" \
  godot --path game --rendering-driver opengl3 -- --events --event=locust_swarm --test-mode --input="$STEPS" 2>&1 \
  | grep -E "^(UI|Saved|Screenshot)" > "$OUT/ui-locust.log"
grep -E "^(Saved|Screenshot)" "$OUT/ui-locust.log" || true

mapfile -t UI < <(grep '^UI ' "$OUT/ui-locust.log")
[ "${#UI[@]}" -eq 5 ] || fail "expected 5 UI lines, got ${#UI[@]}"
[ "$(field "${UI[0]}" swarm_phase)" == Coming ] || fail "the swarm should be announced"
[ "$(field "${UI[0]}" swarm_drawn)" -eq 1 ] || fail "the gathering swarm should be drawn"
[ "$(field "${UI[0]}" world_event)" == locust_swarm ] || fail "the swarm should be announced on the event button"
[ "$(field "${UI[1]}" swarm_phase)" == On ] || fail "the swarm should have risen"
[ "$(field "${UI[1]}" swarm_drawn)" -eq 1 ] || fail "the swarm should be drawn"
[[ "$(field "${UI[1]}" alert_kinds)" == *LocustsHeading* ]] || fail "you should be told it is heading for your field"
[ "$(field "${UI[3]}" swarm_fields)" -ge 1 ] || fail "a field should have been stripped"
[ "$(field "${UI[4]}" smudge_fires)" -ge 1 ] || fail "the smudge fire should stand"
echo "UI locust test passed: $OUT"
