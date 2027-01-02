#!/usr/bin/env bash
# Scripted-input screenshot test for riders with arms of their own (Detail/DetailedUnits.Saddle.cs, .Sabres.cs).
# In test mode three lancers are sent at two knights from far enough off to charge them, three outriders fall on two
# more, and two spearmen stand to three of the Orcs' riders (on their own boars: scripts/restyle/orc_rider.py), all
# of it seen from close by. Counted: every rider drawn with its own arms, lances couched in the charge, stabs and
# cuts, blows a rider wards off or has stopped by the other's shield or weapon, and the sabres the outriders, who are
# modelled with empty hands, take from their hips to fight with and put back once it is over.
# The same fight with --rider-arms=off draws every rider in one piece from the saddle up, as before. The rules fight
# the same fight either way. Saves PNGs to OUT_DIR and fails if the UI state is not as expected.
# Usage: scripts/ui-cavalry-screenshots.sh [OUT_DIR]
set -euo pipefail
OUT="$(realpath -m "${1:-screenshots/cavalry}")"
mkdir -p "$OUT"
cd "$(dirname "$0")/.."
dotnet build game/Game.csproj -v q -nologo >/dev/null
[ -d game/.godot ] || godot --headless --path game --import >/dev/null 2>&1 || true

fail() { echo "UI cavalry test failed: $1" >&2; exit 1; }
field() { [[ "$1" =~ (^| )$2=([^ ]+) ]] && echo "${BASH_REMATCH[2]}"; }

# Seed 1234, the open grass east of the west start. The outriders' fight is on within a second, the Orcs' soon after; the
# lancers have 20 columns to ride, and are into the knights within three seconds. At the
# end the enemy is taken away and the camera looks at an outrider, which has nobody left to fight.
STEPS="
wait 20
camera 168,400 20 46 12
key f1
key f5
wait 2
spawn lancer 150,394 3 0
spawn knight 170,394 2 1
spawn outrider 159,402 3 0
spawn knight 168,402 2 1
spawn spearman 163,410 2 0
spawn rider 172,410 3 1
wait 2
charge 0 150,394 170,394
camera 167,406 15 26 9
ticks 2
print
ticks 34
shot $OUT/ui-cavalry-charge.png
ticks 30
shot $OUT/ui-cavalry-fight.png
ticks 80
print
removeowner 1
lookunit outrider 20 20 6
ticks 100
print
"
run() {
  xvfb-run -a -s "-screen 0 1600x900x24" \
    godot --path game --rendering-driver opengl3 -- --test-mode --hud=off --plants=off "$@" --input="$STEPS" 2>&1 \
    | grep -E "^(UI|Saved|Screenshot|Input script)"
}
LOG="$OUT/ui-cavalry.log"
run | tee "$LOG"
! grep -q '^Input script' "$LOG" || fail "a scripted step failed: $(grep '^Input script' "$LOG")"
mapfile -t UI < <(grep '^UI ' "$LOG")
[ "${#UI[@]}" -eq 3 ] || fail "expected 3 UI lines, got ${#UI[@]}"
# Nine riders, the Orcs' among them, each on its mount's bones with arms of its own.
[ "$(field "${UI[0]}" beast_riders)" -eq 9 ] || fail "expected 9 riders on bones: ${UI[0]}"
[ "$(field "${UI[0]}" rider_arms)" -eq 9 ] || fail "expected 9 riders with arms of their own: ${UI[0]}"
[ "$(field "${UI[1]}" rider_charges)" -ge 5 ] || fail "no lance was couched in the charge: ${UI[1]}"
[ "$(field "${UI[1]}" rider_stabs)" -ge 10 ] || fail "no lancer was drawn stabbing: ${UI[1]}"
[ "$(field "${UI[1]}" rider_cuts)" -ge 10 ] || fail "no rider was drawn cutting with its blade: ${UI[1]}"
[ "$(field "${UI[1]}" rider_stops)" -ge 1 ] || fail "no rider's blow was stopped: ${UI[1]}"
[ "$(field "${UI[1]}" blows_shielded)" -ge 1 ] || fail "no blow was caught on a shield: ${UI[1]}"
[ "$(field "${UI[1]}" sabres_drawn)" -ge 1 ] || fail "no outrider was drawn taking out its sabre: ${UI[1]}"
[ "$(field "${UI[2]}" sabres_sheathed)" -ge 1 ] || fail "no outrider put its sabre back after the fight: ${UI[2]}"
[ "$(grep -c '^Saved screenshot' "$LOG")" -eq 2 ] || fail "missing screenshots"

# As it was drawn before: riders in one piece, the same blows struck.
OFF="$OUT/ui-cavalry-off.log"
STEPS="$(grep -v '^shot' <<<"$STEPS")"
run --rider-arms=off | tee "$OFF"
! grep -q '^Input script' "$OFF" || fail "a scripted step failed with --rider-arms=off: $(grep '^Input script' "$OFF")"
mapfile -t UI < <(grep '^UI ' "$OFF")
[ "${#UI[@]}" -eq 3 ] || fail "expected 3 UI lines with --rider-arms=off, got ${#UI[@]}"
[ "$(field "${UI[2]}" rider_blows)" -ge 20 ] || fail "too few blows with --rider-arms=off: ${UI[2]}"
for f in rider_arms rider_charges rider_cuts rider_stabs rider_wards rider_stops sabres_drawn sabres_sheathed; do
  [ "$(field "${UI[2]}" $f)" -eq 0 ] || fail "$f counted with --rider-arms=off: ${UI[2]}"
done
echo "UI cavalry screenshot test OK: $OUT"
