#!/usr/bin/env bash
# Scripted-input screenshot test for the action camera (core: src/Sim/ActionDirector.cs, game: ActionCamera.cs). Seed 1234
# in test mode, a battle setup (--battle=10) at 260,416: your soldiers formed into an army and sent in, the camera taken
# far away, then Shift+C hands the camera to the game. It must glide to the fight and frame it with its caption, and
# give the camera back at once when the camera is moved (here the scripted camera jump, as the minimap or an alert does)
# and, turned on again, when an order is given. (That watching changes nothing in the match is the core's test,
# ActionDirectorTests.WatchingChangesNothing.) Saves PNGs to OUT_DIR and fails if the UI state is not as expected.
# Usage: scripts/ui-action-camera-screenshots.sh [OUT_DIR]
set -euo pipefail
OUT="$(realpath -m "${1:-screenshots/action-camera}")"
mkdir -p "$OUT"
cd "$(dirname "$0")/.."
dotnet build game/Game.csproj -v q -nologo >/dev/null
[ -d game/.godot ] || godot --headless --path game --import >/dev/null 2>&1 || true

fail() { echo "UI action camera test failed: $1" >&2; exit 1; }
field() { [[ "$1" =~ (^| )$2=([^ ]+) ]] && echo "${BASH_REMATCH[2]}"; }

steps() {
  local on="$1" dir="$2"
  cat <<STEPS
wait 20
camera 252,410 0 55 34
wait 5
dragworld 246,g,402 258,g,430
wait 2
key f8
ticks 2
clickui army_charge
ticks 2
camera 120,300 45 50 60
wait 5
print
$on
ticks 20
wait 30
print
shot $dir/ui-action-camera-battle.png
wait 25
print
shot $dir/ui-action-camera-later.png
camera 120,300 45 50 60
wait 5
print
$on
wait 10
key f8
wait 5
print
STEPS
}

run() {
  xvfb-run -a -s "-screen 0 1600x900x24" \
    godot --path game --rendering-driver opengl3 -- --test-mode --seed=1234 --focus=260,416 --battle=10 --input="$1" 2>&1 \
    | grep -E "^(UI|Saved|Screenshot|Input script|Action camera)"
}

LOG="$OUT/ui-action-camera.log"
run "$(steps 'key shift+c' "$OUT")" > "$LOG"
! grep -q '^Input script' "$LOG" || fail "a scripted step found nothing to click"
mapfile -t UI < <(grep '^UI ' "$LOG")
[ "${#UI[@]}" -eq 5 ] || fail "expected 5 UI lines, got ${#UI[@]}"
[ "$(field "${UI[0]}" action_camera)" = off ] || fail "the action camera was on before it was asked for: ${UI[0]}"
[ "$(field "${UI[1]}" action_camera)" = on ] || fail "Shift+C did not turn the action camera on: ${UI[1]}"
[ "$(field "${UI[1]}" action_shot)" != none ] && [ "$(field "${UI[1]}" action_cuts)" -ge 1 ] || fail "the action camera found no fight to watch: ${UI[1]}"
[ "$(field "${UI[2]}" action_camera)" = on ] || fail "the action camera let go by itself: ${UI[2]}"
[ "$(field "${UI[3]}" action_camera)" = off ] || fail "moving the camera did not take it back: ${UI[3]}"
[ "$(field "${UI[4]}" action_camera)" = off ] || fail "giving an order did not take the camera back: ${UI[4]}"
grep -q '^Action camera off: an order was given' "$LOG" || fail "the order was not what turned it off"
[ "$(grep -c '^Saved screenshot' "$LOG")" -eq 2 ] || fail "missing screenshots"

echo "UI action camera screenshot test OK: $OUT"
