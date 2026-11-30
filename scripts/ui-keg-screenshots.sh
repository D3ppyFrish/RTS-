#!/usr/bin/env bash
# Scripted-input screenshot test for the goblins' keg bombers, in test mode: an Orc stone wall (three columns thick)
# with an Orc house behind it is put down, then three goblin keg bombers of yours; those in the box are
# selected and sent at the wall (right click), run up to it and blow up, toppling a gap in it, and die with their kegs. Saves
# PNGs to OUT_DIR and fails if the UI state is not as expected.
# Usage: scripts/ui-keg-screenshots.sh [OUT_DIR]
set -euo pipefail
OUT="$(realpath -m "${1:-screenshots/keg}")"
mkdir -p "$OUT"
cd "$(dirname "$0")/.."
dotnet build game/Game.csproj -v q -nologo >/dev/null
[ -d game/.godot ] || godot --headless --path game --import >/dev/null 2>&1 || true

fail() { echo "UI keg test failed: $1" >&2; exit 1; }
field() { [[ "$1" =~ (^| )$2=([^ ]+) ]] && echo "${BASH_REMATCH[2]}"; }

# Seed 1234, west start: open grass south-east of the town hall (152..176 x 393..412). The wall runs along x at
# z 401..403, from x 162 to 172; the bombers start just south of it, at z 397.
WALL=""
for x in $(seq 162 172); do
  WALL+="building stone_facing $x,401 1
building stone_wall $x,402 1
building stone_facing $x,403 1
"
done
STEPS="
wait 20
camera 167,400 20 50 30
wait 5
print
$WALL
building house 165,406 1

spawn goblin_bomber 167,397 3
ticks 10
print
camera 167,398 20 45 26
wait 3
shot $OUT/ui-keg-ready.png
dragworld 150,g,388 185,g,400
wait 1
print
clickworld 167,g,401 right
ticks 150
print
wait 3
shot $OUT/ui-keg-breach.png
"
LOG="$OUT/ui-keg.log"
xvfb-run -a -s "-screen 0 1600x900x24" \
  godot --path game --rendering-driver opengl3 -- --test-mode --input="$STEPS" 2>&1 \
  | grep -E "^(UI|Saved|Screenshot|Input script)" | tee "$LOG"

! grep -q '^Input script' "$LOG" || fail "a scripted step failed: $(grep '^Input script' "$LOG")"
mapfile -t UI < <(grep '^UI ' "$LOG")
[ "${#UI[@]}" -eq 4 ] || fail "expected 4 UI lines, got ${#UI[@]}"
[ "$(field "${UI[0]}" bombers)" -eq 0 ] || fail "nobody starts with a bomber: ${UI[0]}"
[ "$(field "${UI[1]}" bombers)" -eq 3 ] || fail "three bombers not put down: ${UI[1]}"
ENEMY="$(field "${UI[1]}" enemy_buildings)"
[ "$(field "${UI[2]}" selected)" -ge 1 ] || fail "no bomber was box-selected: ${UI[2]}"
[ "$(field "${UI[3]}" kegs)" -ge 1 ] || fail "no keg went off: ${UI[3]}"
[ "$(field "${UI[3]}" bombers)" -lt "$(field "${UI[1]}" bombers)" ] || fail "the bombers did not go up with their kegs: ${UI[3]}"
[ "$(field "${UI[3]}" enemy_buildings)" -lt "$ENEMY" ] || fail "the kegs brought nothing down: ${UI[3]} (was $ENEMY)"
[ "$(grep -c '^Saved screenshot' "$LOG")" -eq 2 ] || fail "missing screenshots"
echo "UI keg screenshot test OK: $OUT"
