#!/usr/bin/env bash
# Scripted-input screenshot test for cavalry charges (CombatSystem.Charges.cs), in test mode, on the open grass south-east
# of your town hall. Your riders gallop in from far off at a knot of enemy archers and knights: a shot as they gallop
# (dust kicked up behind them), one as the first charge lands (the flash, the shock of dust thrown forward, foes thrown
# back and bowled over), and one once a rider has wheeled out of the melee to charge again. Each shot is taken paused and
# the state printed. Saves PNGs to OUT_DIR and fails if the UI state is not as expected.
# Usage: scripts/ui-charge-screenshots.sh [OUT_DIR]
set -euo pipefail
OUT="$(realpath -m "${1:-screenshots/charges}")"
mkdir -p "$OUT"
cd "$(dirname "$0")/.."
dotnet build game/Game.csproj -v q -nologo >/dev/null
[ -d game/.godot ] || godot --headless --path game --import >/dev/null 2>&1 || true

fail() { echo "UI charge test failed: $1" >&2; exit 1; }
field() { [[ "$1" =~ (^| )$2=([^ ]+) ]] && echo "${BASH_REMATCH[2]}"; }
shot() { printf 'key space\nwait 3\nshot %s\nprint\nkey space\n' "$OUT/ui-charge-$1.png"; }
LOG="$OUT/ui-charge.log"
: > "$LOG"
# Seed 1234, west start: the open grass round 162,400.
xvfb-run -a -s "-screen 0 1600x900x24" \
  godot --path game --rendering-driver opengl3 -- --test-mode --input="
wait 20
camera 166,400 20 46 12
key f1
key f5
wait 5
spawn archer 172,398 3 1
spawn knight 171,402 3 1
spawn rider 150,400 5
ticks 2
charge 0 150,400 178,400
ticks 30
$(shot gallop)
untilteam impact 1
ticks 2
$(shot impact)
untilteam wheel 1
ticks 10
$(shot wheel)
" 2>&1 | grep -E "^(UI|Saved|Screenshot|Input script)" >> "$LOG"
cat "$LOG"
mapfile -t states < <(grep '^UI tick' "$LOG")
[ "${#states[@]}" -eq 3 ] || fail "expected 3 printed states, got ${#states[@]}"
[ "$(field "${states[0]}" charge_trails)" -gt 0 ] || fail "no rider drawn galloping in"
[ "$(field "${states[1]}" charges)" -gt 0 ] || fail "no charge landed"
[ "$(field "${states[1]}" knocked_flat)" -gt 0 ] || fail "nobody drawn knocked off their feet by the charge"
[ "$(field "${states[2]}" wheels)" -gt 0 ] || fail "no rider wheeled out"
for f in gallop impact wheel; do [ -s "$OUT/ui-charge-$f.png" ] || fail "missing ui-charge-$f.png"; done
echo "UI charge test passed: $OUT"
