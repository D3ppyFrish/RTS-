#!/usr/bin/env bash
# Scripted-input screenshot test for the omens of the waking (World/OmenSystem.cs, issue #384). Three matches with the
# Awakening and day and night on, each with one omen called 5 seconds in (--omen=ID, at tick 100):
#   1. falling_star: the alert says a star falls; the camera looks where it lands; the star is seen streaking down
#      the sky with its fiery trail, then lands, leaving a crater with crystal in its floor.
#   2. eclipse: by day the sun goes dark, and the rules count it as night (the lanterns come on).
#   3. beasts_flee: a pack of wolves bursts out of the Heartscar (the dark power button looks there) and runs for a new den.
# Saves PNGs to OUT_DIR and fails if the UI state is not as expected.
# Usage: scripts/ui-omens-screenshots.sh [OUT_DIR]
set -euo pipefail
OUT="$(realpath -m "${1:-screenshots/omens}")"
mkdir -p "$OUT"
cd "$(dirname "$0")/.."
dotnet build game/Game.csproj -v q -nologo >/dev/null
[ -d game/.godot ] || godot --headless --path game --import >/dev/null 2>&1 || true

fail() { echo "UI omens test failed: $1" >&2; exit 1; }
field() { [[ "$1" =~ (^| )$2=([^ ]+) ]] && echo "${BASH_REMATCH[2]}"; }
run() { # run LOG OMEN STEPS
  xvfb-run -a -s "-screen 0 1600x900x24" \
    godot --path game --rendering-driver opengl3 -- --awakening --daynight --omen="$2" --input="$3" 2>&1 \
    | grep -E "^(UI|Saved|Screenshot)" > "$1"
  grep -E "^(Saved|Screenshot)" "$1" || true
}

STAR="
wait 20
ticks 50
print
lookomen 45 30 70
mouse 800,800
wait 2
shot $OUT/ui-omen-star-falling.png
ticks 60
lookomen 45 50 30
wait 20
print
shot $OUT/ui-omen-star-crater.png
"
run "$OUT/ui-omens-star.log" falling_star "$STAR"
mapfile -t UI < <(grep '^UI ' "$OUT/ui-omens-star.log")
[ "${#UI[@]}" -eq 2 ] || fail "expected 2 UI lines for the star, got ${#UI[@]}"
[ "$(field "${UI[0]}" omens)" -eq 1 ] || fail "the star should have come"
[[ "$(field "${UI[0]}" alert_kinds)" == *OmenCame* ]] || fail "the omen should come up as an alert"
[ "$(field "${UI[0]}" stars_landed)" -eq 0 ] || fail "the star should still be falling"
[ "$(field "${UI[1]}" stars_landed)" -eq 1 ] || fail "the star should have landed"
[ "$(field "${UI[1]}" omen_crystal)" -ge 12 ] || fail "crystal should lie in the crater"

ECLIPSE="
wait 20
ticks 200
camera 384,384 180 16 70
wait 10
print
shot $OUT/ui-omen-eclipse.png
"
run "$OUT/ui-omens-eclipse.log" eclipse "$ECLIPSE"
mapfile -t UI < <(grep '^UI ' "$OUT/ui-omens-eclipse.log")
[ "${#UI[@]}" -eq 1 ] || fail "expected 1 UI line for the eclipse, got ${#UI[@]}"
[ "$(field "${UI[0]}" eclipsed)" -eq 1 ] || fail "the sun should be dark"

FLIGHT="
wait 20
ticks 110
clickui dark_power_button
mouse 800,800
wait 5
wait 10
print
shot $OUT/ui-omen-beasts-flee.png
"
run "$OUT/ui-omens-flight.log" beasts_flee "$FLIGHT"
mapfile -t UI < <(grep '^UI ' "$OUT/ui-omens-flight.log")
[ "${#UI[@]}" -eq 1 ] || fail "expected 1 UI line for the beasts, got ${#UI[@]}"
[ "$(field "${UI[0]}" omens)" -eq 1 ] || fail "the beasts should have fled"

[ "$(cat "$OUT"/ui-omens-*.log | grep -c '^Saved screenshot')" -eq 4 ] || fail "missing screenshots"
echo "UI omens screenshot test OK: $OUT"
