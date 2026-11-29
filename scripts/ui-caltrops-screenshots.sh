#!/usr/bin/env bash
# Scripted-input screenshot test for Clan Kage's caltrops. In test mode as Clan Kage with every tech: shuriken throwers on
# open grass are selected, the Caltrops button scatters iron spikes at their feet, they step back north, then shoot at
# Settler spearmen to the south, who charge them across the spikes, cut and limping.
# Saves PNGs to OUT_DIR and fails if the UI state is not as expected.
# Usage: scripts/ui-caltrops-screenshots.sh [OUT_DIR]
set -euo pipefail
OUT="$(realpath -m "${1:-screenshots/caltrops}")"
mkdir -p "$OUT"
cd "$(dirname "$0")/.."
dotnet build game/Game.csproj -v q -nologo >/dev/null
[ -d game/.godot ] || godot --headless --path game --import >/dev/null 2>&1 || true

fail() { echo "UI caltrops test failed: $1" >&2; exit 1; }
field() { [[ "$1" =~ (^| )$2=([^ ]+) ]] && echo "${BASH_REMATCH[2]}"; }

# Open grass south-east of the west town hall (152..176 x 393..412).
STEPS="
wait 20
clickui test_tab_world
clickui test_techs_0
spawn shuriken_thrower 160,400 3
ticks 5
camera 160,401 330 40 14
wait 3
dragworld 156,g,396 164,g,404
wait 2
print
clickui caltrops
ticks 3
print
clickworld 160,g,396 right
ticks 30
camera 160,400 330 30 9
wait 3
shot $OUT/ui-caltrops-scattered.png
spawn spearman 160,407 2 1
ticks 2
clickworld 160,g,407 right
ticks 120
print
camera 160,397 330 40 15
wait 3
shot $OUT/ui-caltrops-chase.png
"
LOG="$OUT/ui-caltrops.log"
xvfb-run -a -s "-screen 0 1600x900x24" \
  godot --path game --rendering-driver opengl3 -- --test-mode --factions=kage,settlers --input="$STEPS" 2>&1 \
  | grep -E "^(UI|Saved|Screenshot|Input script)" | tee "$LOG"

! grep -q '^Input script' "$LOG" || fail "a scripted step failed: $(grep '^Input script' "$LOG")"
mapfile -t UI < <(grep '^UI ' "$LOG")
[ "${#UI[@]}" -eq 3 ] || fail "expected 3 UI lines, got ${#UI[@]}"
[ "$(field "${UI[0]}" selected)" -ge 1 ] || fail "no shuriken throwers selected: ${UI[0]}"
[ "$(field "${UI[0]}" caltrops_scattered)" -eq 0 ] || fail "caltrops scattered before the button: ${UI[0]}"
[ "$(field "${UI[1]}" caltrops_scattered)" -ge 1 ] || fail "the Caltrops button scattered nothing: ${UI[1]}"
[ "$(field "${UI[1]}" caltrops)" -ge 1 ] || fail "no caltrops on the ground: ${UI[1]}"
[ "$(field "${UI[2]}" caltrop_cuts)" -ge 1 ] || fail "nobody was cut by the caltrops: ${UI[2]}"
[ "$(grep -c '^Saved screenshot' "$LOG")" -eq 2 ] || fail "missing screenshots"
echo "UI caltrops screenshot test OK: $OUT"
