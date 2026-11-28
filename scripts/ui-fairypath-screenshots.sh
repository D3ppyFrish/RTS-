#!/usr/bin/env bash
# Scripted-input screenshot test for the Fey's Fairy paths. In test mode as the Fey with every tech: two fairy rings on
# open grass, a band of sprites stands by the first, they are selected, the Fairy path button is pressed and the second ring clicked,
# and the sprites by the first ring (only they) step out round the second in a swirl of fey light.
# Saves PNGs to OUT_DIR and fails if the UI state is not as expected.
# Usage: scripts/ui-fairypath-screenshots.sh [OUT_DIR]
set -euo pipefail
OUT="$(realpath -m "${1:-screenshots/fairypath}")"
mkdir -p "$OUT"
cd "$(dirname "$0")/.."
dotnet build game/Game.csproj -v q -nologo >/dev/null
[ -d game/.godot ] || godot --headless --path game --import >/dev/null 2>&1 || true

fail() { echo "UI fairy path test failed: $1" >&2; exit 1; }
field() { [[ "$1" =~ (^| )$2=([^ ]+) ]] && echo "${BASH_REMATCH[2]}"; }

# Open grass south-east of the west town hall (152..176 x 393..412): one ring at 154..156 x 395..397, the other at
# 170..172 x 407..409.
STEPS="
wait 20
clickui test_tab_world
clickui test_techs_0
building fairy_ring 154,395
building fairy_ring 170,407
spawn sprite 158,395
spawn sprite 159,396
spawn sprite 158,397
spawn sprite 159,398
ticks 20
camera 158,398 330 40 14
wait 3
dragworld 163,g,401 150,g,391
wait 2
print
shot $OUT/ui-fairypath-before.png
clickui fairy_path
wait 1
clickworld 171,g,408
ticks 4
print
camera 166,404 330 38 16
wait 2
shot $OUT/ui-fairypath-arrived.png
"
LOG="$OUT/ui-fairypath.log"
xvfb-run -a -s "-screen 0 1600x900x24" \
  godot --path game --rendering-driver opengl3 -- --test-mode --factions=fey,settlers --input="$STEPS" 2>&1 \
  | grep -E "^(UI|Saved|Screenshot|Input script)" | tee "$LOG"

! grep -q '^Input script' "$LOG" || fail "a scripted step failed: $(grep '^Input script' "$LOG")"
mapfile -t UI < <(grep '^UI ' "$LOG")
[ "${#UI[@]}" -eq 2 ] || fail "expected 2 UI lines, got ${#UI[@]}"
[ "$(field "${UI[0]}" pathfarers)" -ge 1 ] || fail "no sprite selected that could take the paths: ${UI[0]}"
[ "$(field "${UI[0]}" fairy_paths)" -eq 0 ] || fail "paths taken before the button: ${UI[0]}"
[ "$(field "${UI[1]}" fairy_paths)" -ge 1 ] || fail "the Fairy path tool took nobody through: ${UI[1]}"
[ "$(field "${UI[1]}" units_pathed)" -ge 4 ] || fail "too few units went through: ${UI[1]}"
[ "$(field "${UI[1]}" units_pathed)" -le 12 ] || fail "units far from the ring went through: ${UI[1]}"
[ "$(grep -c '^Saved screenshot' "$LOG")" -eq 2 ] || fail "missing screenshots"
echo "UI fairy path screenshot test OK: $OUT"
