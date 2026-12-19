#!/usr/bin/env bash
# Scripted-input screenshot test for the Orcs' beast mounts. In test mode as the Orcs: tuskers (orcs on wild boars they
# beat) charge a line of Settler spearmen from a run and gore them, knocking them down, and a giant rider (an orc on a
# stone giant it beat) wades in after them. Saves PNGs to OUT_DIR and fails if the UI state is not as expected.
# Usage: scripts/ui-mounts-screenshots.sh [OUT_DIR]
set -euo pipefail
OUT="$(realpath -m "${1:-screenshots/mounts}")"
mkdir -p "$OUT"
cd "$(dirname "$0")/.."
dotnet build game/Game.csproj -v q -nologo >/dev/null
[ -d game/.godot ] || godot --headless --path game --import >/dev/null 2>&1 || true

fail() { echo "UI beast mounts test failed: $1" >&2; exit 1; }
field() { [[ "$1" =~ (^| )$2=([^ ]+) ]] && echo "${BASH_REMATCH[2]}"; }

# Seed 1234: open grass south-east of the west town hall (152..176 x 393..412). The Settler spearmen stand 16 columns
# east of the tuskers, too far for either side to see the other; the tuskers are picked and sent at them (an attack move)
# so they charge in from a long run, well past the 6 columns a gore needs, whatever unit numbers the map dealt out. The
# giant rider comes behind them on its own.
STEPS="
wait 20
clickui test_tab_world
spawn tusker 156,398 3
spawn giant_rider 154,402 1
ticks 5
camera 160,400 20 40 18
wait 3
print
shot $OUT/ui-mounts-before.png
spawn spearman 172,398 4 1
ticks 2
clickunit 2
clickunit 3 shift
clickunit 4 shift
clickworld 171,g,398 right ctrl
ticks 70
print
wait 5
shot $OUT/ui-mounts-gore.png
camera 168,398 300 25 9
wait 5
shot $OUT/ui-mounts-close.png
camera 158,402 240 20 14
wait 5
shot $OUT/ui-mounts-giant.png
"
LOG="$OUT/ui-mounts.log"
xvfb-run -a -s "-screen 0 1600x900x24" \
  godot --path game --rendering-driver opengl3 -- --test-mode --factions=orcs,settlers --input="$STEPS" 2>&1 \
  | grep -E "^(UI|Saved|Screenshot|Input script)" | tee "$LOG"

! grep -q '^Input script' "$LOG" || fail "a scripted step failed: $(grep '^Input script' "$LOG")"
mapfile -t UI < <(grep '^UI ' "$LOG")
[ "${#UI[@]}" -eq 2 ] || fail "expected 2 UI lines, got ${#UI[@]}"
[ "$(field "${UI[0]}" gores)" -eq 0 ] || fail "a tusker gored before anyone came: ${UI[0]}"
[ "$(field "${UI[1]}" gores)" -ge 1 ] || fail "no tusker gored a spearman: ${UI[1]}"
[ "$(grep -c '^Saved screenshot' "$LOG")" -eq 4 ] || fail "missing screenshots"
echo "UI beast mounts screenshot test OK: $OUT"
