#!/usr/bin/env bash
# Scripted-input screenshot test for Clan Kage's Curse of ruin. In test mode as Clan Kage with every tech: an enemy
# barracks stands on open grass, a shadow caster is selected, the Curse of ruin button is pressed and the barracks
# clicked; the barracks is cursed (violet motes rise up its walls, and its panel says every hit deals more and it cannot
# be repaired).
# Saves PNGs to OUT_DIR and fails if the UI state is not as expected.
# Usage: scripts/ui-curse-screenshots.sh [OUT_DIR]
set -euo pipefail
OUT="$(realpath -m "${1:-screenshots/curse}")"
mkdir -p "$OUT"
cd "$(dirname "$0")/.."
dotnet build game/Game.csproj -v q -nologo >/dev/null
[ -d game/.godot ] || godot --headless --path game --import >/dev/null 2>&1 || true

fail() { echo "UI curse test failed: $1" >&2; exit 1; }
field() { [[ "$1" =~ (^| )$2=([^ ]+) ]] && echo "${BASH_REMATCH[2]}"; }

# Open grass south-east of the west town hall (152..176 x 393..412): the enemy's barracks covers 166..171 x 394..398.
STEPS="
wait 20
clickui test_tab_world
clickui test_techs_0
building barracks 166,394 1
spawn shadow_caster 160,403 1
ticks 40
camera 163,400 330 40 18
wait 3
dragworld 158,g,401 162,g,405
wait 2
print
clickui curse
wait 1
clickworld 168,g,396
ticks 10
print
camera 166,399 330 38 14
wait 3
shot $OUT/ui-curse-cast.png
clickworld 168,g,396
wait 2
print
shot $OUT/ui-curse-panel.png
"
LOG="$OUT/ui-curse.log"
xvfb-run -a -s "-screen 0 1600x900x24" \
  godot --path game --rendering-driver opengl3 -- --test-mode --factions=kage,settlers --input="$STEPS" 2>&1 \
  | grep -E "^(UI|Saved|Screenshot|Input script)" | tee "$LOG"

! grep -q '^Input script' "$LOG" || fail "a scripted step failed: $(grep '^Input script' "$LOG")"
mapfile -t UI < <(grep '^UI ' "$LOG")
[ "${#UI[@]}" -eq 3 ] || fail "expected 3 UI lines, got ${#UI[@]}"
[ "$(field "${UI[0]}" cursers)" -ge 1 ] || fail "no shadow caster selected: ${UI[0]}"
[ "$(field "${UI[0]}" curses)" -eq 0 ] || fail "a curse before the button: ${UI[0]}"
[ "$(field "${UI[1]}" curses)" -ge 1 ] || fail "the Curse of ruin button cursed nothing: ${UI[1]}"
[ "$(field "${UI[1]}" cursed)" -ge 1 ] || fail "no building cursed: ${UI[1]}"
[ "$(field "${UI[2]}" cursed)" -ge 1 ] || fail "the curse lifted too soon: ${UI[2]}"
[ "$(grep -c '^Saved screenshot' "$LOG")" -eq 2 ] || fail "missing screenshots"
echo "UI curse screenshot test OK: $OUT"
