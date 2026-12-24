#!/usr/bin/env bash
# Scripted-input screenshot test for how a heal looks (CombatRenderer.Heals.cs, UnitRenderer.Tends): a knight of
# yours stands its ground under an enemy archer's arrows with a healer of yours behind it (--duels, the knight given
# company), watched from as close as the camera goes. Before each heal the healer turns to the knight and lifts its
# staff, light gathering at its head; the heal crosses to the knight as a light, a ring opens on the ground under it
# and motes wind up round it. The heals drawn and the frames the light was drawn gathering are counted. Saves PNGs
# to OUT_DIR and fails if the UI state is not as expected.
# Usage: scripts/ui-heal-screenshots.sh [OUT_DIR]
set -euo pipefail
OUT="$(realpath -m "${1:-screenshots/heal}")"
mkdir -p "$OUT"
cd "$(dirname "$0")/.."
dotnet build game/Game.csproj -v q -nologo >/dev/null
[ -d game/.godot ] || godot --headless --path game --import >/dev/null 2>&1 || true

fail() { echo "UI heal test failed: $1" >&2; exit 1; }
field() { [[ "$1" =~ (^| )$2=([^ ]+) ]] && echo "${BASH_REMATCH[2]}"; }

# Seed 1234, the open grass south-east of the west start: the knight stands at 137,404 with its healer at 135,405
# and the archer at 144,404. A healer heals every 40 ticks, the most hurt of its side within 6 columns, and its
# staff is only drawn lifted, and the light at it only counted, for one drawn in detail: the camera is as close as
# it goes. The match has run some 60 ticks by the first print (the frames the game takes to start), so the knight
# may have been healed once by then; 326 ticks on (some eight chances, the knight blocking many of the arrows), the healer
# has healed it at least twice more.
STEPS="
wait 20
camera 136,404 -25 30 6
ticks 4
print
ticks 326
print
shot $OUT/ui-heal.png
"
LOG="$OUT/ui-heal.log"
xvfb-run -a -s "-screen 0 1600x900x24" \
  godot --path game --rendering-driver opengl3 -- --hud=off --focus=140,404 --duels=knight+healer:archer:7 --input="$STEPS" 2>&1 \
  | grep -E "^(UI|Saved|Screenshot|Input script)" | tee "$LOG"

! grep -q '^Input script' "$LOG" || fail "a scripted step failed: $(grep '^Input script' "$LOG")"
mapfile -t UI < <(grep '^UI ' "$LOG")
[ "${#UI[@]}" -eq 2 ] || fail "expected 2 UI lines, got ${#UI[@]}"
[ "$(field "${UI[1]}" effects)" -ge 3 ] || fail "the archer did not shoot: ${UI[1]}"
[ "$(field "${UI[1]}" heals)" -ge "$(( $(field "${UI[0]}" heals) + 2 ))" ] || fail "the healer's heals were not drawn: ${UI[1]}"
[ "$(field "${UI[1]}" heal_gathered)" -gt "$(field "${UI[0]}" heal_gathered)" ] || fail "no light gathered at the healer's staff before a heal: ${UI[1]}"
[ "$(grep -c '^Saved screenshot' "$LOG")" -eq 1 ] || fail "missing screenshots"
echo "UI heal screenshot test OK: $OUT"
