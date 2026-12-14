#!/usr/bin/env bash
# Scripted-input test for the Options panel (issue #398): sound volume, graphics and camera.
#  1. The start screen: the Options button opens the panel (screenshot), Esc shuts it.
#  2. A match: F11 opens the panel; the volume, render scale, shadows, frame cap and pan speed are changed through
#     it and read back from the "UI" print line (screenshot with shadows off and the world at 50%); Defaults puts
#     them back; Close shuts it; the Options button under the top bar opens it again and F11 shuts it.
#  3. Edge scrolling (--edge-scroll, as scripted runs leave it off): the mouse at the right edge moves the camera
#     right, and with the option off it stays put.
# Usage: scripts/ui-options-screenshots.sh [OUT_DIR]
set -euo pipefail
OUT="$(realpath -m "${1:-screenshots/ui}")"
mkdir -p "$OUT"
cd "$(dirname "$0")/.."
dotnet build game/Game.csproj -v q -nologo >/dev/null
[ -d game/.godot ] || godot --headless --path game --import >/dev/null 2>&1 || true

fail() { echo "UI options test failed: $1" >&2; exit 1; }
field() { [[ "$1" =~ (^| )$2=([^ ]+) ]] && echo "${BASH_REMATCH[2]}"; }
run() { # LOG ARGS... : runs the game, keeping the UI lines
  local log="$1"; shift
  xvfb-run -a -s "-screen 0 1600x900x24" \
    godot --path game --rendering-driver opengl3 -- "$@" 2>&1 | grep -E "^(UI|Screenshot)|Input script" | tee "$log"
}

# 1. The start screen.
STEPS="
wait 20
print
clickui start_options
mouse 1300,850
wait 5
print
shot $OUT/ui-options-start.png
key esc
wait 3
print
"
LOG="$OUT/ui-options-start.log"
run "$LOG" --menu --seed=1234 --input="$STEPS"
mapfile -t UI < <(grep '^UI ' "$LOG")
[ "${#UI[@]}" -eq 3 ] || fail "expected 3 UI lines on the start screen, got ${#UI[@]}"
[ "$(field "${UI[0]}" options)" = 0 ] || fail "the panel shows before it is opened: ${UI[0]}"
[ "$(field "${UI[1]}" options)" = 1 ] || fail "the Options button did not open the panel: ${UI[1]}"
[ "$(field "${UI[2]}" options)" = 0 ] || fail "Esc did not shut the panel: ${UI[2]}"

# 2. In a match: F11, then every kind of control.
STEPS="
wait 20
camera 131,389 45 55 40
wait 5
print
key f11
wait 3
spin options_volume 40
select options_scale 50%
select options_shadows Off
select options_fps 2
spin options_pan 200
clickui options_edge
mouse 1300,850
wait 5
print
shot $OUT/ui-options-match.png
clickui options_reset
wait 3
print
clickui options_close
wait 3
print
clickui options_button
wait 3
print
key f11
wait 3
print
"
LOG="$OUT/ui-options-match.log"
run "$LOG" --seed=1234 --input="$STEPS"
mapfile -t UI < <(grep '^UI ' "$LOG")
[ "${#UI[@]}" -eq 6 ] || fail "expected 6 UI lines in the match, got ${#UI[@]}"
[ "$(field "${UI[0]}" options)" = 0 ] && [ "$(field "${UI[0]}" render_scale)" = 100 ] && [ "$(field "${UI[0]}" shadows)" = high ] \
  || fail "not the defaults at the start: ${UI[0]}"
[ "$(field "${UI[1]}" options)" = 1 ] || fail "F11 did not open the panel: ${UI[1]}"
[ "$(field "${UI[1]}" volume)" = 40 ] || fail "the volume slider did nothing: ${UI[1]}"
[ "$(field "${UI[1]}" render_scale)" = 50 ] || fail "the render scale did not change: ${UI[1]}"
[ "$(field "${UI[1]}" shadows)" = off ] || fail "shadows were not turned off: ${UI[1]}"
[ "$(field "${UI[1]}" max_fps)" = 60 ] || fail "the frame cap did not change: ${UI[1]}"
[ "$(field "${UI[1]}" pan_speed)" = 200 ] || fail "the pan speed did not change: ${UI[1]}"
[ "$(field "${UI[1]}" edge_scroll)" = 0 ] || fail "edge scrolling was not turned off: ${UI[1]}"
for f in "volume 100" "render_scale 100" "shadows high" "max_fps 0" "pan_speed 100" "edge_scroll 1"; do
  set -- $f
  [ "$(field "${UI[2]}" "$1")" = "$2" ] || fail "Defaults did not put $1 back to $2: ${UI[2]}"
done
[ "$(field "${UI[3]}" options)" = 0 ] || fail "Close did not shut the panel: ${UI[3]}"
[ "$(field "${UI[4]}" options)" = 1 ] || fail "the Options button did not open the panel: ${UI[4]}"
[ "$(field "${UI[5]}" options)" = 0 ] || fail "F11 did not shut the panel: ${UI[5]}"

# 3. Edge scrolling: the mouse at the right edge for a second, then the same with it off.
cam_x() { local c; c="$(field "$1" camera)"; echo "${c%%,*}"; }
STEPS="
wait 20
camera 131,389 0 55 40
mouse 800,450
wait 5
print
mouse 1599,450
wait 60
print
mouse 800,450
wait 5
key f11
wait 3
clickui options_edge
clickui options_close
wait 3
print
mouse 1599,450
wait 60
print
"
LOG="$OUT/ui-options-edge.log"
run "$LOG" --seed=1234 --edge-scroll --input="$STEPS"
mapfile -t UI < <(grep '^UI ' "$LOG")
[ "${#UI[@]}" -eq 4 ] || fail "expected 4 UI lines for edge scrolling, got ${#UI[@]}"
x0="$(cam_x "${UI[0]}")"; x1="$(cam_x "${UI[1]}")"; x2="$(cam_x "${UI[2]}")"; x3="$(cam_x "${UI[3]}")"
[ -n "$x0" ] && [ -n "$x1" ] || fail "no camera position in the print line: ${UI[0]}"
[ "$x1" -ge $((x0 + 5)) ] || fail "the mouse at the right edge did not move the camera right: $x0 -> $x1"
[ "$(field "${UI[2]}" edge_scroll)" = 0 ] || fail "edge scrolling was not turned off: ${UI[2]}"
[ "$x3" -eq "$x2" ] || fail "the camera moved at the edge with edge scrolling off: $x2 -> $x3"
echo "UI options test OK: $OUT"
