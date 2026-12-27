#!/usr/bin/env bash
# Scripted-input screenshot test for blows in close meeting weapons and shields (UnitRenderer.Meetings.cs): four
# pairs of foot soldiers fight it out side by side (--duels), a mercenary with a steel shield against a knight, a
# glade warden with a glaive against a swordsman, a spearman against a militiaman with a pitchfork and a swordsman
# against an Orc spearman with no shield, watched from close up.
# Blows are drawn getting through, warded off with the weapon, caught on the shield and meeting each other in the
# air; where steel meets steel sparks fly, and where wood does there is only a knock. Every one of those is counted.
# The same fight with --parries=off draws every blow getting through, as before. The rules deal the same blows
# either way. Saves PNGs to OUT_DIR and fails if the UI state is not as expected.
# Usage: scripts/ui-melee-screenshots.sh [OUT_DIR]
set -euo pipefail
OUT="$(realpath -m "${1:-screenshots/melee}")"
mkdir -p "$OUT"
cd "$(dirname "$0")/.."
dotnet build game/Game.csproj -v q -nologo >/dev/null
[ -d game/.godot ] || godot --headless --path game --import >/dev/null 2>&1 || true

fail() { echo "UI melee test failed: $1" >&2; exit 1; }
field() { [[ "$1" =~ (^| )$2=([^ ]+) ]] && echo "${BASH_REMATCH[2]}"; }

# Seed 1234, the open grass south-east of the west start: the pairs stand in lanes four columns apart, the first at
# 140,404. Each strikes about once a second, so in 240 ticks every pair has traded a dozen blows: enough for each
# way of meeting one to have come up. The first picture is of the spears while both still stand, the second of the
# shields and swords.
DUELS="raven_shield:knight:2,glade_warden:sash_blade:2,spearman:militia:2,sash_blade:spearman:2"
STEPS="
wait 20
lab 25 24 2.6 2 0.5
ticks 70
shot $OUT/ui-melee-spears.png
lab 25 24 2.6 0 0.5
ticks 50
print
shot $OUT/ui-melee-swords.png
ticks 120
print
"
run() {
  xvfb-run -a -s "-screen 0 1600x900x24" \
    godot --path game --rendering-driver opengl3 -- --hud=off --focus=140,404 --duels="$DUELS" "$@" --input="$STEPS" 2>&1 \
    | grep -E "^(UI|Saved|Screenshot|Input script)"
}

LOG="$OUT/ui-melee.log"
run | tee "$LOG"
! grep -q '^Input script' "$LOG" || fail "a scripted step failed: $(grep '^Input script' "$LOG")"
mapfile -t UI < <(grep '^UI ' "$LOG")
[ "${#UI[@]}" -eq 2 ] || fail "expected 2 UI lines, got ${#UI[@]}"
[ "$(field "${UI[0]}" blows_through)" -ge 1 ] || fail "no blow got through: ${UI[0]}"
[ "$(field "${UI[1]}" blows_through)" -gt "$(field "${UI[0]}" blows_through)" ] || fail "blows stopped getting through: ${UI[1]}"
[ "$(field "${UI[1]}" blows_shielded)" -ge 2 ] || fail "no blow was caught on a shield: ${UI[1]}"
[ "$(field "${UI[1]}" blows_parried)" -ge 1 ] || fail "no blow was warded off with a weapon: ${UI[1]}"
[ "$(field "${UI[1]}" blows_clashed)" -ge 2 ] || fail "no two blows met each other: ${UI[1]}"
[ "$(field "${UI[1]}" clash_sparks)" -ge 2 ] || fail "steel met steel without a spark: ${UI[1]}"
[ "$(field "${UI[1]}" clash_knocks)" -ge 1 ] || fail "wood met wood without a knock: ${UI[1]}"
# Each stopped blow is seen once where it is stopped, and two that meet each other make one meeting between them.
ALONE=$(( $(field "${UI[1]}" blows_shielded) + $(field "${UI[1]}" blows_parried) ))
SEEN=$(( $(field "${UI[1]}" clash_sparks) + $(field "${UI[1]}" clash_knocks) ))
[ "$SEEN" -gt "$ALONE" ] && [ "$SEEN" -lt $(( ALONE + $(field "${UI[1]}" blows_clashed) )) ] \
  || fail "stopped blows and what was seen of them do not add up: ${UI[1]}"
[ "$(grep -c '^Saved screenshot' "$LOG")" -eq 2 ] || fail "missing screenshots"

# As it was drawn before: every blow in close gets through.
OFF="$OUT/ui-melee-off.log"
STEPS="
wait 20
ticks 240
print
"
run --parries=off | tee "$OFF"
! grep -q '^Input script' "$OFF" || fail "a scripted step failed with --parries=off: $(grep '^Input script' "$OFF")"
mapfile -t UI < <(grep '^UI ' "$OFF")
[ "${#UI[@]}" -eq 1 ] || fail "expected 1 UI line with --parries=off, got ${#UI[@]}"
[ "$(field "${UI[0]}" blows_through)" -ge 12 ] || fail "too few blows with --parries=off: ${UI[0]}"
for f in blows_parried blows_shielded blows_clashed clash_sparks clash_knocks; do
  [ "$(field "${UI[0]}" $f)" -eq 0 ] || fail "$f counted with --parries=off: ${UI[0]}"
done
echo "UI melee screenshot test OK: $OUT"
