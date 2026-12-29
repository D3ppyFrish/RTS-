#!/usr/bin/env bash
# Screenshot test for telling troops apart in a fight (issue #1): two --battle=16 armies at the usual playing
# distance. Before the fight no badges show; once your army attack-moves into the enemy, a small type badge in its
# side's colour shows over every unit fighting; holding the badge key (`) shows them over everyone; far out every
# unit has one as before. Saves PNGs to OUT_DIR and fails if the badges are not as expected.
# Usage: scripts/ui-badges-screenshots.sh [OUT_DIR] [FACTIONS]   (FACTIONS as --factions takes it, default settlers,orcs)
set -euo pipefail
OUT="$(realpath -m "${1:-screenshots/badges}")"
FACTIONS="${2:-settlers,orcs}"
mkdir -p "$OUT"
cd "$(dirname "$0")/.."
dotnet build game/Game.csproj -v q -nologo >/dev/null
[ -d game/.godot ] || godot --headless --path game --import >/dev/null 2>&1 || true

# Seed 1234, west of the map centre, as ui-combat: your army in two ranks at x 253..254, z 409..423, the enemy's at
# x 266..267. The usual playing view is pitch 50 at 60 metres; the fight shots look a little closer, at 45.
STEPS="
wait 20
camera 260,416 0 50 60
wait 5
print
shot $OUT/ui-badges-before.png
dragworld 248,g,406 257,g,427
wait 2
clickworld 274,g,420 right ctrl
ticks 110
camera 262,416 0 50 60
wait 3
print
shot $OUT/ui-badges-fight.png
camera 262,416 20 48 45
wait 3
shot $OUT/ui-badges-fight-close.png
keydown backtick
wait 3
print
shot $OUT/ui-badges-held.png
keyup backtick
camera 262,416 0 55 95
wait 5
print
shot $OUT/ui-badges-far.png
"
LOG="$OUT/ui-badges.log"
xvfb-run -a -s "-screen 0 1600x900x24" \
  godot --path game --rendering-driver opengl3 -- --trees=1 --focus=260,416 --battle=16 --factions="$FACTIONS" --input="$STEPS" 2>&1 \
  | grep -E "^(UI|Saved|Screenshot|Input script)" | tee "$LOG"

fail() { echo "UI badges test failed: $1" >&2; exit 1; }
field() { [[ "$1" =~ (^| )$2=([^ ]+) ]] && echo "${BASH_REMATCH[2]}"; }
! grep -q '^Input script' "$LOG" || fail "a scripted step failed: $(grep '^Input script' "$LOG")"
mapfile -t UI < <(grep '^UI ' "$LOG")
[ "${#UI[@]}" -eq 4 ] || fail "expected 4 UI lines, got ${#UI[@]}"
[ "$(field "${UI[0]}" icons)" -eq 0 ] || fail "badges show before the fight: ${UI[0]}"
[ "$(field "${UI[1]}" icons_fighting)" -ge 6 ] || fail "no badges over the fighting troops: ${UI[1]}"
[ "$(field "${UI[1]}" icons)" -eq "$(field "${UI[1]}" icons_fighting)" ] || fail "badges over troops not fighting: ${UI[1]}"
[ "$(field "${UI[2]}" icons)" -gt "$(field "${UI[1]}" icons)" ] || fail "holding the badge key does not show more: ${UI[2]}"
[ "$(field "${UI[3]}" icons)" -ge 20 ] || fail "badges do not show far out: ${UI[3]}"
[ "$(grep -c '^Saved screenshot' "$LOG")" -eq 5 ] || fail "missing screenshots"
echo "UI badges screenshot test OK: $OUT"
