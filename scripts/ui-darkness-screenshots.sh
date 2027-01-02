#!/usr/bin/env bash
# Scripted-input screenshot test for Clan Kage's Blinding dark. In test mode as Clan Kage with every tech, by day: a shadow
# caster stands on open grass and is selected and set to hold its ground (so it stays out of its own reach of them), three enemy archers are set down 9 columns off, the Blinding dark button
# is pressed and the archers are clicked; a pall of darkness falls on them and they are blinded, so they cannot shoot
# the caster out of it.
# Saves PNGs to OUT_DIR and fails if the UI state is not as expected.
# Usage: scripts/ui-darkness-screenshots.sh [OUT_DIR]
set -euo pipefail
OUT="$(realpath -m "${1:-screenshots/darkness}")"
mkdir -p "$OUT"
cd "$(dirname "$0")/.."
dotnet build game/Game.csproj -v q -nologo >/dev/null
[ -d game/.godot ] || godot --headless --path game --import >/dev/null 2>&1 || true

fail() { echo "UI darkness test failed: $1" >&2; exit 1; }
field() { [[ "$1" =~ (^| )$2=([^ ]+) ]] && echo "${BASH_REMATCH[2]}"; }

# Open grass south-east of the west town hall (152..176 x 393..412).
STEPS="
wait 20
clickui test_tab_world
clickui test_techs_0
spawn shadow_caster 160,401 1
ticks 20
camera 164,401 330 40 18
wait 3
dragworld 157,g,398 163,g,404
wait 2
key v
wait 1
print
spawn archer 169,400 3 1
ticks 2
clickui darkness
wait 1
clickworld 169,g,401
ticks 10
print
camera 166,401 330 38 16
wait 3
shot $OUT/ui-darkness-pall.png
ticks 60
print
shot $OUT/ui-darkness-blinded.png
"
LOG="$OUT/ui-darkness.log"
xvfb-run -a -s "-screen 0 1600x900x24" \
  godot --path game --rendering-driver opengl3 -- --test-mode --factions=kage,settlers --input="$STEPS" 2>&1 \
  | grep -E "^(UI|Saved|Screenshot|Input script)" | tee "$LOG"

! grep -q '^Input script' "$LOG" || fail "a scripted step failed: $(grep '^Input script' "$LOG")"
mapfile -t UI < <(grep '^UI ' "$LOG")
[ "${#UI[@]}" -eq 3 ] || fail "expected 3 UI lines, got ${#UI[@]}"
[ "$(field "${UI[0]}" dark_casters)" -ge 1 ] || fail "no shadow caster selected: ${UI[0]}"
[ "$(field "${UI[0]}" stance)" = Hold ] || fail "the caster is not holding its ground: ${UI[0]}"
[ "$(field "${UI[0]}" palls_cast)" -eq 0 ] || fail "a pall before the button: ${UI[0]}"
[ "$(field "${UI[1]}" palls_cast)" -ge 1 ] || fail "the Blinding dark button cast nothing: ${UI[1]}"
[ "$(field "${UI[1]}" palls)" -ge 1 ] || fail "no pall hanging: ${UI[1]}"
[ "$(field "${UI[1]}" blinded)" -ge 3 ] || fail "the archers are not blinded: ${UI[1]}"
[ "$(field "${UI[2]}" blinded)" -ge 3 ] || fail "the archers saw their way out of the dark: ${UI[2]}"
[ "$(field "${UI[2]}" groping_now)" -ge 3 ] || fail "the blinded were not drawn groping about: ${UI[2]}"
[ "$(grep -c '^Saved screenshot' "$LOG")" -eq 2 ] || fail "missing screenshots"
echo "UI darkness screenshot test OK: $OUT"
