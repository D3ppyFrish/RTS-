#!/usr/bin/env bash
# Scripted-input screenshot test for the minimap. Seed 1234, west start, no fog: the map in the bottom right
# corner shows units and buildings and an outline of the ground the camera looks at; a left click on it moves
# the camera there, and F3 hides and shows it. Then a battle (--battle) with fog of war: with the army selected
# (F2), a right click on the map sends it there and a Ctrl+right click attack-moves it into the enemy, whose
# under attack alert flashes a ring on the map. Saves PNGs to OUT_DIR and fails if the UI state is not as expected.
# Usage: scripts/ui-minimap-screenshots.sh [OUT_DIR]
set -euo pipefail
OUT="$(realpath -m "${1:-screenshots/ui}")"
mkdir -p "$OUT"
cd "$(dirname "$0")/.."
dotnet build game/Game.csproj -v q -nologo >/dev/null
[ -d game/.godot ] || godot --headless --path game --import >/dev/null 2>&1 || true

fail() { echo "UI minimap test failed: $1" >&2; exit 1; }
field() { [[ "$1" =~ (^| )$2=([^ ]+) ]] && echo "${BASH_REMATCH[2]}"; }
near() { # near X,Z X0 Z0 R: true if column X,Z is within R of X0,Z0
  local x="${1%,*}" z="${1#*,}"
  [ $((x - $2)) -le "$4" ] && [ $(($2 - x)) -le "$4" ] && [ $((z - $3)) -le "$4" ] && [ $(($3 - z)) -le "$4" ]
}

STEPS="
wait 20
camera 131,389 45 55 40
wait 5
print
shot $OUT/ui-minimap.png
clickmap 560,300
wait 3
print
shot $OUT/ui-minimap-jumped.png
key f3
wait 2
print
key f3
wait 2
print
"
LOG="$OUT/ui-minimap.log"
xvfb-run -a -s "-screen 0 1600x900x24" \
  godot --path game --rendering-driver opengl3 -- --seed=1234 --focus=start0 --input="$STEPS" 2>&1 \
  | grep -E "^(UI|Saved|Screenshot|Input script)" | tee "$LOG"

! grep -q '^Input script' "$LOG" || fail "a scripted step found nothing to click"
mapfile -t UI < <(grep '^UI ' "$LOG")
[ "${#UI[@]}" -eq 4 ] || fail "expected 4 UI lines, got ${#UI[@]}"
[ "$(field "${UI[0]}" minimap)" = on ] || fail "the minimap does not show: ${UI[0]}"
[ "$(field "${UI[0]}" map_units)" -ge 20 ] && [ "$(field "${UI[0]}" map_buildings)" -ge 2 ] \
  || fail "the minimap does not show the units and buildings: ${UI[0]}"
view="$(field "${UI[0]}" map_view)"
IFS=, read -r vx0 vz0 vx1 vz1 <<< "$view"
[ "$vx0" -le 131 ] && [ "$vx1" -ge 131 ] && [ "$vz0" -le 389 ] && [ "$vz1" -ge 389 ] \
  || fail "the camera's outline on the minimap is not round what it looks at: ${UI[0]}"
near "$(field "${UI[1]}" map_focus)" 560 300 8 || fail "clicking the minimap did not move the camera there: ${UI[1]}"
near "$(field "${UI[1]}" camera)" 560 300 8 || fail "the camera is not where the minimap was clicked: ${UI[1]}"
[ "$(field "${UI[2]}" minimap)" = off ] || fail "F3 did not hide the minimap: ${UI[2]}"
[ "$(field "${UI[3]}" minimap)" = on ] || fail "F3 did not show the minimap again: ${UI[3]}"

# A battle at the map centre, with fog of war: your army to the west, the enemy's to the east.
STEPS="
wait 20
camera 376,360 0 55 30
wait 5
key f2
wait 2
print
clickmap 360,330 right
wait 2
print
ticks 60
print
clickmap 392,362 right ctrl
ticks 150
print
shot $OUT/ui-minimap-battle.png
"
LOG="$OUT/ui-minimap-battle.log"
xvfb-run -a -s "-screen 0 1600x900x24" \
  godot --path game --rendering-driver opengl3 -- --seed=1234 --focus=376,360 --battle=16 --fog --input="$STEPS" 2>&1 \
  | grep -E "^(UI|Saved|Screenshot|Input script)" | tee "$LOG"
! grep -q '^Input script' "$LOG" || fail "a scripted step found nothing to click in the battle"
mapfile -t UI < <(grep '^UI ' "$LOG")
[ "${#UI[@]}" -eq 4 ] || fail "expected 4 UI lines in the battle, got ${#UI[@]}"
army="$(field "${UI[0]}" army)"
[ "$army" -gt 0 ] && [ "$(field "${UI[0]}" selected)" -eq "$army" ] || fail "F2 did not select the army: ${UI[0]}"
order="$(field "${UI[1]}" map_order)"
[[ "$order" == move:* ]] && near "${order#move:}" 360 330 6 || fail "a right click on the minimap did not order a move there: ${UI[1]}"
order="$(field "${UI[3]}" map_order)"
[[ "$order" == attack:* ]] && near "${order#attack:}" 392 362 6 || fail "a Ctrl+right click on the minimap did not order an attack-move: ${UI[3]}"
[[ ",$(field "${UI[3]}" alert_kinds)," == *,UnitsAttacked,* ]] || fail "no under attack alert to flash on the map: ${UI[3]}"
[ "$(cat "$OUT"/ui-minimap.log "$OUT"/ui-minimap-battle.log | grep -c '^Saved screenshot')" -eq 3 ] || fail "missing screenshots"
echo "UI minimap screenshot test OK: $OUT"
