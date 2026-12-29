#!/usr/bin/env bash
# Scripted-input screenshot test for harpies snatching soldiers (CombatSystem.Talons.cs; looks: UnitRenderer.Talons.cs,
# Detail/DetailedUnits.Talons.cs, CombatRenderer.Talons.cs). Seed 1234 in test mode: a harpy and a lone spearman on the
# grass east of the west start. The harpy dives, snatches him up (soldiers_snatched >= 1, talons_held >= 1), carries him
# off kicking high over the ground, drops him, and he lands hard (fall dust). Then a second spearman with archers near:
# the harpy is shot as it carries him and lets go (snatches_shot >= 1), feathers flying.
# Saves PNGs to OUT_DIR and fails if the UI state is not as expected.
# Usage: scripts/ui-talons-screenshots.sh [OUT_DIR]
set -euo pipefail
OUT="$(realpath -m "${1:-screenshots/ui}")"
mkdir -p "$OUT"
cd "$(dirname "$0")/.."
dotnet build game/Game.csproj -v q -nologo >/dev/null
[ -d game/.godot ] || godot --headless --path game --import >/dev/null 2>&1 || true

fail() { echo "UI talons test failed: $1" >&2; exit 1; }
field() { [[ "$1" =~ (^| )$2=([^ ]+) ]] && echo "${BASH_REMATCH[2]}"; }
LOG="$OUT/ui-talons.log"
xvfb-run -a -s "-screen 0 1600x900x24" \
  godot --path game --rendering-driver opengl3 -- --test-mode --input="
wait 20
camera 168,404 30 55 40
wait 5
key f1
key f5
spawn spearman 168,404 1 0
spawn harpy 168,411 1 7
untiltalons grab 1200
looktalons 200 30 14
wait 2
shot $OUT/ui-talons-grab.png
untiltalons carry 600
looktalons 200 28 18
wait 3
shot $OUT/ui-talons-carried.png
print
untiltalons land 600
looktalons 200 25 14
wait 2
shot $OUT/ui-talons-landed.png
print
spawn spearman 172,392 1 0
spawn harpy 172,399 1 7
untiltalons grab 1200
spawn archer 177,392 4 0
untiltalons shot 1800
looktalons 200 32 16
wait 3
shot $OUT/ui-talons-shot.png
print
" 2>&1 | grep -E "^(UI|Saved|Screenshot|Input script)" > "$LOG"
grep -oE "^(Saved.*|Input script.*)|(soldiers_snatched|snatches_shot|soldiers_dropped|talons_[a-z]+|talon_effects)=[^ ]+" "$LOG" | tr "\n" " "; echo
! grep -q '^Input script' "$LOG" || fail "a scripted step found nothing to click or timed out"
mapfile -t UI < <(grep '^UI ' "$LOG")
[ "${#UI[@]}" -eq 3 ] || fail "expected 3 UI lines, got ${#UI[@]}"
[ "$(field "${UI[0]}" soldiers_snatched)" -ge 1 ] && [ "$(field "${UI[0]}" talons_held)" -ge 1 ] && [ "$(field "${UI[0]}" talons_carrying)" -ge 1 ] || fail "no soldier drawn in a harpy's talons: ${UI[0]}"
[ "$(field "${UI[1]}" talons_landing)" -ge 1 ] && [ "$(field "${UI[1]}" talon_effects)" -ge 1 ] || fail "no landing drawn: ${UI[1]}"
[ "$(field "${UI[2]}" snatches_shot)" -ge 1 ] || fail "no harpy was shot into letting go: ${UI[2]}"
for f in grab carried landed shot; do [ -f "$OUT/ui-talons-$f.png" ] || fail "missing ui-talons-$f.png"; done
echo "UI talons screenshot test OK: $OUT"
