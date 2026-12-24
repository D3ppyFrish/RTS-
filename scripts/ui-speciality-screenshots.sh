#!/usr/bin/env bash
# Scripted-input screenshot test for town specialities (EconomySystem.Specialities.cs): in test mode on the default
# map, your town starts with none and no banner; the test panel's World page makes it a renowned Forge town, which
# raises two ember-orange banners by the hall, and the hall's panel says what the speciality gives. Saves PNGs to
# OUT_DIR and fails if the UI state is not as expected.
# Usage: scripts/ui-speciality-screenshots.sh [OUT_DIR]
set -euo pipefail
OUT="$(realpath -m "${1:-screenshots/speciality}")"
mkdir -p "$OUT"
cd "$(dirname "$0")/.."
dotnet build game/Game.csproj -v q -nologo >/dev/null
[ -d game/.godot ] || godot --headless --path game --import >/dev/null 2>&1 || true

STEPS="
wait 20
camera start0 35 50 40
wait 3
print
clickui test_tab_world
clickui test_speciality_forge
ticks 210
key escape
wait 3
print
shot $OUT/ui-speciality-forge.png
camera start0 20 38 24
wait 3
shot $OUT/ui-speciality-banner-close.png
clickui test_tab_world
key f1
clickworld 131,g,384
wait 3
shot $OUT/ui-speciality-hall-panel.png
"
LOG="$OUT/ui-speciality.log"
xvfb-run -a -s "-screen 0 1600x900x24" \
  godot --path game --rendering-driver opengl3 -- --test-mode --input="$STEPS" 2>&1 \
  | grep -E "^(UI|Saved|Screenshot|Input script)" | tee "$LOG"

fail() { echo "UI speciality test failed: $1" >&2; exit 1; }
field() { [[ "$1" =~ (^| )$2=([^ ]+) ]] && echo "${BASH_REMATCH[2]}"; }
mapfile -t UI < <(grep '^UI ' "$LOG")
[ "${#UI[@]}" -eq 2 ] || fail "expected 2 UI lines, got ${#UI[@]}"
[ "$(field "${UI[0]}" town_speciality)" = "none:0" ] || fail "the town had a speciality at the start: ${UI[0]}"
[ "$(field "${UI[0]}" speciality_banners)" -eq 0 ] || fail "a banner before any speciality: ${UI[0]}"
[ "$(field "${UI[1]}" town_speciality)" = "forge:2" ] || fail "the test panel did not make a renowned Forge town: ${UI[1]}"
[ "$(field "${UI[1]}" speciality_banners)" -eq 2 ] || fail "a renowned town flies two banners: ${UI[1]}"
[ "$(grep -c '^Saved screenshot' "$LOG")" -eq 3 ] || fail "missing screenshots"
echo "UI speciality screenshot test OK: $OUT"
