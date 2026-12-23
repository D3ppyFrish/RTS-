#!/usr/bin/env bash
# Scripted-input screenshot test for hero relics. In test mode as the Settlers, by day, a Marshal stands on open grass
# and takes up three hero relics: Earthsplitter, the Wyrmscale aegis and the Warlord's horn (their icons turn over its
# head). Orc spearmen are set down a little way off; the Marshal's horn sounds the charge as it goes for them, the
# aegis turns blows aside and the hammer's felling blows shake the ground round the fallen.
# Saves PNGs to OUT_DIR and fails if the UI state is not as expected.
# Usage: scripts/ui-hero-relics-screenshots.sh [OUT_DIR]
set -euo pipefail
OUT="$(realpath -m "${1:-screenshots/hero-relics}")"
mkdir -p "$OUT"
cd "$(dirname "$0")/.."
dotnet build game/Game.csproj -v q -nologo >/dev/null
[ -d game/.godot ] || godot --headless --path game --import >/dev/null 2>&1 || true

fail() { echo "UI hero relics test failed: $1" >&2; exit 1; }
field() { [[ "$1" =~ (^| )$2=([^ ]+) ]] && echo "${BASH_REMATCH[2]}"; }

# Open grass south-east of the west town hall (152..176 x 393..412).
STEPS="
wait 20
spawn marshal 160,401 1
spawn spearman 158,399 3
ticks 20
relic earthsplitter
relic wyrmscale_aegis
relic warlords_horn
ticks 4
camera 160,401 330 35 9
wait 3
print
shot $OUT/ui-hero-relics-borne.png
spawn spearman 170,401 6 1
ticks 30
camera 165,401 330 40 15
wait 2
print
shot $OUT/ui-hero-relics-charge.png
ticks 150
wait 2
print
shot $OUT/ui-hero-relics-fight.png
"
LOG="$OUT/ui-hero-relics.log"
xvfb-run -a -s "-screen 0 1600x900x24" \
  godot --path game --rendering-driver opengl3 -- --test-mode --factions=settlers,orcs --input="$STEPS" 2>&1 \
  | grep -E "^(UI|Saved|Screenshot|Input script)" | tee "$LOG"

! grep -q '^Input script' "$LOG" || fail "a scripted step failed: $(grep '^Input script' "$LOG")"
mapfile -t UI < <(grep '^UI ' "$LOG")
[ "${#UI[@]}" -eq 3 ] || fail "expected 3 UI lines, got ${#UI[@]}"
[ "$(field "${UI[0]}" hero_relics)" -eq 1 ] || fail "the Marshal did not take up its relics: ${UI[0]}"
[ "$(field "${UI[0]}" horns_sounded)" -eq 0 ] || fail "the horn sounded with nobody to charge: ${UI[0]}"
[ "$(field "${UI[2]}" horns_sounded)" -ge 1 ] || fail "the horn never sounded: ${UI[2]}"
[ "$(field "${UI[2]}" wards_turned)" -ge 1 ] || fail "the aegis turned no blow aside: ${UI[2]}"
[ "$(grep -c '^Saved screenshot' "$LOG")" -eq 3 ] || fail "missing screenshots"
echo "UI hero relics screenshot test OK: $OUT"
