#!/usr/bin/env bash
# Scripted-input screenshot test for combo moves (CombatSystem.Combos.cs), in test mode: your spearmen, archers and
# riders on the open grass south-east of your town hall meet enemy riders and archers. A spearman checks a rider's
# charge and your riders counter-charge it, a foot soldier stands cover for an archer under fire and catches the
# shots, and a reeling foe is finished by a second soldier. Each shot is taken paused, right as the combo goes off,
# and the state printed. Saves PNGs to OUT_DIR and fails if the UI state is not as expected.
# Usage: scripts/ui-teamwork-screenshots.sh [OUT_DIR]
set -euo pipefail
OUT="$(realpath -m "${1:-screenshots/teamwork}")"
mkdir -p "$OUT"
cd "$(dirname "$0")/.."
dotnet build game/Game.csproj -v q -nologo >/dev/null
[ -d game/.godot ] || godot --headless --path game --import >/dev/null 2>&1 || true

fail() { echo "UI teamwork test failed: $1" >&2; exit 1; }
field() { [[ "$1" =~ (^| )$2=([^ ]+) ]] && echo "${BASH_REMATCH[2]}"; }

# Seed 1234, west start: the open grass round 162,400.
STEPS="
wait 20
camera 164,400 18 40 14
key f1
key f5
wait 5
spawn spearman 160,398 4
spawn archer 157,395 3
spawn rider 154,401 2
spawn rider 174,399 3 1
spawn archer 173,405 2 1
untilteam check 1
key space
wait 3
shot $OUT/ui-teamwork-check.png
print
key space
untilteam cover 1
key space
wait 3
shot $OUT/ui-teamwork-cover.png
print
key space
untilteam finisher 1
ticks 2
key space
wait 3
shot $OUT/ui-teamwork-finisher.png
print
key space
"
LOG="$OUT/ui-teamwork.log"
xvfb-run -a -s "-screen 0 1600x900x24" \
  godot --path game --rendering-driver opengl3 -- --test-mode --input="$STEPS" 2>&1 \
  | grep -E "^(UI|Saved|Screenshot|Input script)" > "$LOG"
grep -E "^(Saved|Screenshot|Input script)" "$LOG" || true

! grep -q '^Input script' "$LOG" || fail "a scripted step failed: $(grep '^Input script' "$LOG")"
mapfile -t UI < <(grep '^UI ' "$LOG")
[ "${#UI[@]}" -eq 3 ] || fail "expected 3 UI lines, got ${#UI[@]}"
[ "$(field "${UI[0]}" spear_checks)" -ge 1 ] || fail "no spear checked a charge: ${UI[0]}"
[ "$(field "${UI[1]}" shield_covers)" -ge 1 ] || fail "no shot was caught on a cover's shield: ${UI[1]}"
[ "$(field "${UI[2]}" combo_finishers)" -ge 1 ] || fail "no finisher: ${UI[2]}"
[ "$(field "${UI[2]}" team_moves)" -ge 1 ] || fail "no combo moves drawn: ${UI[2]}"
[ "$(grep -c '^Saved screenshot' "$LOG")" -eq 3 ] || fail "missing screenshots"
echo "UI teamwork screenshot test OK: $OUT"
