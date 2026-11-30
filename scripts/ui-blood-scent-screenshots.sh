#!/usr/bin/env bash
# Scripted-input screenshot test for the Reptilians' Blood in the water. In test mode as the Reptilians with every
# tech, by day: two marsh shamans flood a line of grass into a shallow pool (Ctrl+Y) and scale guards walk into it and
# lie in wait. Settler spearmen are set down on the bank a little off, further than a lurker springs from, and the
# guards let them be. A blowpiper of ours darts them; their wounds bleed, the brood in the water scents them, and the
# guards come up out of the pool after them as they go for the blowpiper by the pool. Saves PNGs to OUT_DIR and fails if the UI state is not as expected.
# Usage: scripts/ui-blood-scent-screenshots.sh [OUT_DIR]
set -euo pipefail
OUT="$(realpath -m "${1:-screenshots/blood-scent}")"
mkdir -p "$OUT"
cd "$(dirname "$0")/.."
dotnet build game/Game.csproj -v q -nologo >/dev/null
[ -d game/.godot ] || godot --headless --path game --import >/dev/null 2>&1 || true

fail() { echo "UI blood scent test failed: $1" >&2; exit 1; }
field() { [[ "$1" =~ (^| )$2=([^ ]+) ]] && echo "${BASH_REMATCH[2]}"; }

# Open grass south-east of the west town hall (152..176 x 393..412): the shamans flood a line along z = 402.
STEPS="
wait 20
clickui test_tab_world
clickui test_techs_0
ticks 4
spawn marsh_shaman 158,396 2
ticks 10
camera 160,398 0 45 16
wait 3
dragworld 153,g,391 164,g,401
wait 2
key ctrl+y
wait 2
mouseworld 155,g,402
down here
mouseworld 165,g,402
wait 1
up here
ticks 10
spawn scale_guard 160,402 3
ticks 60
spawn spearman 168,409 3 1
ticks 20
print
camera 163,404 20 42 16
wait 3
shot $OUT/ui-blood-scent-before.png
spawn blowpiper 167,402 1
ticks 60
print
camera 164,405 20 42 16
wait 3
shot $OUT/ui-blood-scent-hunt.png
"
LOG="$OUT/ui-blood-scent.log"
xvfb-run -a -s "-screen 0 1600x900x24" \
  godot --path game --rendering-driver opengl3 -- --test-mode --factions=reptilians,settlers --input="$STEPS" 2>&1 \
  | grep -E "^(UI|Saved|Screenshot|Input script)" | tee "$LOG"

! grep -q '^Input script' "$LOG" || fail "a scripted step failed: $(grep '^Input script' "$LOG")"
mapfile -t UI < <(grep '^UI ' "$LOG")
[ "${#UI[@]}" -eq 2 ] || fail "expected 2 UI lines, got ${#UI[@]}"
[ "$(field "${UI[0]}" floods)" -eq 1 ] || fail "the ground did not flood: ${UI[0]}"
[ "$(field "${UI[0]}" lurking)" -ge 2 ] || fail "no scale guards lie in wait in the water: ${UI[0]}"
[ "$(field "${UI[0]}" scentings)" -eq 0 ] || fail "enemies scented before any bled: ${UI[0]}"
[ "$(field "${UI[1]}" scentings)" -ge 1 ] || fail "no bleeding enemy was scented: ${UI[1]}"
[ "$(field "${UI[1]}" lurking)" -lt "$(field "${UI[0]}" lurking)" ] || fail "no guard came out of the water: ${UI[1]}"
[ "$(grep -c '^Saved screenshot' "$LOG")" -eq 2 ] || fail "missing screenshots"
echo "UI blood scent screenshot test OK: $OUT"
