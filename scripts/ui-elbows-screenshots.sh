#!/usr/bin/env bash
# Scripted-input screenshot test for elbow room and footwork (UnitRenderer.Elbow.cs, Detail/DetailedUnits.Bodies.cs):
# looks only, the rules keep every unit, a man or a horse or a giant, the same short way from the next.
# In test mode two catapults, two rams and five lancers stand side by side; then the machines are taken off, so that no
# crater is in the way, the lancers ride at the Orcs' riders and knights and spearmen close in round a stone giant,
# seen from close by. Counted: units drawn off their place to make room, how deep the bodies would stand in each other
# and how much less they do as drawn, steps taken to make room, and fighters drawn stepping sideways or backwards.
# With --elbows=off every unit is drawn just where the rules have it, walking straight ahead, and the same blows land:
# the rules fight the same fight either way. Saves PNGs to OUT_DIR and fails if the UI state is not as expected.
# Usage: scripts/ui-elbows-screenshots.sh [OUT_DIR]
set -euo pipefail
OUT="$(realpath -m "${1:-screenshots/elbows}")"
mkdir -p "$OUT"
cd "$(dirname "$0")/.."
dotnet build game/Game.csproj -v q -nologo >/dev/null
[ -d game/.godot ] || godot --headless --path game --import >/dev/null 2>&1 || true

fail() { echo "UI elbows test failed: $1" >&2; exit 1; }
field() { [[ "$1" =~ (^| )$2=([^ ]+) ]] && echo "${BASH_REMATCH[2]}"; }

# Seed 1234, the open grass east of the west start.
STEPS="
wait 20
camera 168,400 20 46 12
key f1
key f5
wait 2
spawn catapult 158,399 2 0
spawn battering_ram 163,399 2 0
spawn lancer 160,406 5 0
camera 161,403 20 40 12
wait 3
print
shot $OUT/ui-elbows-stand.png
removeowner 0 catapult
removeowner 0 battering_ram
spawn rider 168,405 5 1
spawn knight 168,416 4 0
spawn spearman 171,416 4 0
spawn stone_giant 170,413 1 1
camera 166,407 20 40 13
wait 2
shot $OUT/ui-elbows-horses.png
ticks 16
camera 170,414 30 38 7
shot $OUT/ui-elbows-giant.png
ticks 20
print
quit
"
run() {
  xvfb-run -a -s "-screen 0 1600x900x24" \
    godot --path game --rendering-driver opengl3 -- --test-mode --hud=off --plants=off "$@" --input="$STEPS" 2>&1 \
    | grep -E "^(UI|Saved|Screenshot|Input script)"
}
LOG="$OUT/ui-elbows.log"
run | tee "$LOG"
! grep -q '^Input script' "$LOG" || fail "a scripted step failed: $(grep '^Input script' "$LOG")"
mapfile -t UI < <(grep '^UI ' "$LOG")
[ "${#UI[@]}" -eq 2 ] || fail "expected 2 UI lines, got ${#UI[@]}"
# Before a blow falls the machines and the horses have made room.
[ "$(field "${UI[0]}" elbowed)" -ge 7 ] || fail "too few units make room as they stand: ${UI[0]}"
[ "$(field "${UI[1]}" most_elbowed)" -ge 15 ] || fail "too few units made room in the fight: ${UI[1]}"
[ "$(field "${UI[1]}" steps_aside)" -ge 1 ] || fail "nobody took a step to make room: ${UI[1]}"
[ "$(field "${UI[1]}" footwork)" -ge 20 ] || fail "nobody was drawn stepping sideways or backwards: ${UI[1]}"
awk -v by="$(field "${UI[1]}" bodies_overlap)" -v drawn="$(field "${UI[1]}" drawn_overlap)" 'BEGIN { exit !(by >= 50 && drawn <= 0.7 * by) }' \
  || fail "bodies are drawn standing in each other: ${UI[1]}"
[ "$(grep -c '^Saved screenshot' "$LOG")" -eq 3 ] || fail "missing screenshots"
blows() { echo $(($(field "$1" blows_through) + $(field "$1" blows_parried) + $(field "$1" blows_shielded) + $(field "$1" blows_clashed))); }
BLOWS="$(blows "${UI[1]}")"

# As it was drawn before: nobody makes room or steps aside, and the same blows land.
OFF="$OUT/ui-elbows-off.log"
STEPS="${STEPS//ui-elbows-/ui-elbows-off-}"
run --elbows=off | tee "$OFF"
! grep -q '^Input script' "$OFF" || fail "a scripted step failed with --elbows=off: $(grep '^Input script' "$OFF")"
mapfile -t UI < <(grep '^UI ' "$OFF")
[ "${#UI[@]}" -eq 2 ] || fail "expected 2 UI lines with --elbows=off, got ${#UI[@]}"
for f in elbowed most_elbowed steps_aside footwork; do
  [ "$(field "${UI[1]}" $f)" -eq 0 ] || fail "$f counted with --elbows=off: ${UI[1]}"
done
[ "$(blows "${UI[1]}")" -eq "$BLOWS" ] || fail "making room changed the fight: $BLOWS blows with it, $(blows "${UI[1]}") without"
echo "UI elbows screenshot test OK: $OUT"
