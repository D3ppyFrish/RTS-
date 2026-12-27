#!/usr/bin/env bash
# Scripted-input screenshot test for armies training counters (ArmySystem.Counter.cs). Seed 1234 in test mode, a battle
# setup (--battle=8) at 260,416 and a barracks of yours to the south: you select your eight soldiers and press F8 (army
# 1), press Counter (which keeps it up to strength too), rally the barracks to it, and five enemy riders ride in. It
# charges; its losses are trained again at the barracks as spearmen, the kind that beats riders, and the army
# panel and an alert say so. Saves PNGs to OUT_DIR and fails if the UI state is not as expected.
# Usage: scripts/ui-army-counter-screenshots.sh [OUT_DIR]
set -euo pipefail
OUT="$(realpath -m "${1:-screenshots/army-counter}")"
mkdir -p "$OUT"
cd "$(dirname "$0")/.."
dotnet build game/Game.csproj -v q -nologo >/dev/null
[ -d game/.godot ] || godot --headless --path game --import >/dev/null 2>&1 || true

fail() { echo "UI army counter test failed: $1" >&2; exit 1; }
field() { [[ "$1" =~ (^| )$2=([^ ]+) ]] && echo "${BASH_REMATCH[2]}"; }

# Your soldiers stand at x 254, z 409..423; the enemy's at x 266. The barracks goes down with its corner at 258,432, south of them.
STEPS="
wait 20
building barracks 258,432
building house 266,433
building house 271,433
building house 276,433
camera 252,410 0 55 34
wait 5
dragworld 248,g,404 258,g,428
wait 2
key f8
ticks 2
clickui army_more
ticks 2
clickui army_counter
ticks 2
clickworld 260,g,434
ticks 2
clickui rally_army
ticks 2
print
spawn rider 272,412 5 1
dragworld 248,g,404 258,g,428
ticks 2
print
clickui army_charge
ticks 300
mouseworld 300,g,380
wait 2
print
shot $OUT/ui-army-counter.png
"
LOG="$OUT/ui-army-counter.log"
xvfb-run -a -s "-screen 0 1600x900x24" \
  godot --path game --rendering-driver opengl3 -- --test-mode --seed=1234 --focus=260,416 --battle=8 --input="$STEPS" 2>&1 \
  | grep -E "^(UI|Saved|Screenshot|Input script)" | tee "$LOG"

! grep -q '^Input script' "$LOG" || fail "a scripted step found nothing to click"
mapfile -t UI < <(grep '^UI ' "$LOG")
[ "${#UI[@]}" -eq 3 ] || fail "expected 3 UI lines, got ${#UI[@]}"
[ "$(field "${UI[0]}" building)" = barracks ] && [ "$(field "${UI[0]}" rally_army)" -ge 1 ] || fail "the barracks does not reinforce the army: ${UI[0]}"
[ "$(field "${UI[1]}" army_counters)" -eq 1 ] && [ "$(field "${UI[1]}" army_kept)" -eq 8 ] || fail "Counter did not turn on and keep the army at its eight: ${UI[1]}"
# The alert says the army trains counters; the panel shows spearmen while any of the army is left to select (the
# whole eight can fall to the riders and the enemy line before the first spearman is out of the barracks).
[[ ",$(field "${UI[2]}" alert_kinds)," == *,ArmyCounters,* ]] || fail "no alert that the army trains counters: ${UI[2]}"
[ "$(field "${UI[2]}" selected)" -eq 0 ] || [ "$(field "${UI[2]}" army_counter)" = spearman ] \
  || fail "the army does not train spearmen against the riders: ${UI[2]}"
[[ "$(field "${UI[2]}" alert_kinds)" == *ArmyCounters* ]] || fail "no alert says what the army trains and why: ${UI[2]}"
[ "$(grep -c '^Saved screenshot' "$LOG")" -eq 1 ] || fail "missing screenshot"
echo "UI army counter screenshot test OK: $OUT"
