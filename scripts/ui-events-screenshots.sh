#!/usr/bin/env bash
# Scripted-input screenshot test for world events (World/WorldEventSystem.cs, data/events.json). Four matches with world
# events on, each with one event announced 5 seconds in (--event=ID, at tick 100):
#   1. great_starfall: the alert and the top bar's event button tell of it; the spot it will strike is marked for
#      everyone; the great star streaks down the sky, then lands, leaving a crater with gold and crystal in its floor.
#   2. travelling_fair: its pavilions go up between the towns, its people about them and a juggler; with a unit of
#      yours by them, its offers are buttons in the top bar, and one is traded.
#   3. blood_moon: the light goes red while it is up.
#   4. great_migration: the first band of the great herd of elk on its way across the land.
# Saves PNGs to OUT_DIR and fails if the UI state is not as expected.
# Usage: scripts/ui-events-screenshots.sh [OUT_DIR]
set -euo pipefail
OUT="$(realpath -m "${1:-screenshots/events}")"
mkdir -p "$OUT"
cd "$(dirname "$0")/.."
dotnet build game/Game.csproj -v q -nologo >/dev/null
[ -d game/.godot ] || godot --headless --path game --import >/dev/null 2>&1 || true

fail() { echo "UI world events test failed: $1" >&2; exit 1; }
field() { [[ "$1" =~ (^| )$2=([^ ]+) ]] && echo "${BASH_REMATCH[2]}"; }
run() { # run LOG EVENT STEPS [ARGS...]
  local log="$1" event="$2" steps="$3"
  shift 3
  xvfb-run -a -s "-screen 0 1600x900x24" \
    godot --path game --rendering-driver opengl3 -- --events --event="$event" "$@" --input="$steps" 2>&1 \
    | grep -E "^(UI|Saved|Screenshot)" > "$log"
  grep -E "^(Saved|Screenshot)" "$log" || true
}

STAR="
wait 20
ticks 200
print
lookevent 45 40 70
mouse 800,800
wait 2
shot $OUT/ui-event-star-marked.png
ticks 1590
key space
lookevent 45 30 80
wait 2
shot $OUT/ui-event-star-falling.png
key space
ticks 100
lookevent 45 50 34
wait 20
print
shot $OUT/ui-event-star-crater.png
"
run "$OUT/ui-events-star.log" great_starfall "$STAR"
mapfile -t UI < <(grep '^UI ' "$OUT/ui-events-star.log")
[ "${#UI[@]}" -eq 2 ] || fail "expected 2 UI lines for the star, got ${#UI[@]}"
[ "$(field "${UI[0]}" world_event)" == great_starfall ] || fail "the starfall should be coming"
[ "$(field "${UI[0]}" event_on)" -eq 0 ] || fail "the star should not have fallen yet"
[[ "$(field "${UI[0]}" alert_kinds)" == *WorldEventComing* ]] || fail "the starfall should come up as an alert"
[ "$(field "${UI[1]}" event_landed)" -eq 1 ] || fail "the star should have landed"
[ "$(field "${UI[1]}" event_left)" -ge 20 ] || fail "ore should lie in the crater"

FAIR="
wait 20
ticks 1000
ticks 1000
print
spawn worker event 2
ticks 20
lookevent 45 45 50
mouse 800,800
wait 5
print
shot $OUT/ui-event-fair.png
clickui fair_offer_0
ticks 10
print
"
run "$OUT/ui-events-fair.log" travelling_fair "$FAIR" --test-mode
mapfile -t UI < <(grep '^UI ' "$OUT/ui-events-fair.log")
[ "${#UI[@]}" -eq 3 ] || fail "expected 3 UI lines for the fair, got ${#UI[@]}"
[ "$(field "${UI[0]}" event_on)" -eq 1 ] || fail "the fair should be open"
[ "$(field "${UI[1]}" at_fair)" -eq 1 ] || fail "a unit of yours should be at the fair"
[ "$(field "${UI[2]}" fair_traded)" -ge 1 ] || fail "a lot should have been traded at the fair"
[ "$(field "${UI[1]}" folk_juggled)" -ge 3 ] || fail "the fair should have its people and a juggler: ${UI[1]}"

MOON="
wait 20
ticks 1000
ticks 400
camera start0 200 30 60
wait 10
print
shot $OUT/ui-event-blood-moon.png
"
run "$OUT/ui-events-moon.log" blood_moon "$MOON"
mapfile -t UI < <(grep '^UI ' "$OUT/ui-events-moon.log")
[ "${#UI[@]}" -eq 1 ] || fail "expected 1 UI line for the blood moon, got ${#UI[@]}"
[ "$(field "${UI[0]}" world_event)" == blood_moon ] || fail "the blood moon should be up"
[ "$(field "${UI[0]}" event_on)" -eq 1 ] || fail "the blood moon should be up"

HERD="
wait 20
ticks 1000
ticks 500
lookevent 45 40 40
mouse 800,800
wait 10
print
shot $OUT/ui-event-migration.png
"
run "$OUT/ui-events-herd.log" great_migration "$HERD"
mapfile -t UI < <(grep '^UI ' "$OUT/ui-events-herd.log")
[ "${#UI[@]}" -eq 1 ] || fail "expected 1 UI line for the migration, got ${#UI[@]}"
[ "$(field "${UI[0]}" event_on)" -eq 1 ] || fail "the herd should be crossing"
[ "$(field "${UI[0]}" event_left)" -ge 1 ] || fail "elk should be on their way"

[ "$(cat "$OUT"/ui-events-*.log | grep -c '^Saved screenshot')" -eq 6 ] || fail "missing screenshots"
echo "UI world events screenshot test OK: $OUT"
