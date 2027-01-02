#!/usr/bin/env bash
# Scripted-input screenshot test for Clan Kage's plague. In test mode as Clan Kage with every tech: two shadow casters
# stand at the edge of a pit dug in open grass, a crowd of Settler spearmen stuck in it. The casters' bolts make the spearmen struck sick,
# and the sickness spreads through the crowd, drawn a sickly green.
# Saves PNGs to OUT_DIR and fails if the UI state is not as expected.
# Usage: scripts/ui-plague-screenshots.sh [OUT_DIR]
set -euo pipefail
OUT="$(realpath -m "${1:-screenshots/plague}")"
mkdir -p "$OUT"
cd "$(dirname "$0")/.."
dotnet build game/Game.csproj -v q -nologo >/dev/null
[ -d game/.godot ] || godot --headless --path game --import >/dev/null 2>&1 || true

fail() { echo "UI plague test failed: $1" >&2; exit 1; }
field() { [[ "$1" =~ (^| )$2=([^ ]+) ]] && echo "${BASH_REMATCH[2]}"; }

# Open grass south-east of the west town hall (152..176 x 393..412).
STEPS="
wait 20
clickui test_tab_world
clickui test_techs_0
print
blocks 173,g-3,410 179,g,415 Air
ticks 5
spawn shadow_caster 176,406 2
spawn spearman 176,412 9 1
ticks 20
ticks 110
camera 176,410 330 40 14
wait 3
print
shot $OUT/ui-plague-spreading.png
camera 176,410 330 36 8
wait 3
shot $OUT/ui-plague-close.png
"
LOG="$OUT/ui-plague.log"
xvfb-run -a -s "-screen 0 1600x900x24" \
  godot --path game --rendering-driver opengl3 -- --test-mode --factions=kage,settlers --input="$STEPS" 2>&1 \
  | grep -E "^(UI|Saved|Screenshot|Input script)" | tee "$LOG"

! grep -q '^Input script' "$LOG" || fail "a scripted step failed: $(grep '^Input script' "$LOG")"
mapfile -t UI < <(grep '^UI ' "$LOG")
[ "${#UI[@]}" -eq 2 ] || fail "expected 2 UI lines, got ${#UI[@]}"
[ "$(field "${UI[0]}" plague_struck)" -eq 0 ] || fail "sick before any bolt: ${UI[0]}"
[ "$(field "${UI[1]}" plague_struck)" -ge 1 ] || fail "no bolt made anyone sick: ${UI[1]}"
[ "$(field "${UI[1]}" plague_caught)" -ge 1 ] || fail "the plague did not spread: ${UI[1]}"
[ "$(field "${UI[1]}" plague_sick)" -ge 1 ] || fail "nobody sick at the shot: ${UI[1]}"
[ "$(field "${UI[1]}" sick_now)" -ge 1 ] || fail "the sick do not show it: ${UI[1]}"
[ "$(grep -c '^Saved screenshot' "$LOG")" -eq 2 ] || fail "missing screenshots"
echo "UI plague screenshot test OK: $OUT"
