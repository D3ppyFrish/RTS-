#!/usr/bin/env bash
# Scripted-input screenshot test for the players' flyers (data/units.json glider and skyreaver, the flyer role in
# data/roles.json; flight in UnitMovement.Flight.cs and CombatSystem.Flight.cs). Seed 1234 in test mode: by the west
# town (Settlers) four archers and two gliders are spawned, and on the grass east of them four of the Orcs' skyreavers.
# The flyers take wing (the script waits for two of them aloft, untilaloft, rather than a fixed time) and fight, the archers shoot the skyreavers (some fall: player_flyers fewer
# than the 6 at the start).
# Saves PNGs to OUT_DIR and fails if the UI state is not as expected.
# Usage: scripts/ui-flyer-screenshots.sh [OUT_DIR]
set -euo pipefail
OUT="$(realpath -m "${1:-screenshots/ui}")"
mkdir -p "$OUT"
cd "$(dirname "$0")/.."
dotnet build game/Game.csproj -v q -nologo >/dev/null
[ -d game/.godot ] || godot --headless --path game --import >/dev/null 2>&1 || true

fail() { echo "UI flyer test failed: $1" >&2; exit 1; }
field() { [[ "$1" =~ (^| )$2=([^ ]+) ]] && echo "${BASH_REMATCH[2]}"; }
LOG="$OUT/ui-flyer.log"
# Seed 1234, west start: town hall at 128..134 x 381..387 and open grass south-east of it (152..176 x 393..412).
xvfb-run -a -s "-screen 0 1600x900x24" \
  godot --path game --rendering-driver opengl3 -- --test-mode --input="
wait 20
camera 150,398 30 50 26
wait 5
spawn archer 141,396 4
spawn glider 144,401 2
spawn skyreaver 160,404 4 1
key escape
key f1
key f5
untilaloft 2 900
print
lookflyers 250 12 16
wait 10
shot $OUT/ui-flyer-diving.png
ticks 20
lookflyers 160 10 12
wait 10
shot $OUT/ui-flyer-close.png
ticks 400
print
camera 147,400 30 45 22
wait 10
shot $OUT/ui-flyer-shot-down.png
" 2>&1 | grep -E "^(UI|Saved|Screenshot|Input script)" > "$LOG"
grep -oE "^(Saved.*|Input script.*)|(player_flyers|player_flying)=[^ ]+" "$LOG" | tr "\n" " "; echo
! grep -q '^Input script' "$LOG" || fail "a scripted step found nothing to click"
mapfile -t UI < <(grep '^UI ' "$LOG")
[ "${#UI[@]}" -eq 2 ] || fail "expected 2 UI lines, got ${#UI[@]}"
A="$(field "${UI[0]}" player_flyers)"; B="$(field "${UI[1]}" player_flyers)"
[ "$A" -eq 6 ] || fail "the gliders and skyreavers were not all placed: player_flyers=$A"
[ "$(field "${UI[0]}" player_flying)" -ge 2 ] || fail "the flyers are not taking off: player_flying=$(field "${UI[0]}" player_flying)"
[ "$B" -lt "$A" ] || fail "no flyer was brought down: player_flyers=$B"
for f in diving close shot-down; do [ -f "$OUT/ui-flyer-$f.png" ] || fail "missing ui-flyer-$f.png"; done
echo "UI flyer screenshot test OK: $OUT"
