#!/usr/bin/env bash
# Scripted-input screenshot test for the basilisk (CombatSystem.Gaze.cs; looks: UnitRenderer.Basilisks.cs,
# DetailedUnits.Basilisk.cs, CombatRenderer.Basilisks.cs, the Stone wash in DetailShader). Seed 1234 in test mode: first the
# basilisk's den in the hills, among its old statues. Then three of your archers and a wild basilisk are put on the open
# ground east of the west start: it rears and fixes its stare on them (the alert, its eyes, its cone on the ground), the
# stone creeps up whoever stays in its eyes until one stands as a statue (basilisk_stares >= 1, petrified_total >= 1), and
# three workers put by the statue chip it free in a burst of stone (statues_freed >= 1).
# Saves PNGs to OUT_DIR and fails if the UI state is not as expected.
# Usage: scripts/ui-basilisk-screenshots.sh [OUT_DIR]
set -euo pipefail
OUT="$(realpath -m "${1:-screenshots/ui}")"
mkdir -p "$OUT"
cd "$(dirname "$0")/.."
dotnet build game/Game.csproj -v q -nologo >/dev/null
[ -d game/.godot ] || godot --headless --path game --import >/dev/null 2>&1 || true

fail() { echo "UI basilisk test failed: $1" >&2; exit 1; }
field() { [[ "$1" =~ (^| )$2=([^ ]+) ]] && echo "${BASH_REMATCH[2]}"; }
LOG="$OUT/ui-basilisk.log"
xvfb-run -a -s "-screen 0 1600x900x24" \
  godot --path game --rendering-driver opengl3 -- --test-mode --input="
wait 20
key f1
looklair basilisk 20 32 9
wait 12
shot $OUT/ui-basilisk-den.png
spawn archer 168,404 3 0
spawn basilisk 179,404 1 7
ticks 4
lookbasilisk 110 28 10
wait 12
untilstone stare 1 1200
ticks 18
lookbasilisk 110 28 10
wait 2
shot $OUT/ui-basilisk-warning.png
untilstone stoning 1 2400
ticks 8
lookbasilisk 110 28 10
wait 2
shot $OUT/ui-basilisk-stare.png
print
untilstone statue 1 2400
ticks 6
lookbasilisk statue 110 22 7
wait 3
shot $OUT/ui-basilisk-statue.png
print
spawn worker statue 3 0
untilstone freed 1 1200
ticks 2
lookbasilisk statue 110 22 7
wait 1
shot $OUT/ui-basilisk-freed.png
print
" 2>&1 | grep -E "^(UI|Saved|Screenshot|Input script)" > "$LOG"
grep -oE "^(Saved.*|Input script.*)|(basilisk_stares|petrified_total|statues_freed|statues_now|stares_drawn|stoning_drawn|stone_bursts|glaring|caught_stone|staring_now)=[^ ]+" "$LOG" | tr "\n" " "; echo
! grep -q '^Input script' "$LOG" || fail "a scripted step found nothing to click"
mapfile -t UI < <(grep '^UI ' "$LOG")
[ "${#UI[@]}" -eq 3 ] || fail "expected 3 UI lines, got ${#UI[@]}"
[ "$(field "${UI[0]}" basilisk_stares)" -ge 1 ] || fail "the basilisk never fixed its stare: ${UI[0]}"
[ "$(field "${UI[0]}" stares_drawn)" -ge 1 ] || fail "no stare drawn: ${UI[0]}"
[ "$(field "${UI[0]}" stoning_drawn)" -ge 1 ] || fail "no stone drawn creeping over anyone: ${UI[0]}"
[ "$(field "${UI[0]}" glaring)" -ge 1 ] || fail "the basilisk never reared to stare: ${UI[0]}"
[ "$(field "${UI[1]}" petrified_total)" -ge 1 ] || fail "nobody was turned to stone: ${UI[1]}"
[ "$(field "${UI[1]}" statues_now)" -ge 1 ] || fail "no statue standing: ${UI[1]}"
[ "$(field "${UI[1]}" caught_stone)" -ge 1 ] || fail "no statue drawn held in stone: ${UI[1]}"
[ "$(field "${UI[2]}" statues_freed)" -ge 1 ] || fail "the workers never chipped the statue free: ${UI[2]}"
[ "$(field "${UI[2]}" stone_bursts)" -ge 1 ] || fail "no burst of stone drawn as it came free: ${UI[2]}"
for f in den warning stare statue freed; do [ -f "$OUT/ui-basilisk-$f.png" ] || fail "missing ui-basilisk-$f.png"; done
echo "UI basilisk screenshot test OK: $OUT"
