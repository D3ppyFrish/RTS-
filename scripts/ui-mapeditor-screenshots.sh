#!/usr/bin/env bash
# Scripted-input screenshot test for the map editor (issue #389). From the start screen's Map editor button: a new
# flat map 256 across, a hill raised in the middle (the mouse held down) and smoothed, a swamp painted, a lake dug and flooded, a
# wood planted and two starts set; Undo takes the last stroke back and it is done again; the map is saved, picked on
# the start screen and a match is played on it. Saves PNGs to OUT_DIR and fails if the UI state is not as expected.
# Usage: scripts/ui-mapeditor-screenshots.sh [OUT_DIR]
set -euo pipefail
OUT="$(realpath -m "${1:-screenshots/mapeditor}")"
mkdir -p "$OUT"
rm -rf "$OUT/maps"
cd "$(dirname "$0")/.."
dotnet build game/Game.csproj -v q -nologo >/dev/null
[ -d game/.godot ] || godot --headless --path game --import >/dev/null 2>&1 || true

fail() { echo "UI map editor test failed: $1" >&2; exit 1; }
field() { [[ "$1" =~ (^| )$2=([^ ]+) ]] && echo "${BASH_REMATCH[2]}"; }

STEPS="
wait 10
clickui start_editor
wait 30
print
select editor_size 0
clickui editor_new_flat
wait 30
spin editor_brush 10
spin editor_strength 3
clickui editor_tool_raise
down 800,420
wait 3
up 800,420
wait 5
clickui editor_tool_smooth
click 800,420
select editor_biome 3
spin editor_brush 8
click 1050,560
clickui editor_tool_lower
spin editor_brush 7
spin editor_strength 6
click 600,600
clickui editor_tool_flood
click 600,600
clickui editor_tool_plant
spin editor_brush 14
spin editor_strength 12
click 1000,330
spin editor_brush 6
clickui editor_tool_raise
click 1250,700
print
clickui editor_undo
wait 5
print
clickui editor_start_1
click 480,430
clickui editor_start_2
click 1180,450
wait 10
print
clickui editor_save
wait 5
print
wait 20
shot $OUT/ui-mapeditor.png
clickui editor_back
wait 10
print
clickui start_button
waitmatch
wait 30
print
shot $OUT/ui-mapeditor-match.png
"
LOG="$OUT/ui-mapeditor.log"
xvfb-run -a -s "-screen 0 1600x900x24" \
  godot --path game --rendering-driver opengl3 -- --menu --seed=1234 --world=256x128x256 --maps="$OUT/maps" --fog=off \
  --input="$STEPS" 2>&1 \
  | grep -E "^(UI|Saved|Screenshot|Input script|Playing on)" | tee "$LOG"

! grep -q '^Input script' "$LOG" || fail "a scripted step failed: $(grep '^Input script' "$LOG")"
mapfile -t UI < <(grep '^UI ' "$LOG")
[ "${#UI[@]}" -eq 7 ] || fail "expected 7 UI lines, got ${#UI[@]}"
[ "$(field "${UI[0]}" screen)" = editor ] || fail "the map editor did not open: ${UI[0]}"
[ "$(field "${UI[1]}" size)" = 256x256 ] || fail "the new flat map is not 256 across: ${UI[1]}"
undo1="$(field "${UI[1]}" undo)"; undo2="$(field "${UI[2]}" undo)"
[ "$undo1" -ge 6 ] || fail "expected at least 6 strokes to undo: ${UI[1]}"
[ "$undo2" -eq $((undo1 - 1)) ] || fail "Undo did not take a stroke back: ${UI[1]} / ${UI[2]}"
[ "$(field "${UI[3]}" starts)" = 2 ] || fail "the two starts were not set: ${UI[3]}"
[ "$(field "${UI[4]}" problems)" = 0 ] || fail "the map is not playable: ${UI[4]}"
[ -f "$OUT/maps/new_map.rtsmap" ] || fail "the map was not saved"
[ "$(field "${UI[5]}" map)" = new_map ] || fail "the saved map is not picked on the start screen: ${UI[5]}"
[ "$(field "${UI[6]}" screen)" = match ] || fail "the match did not start: ${UI[6]}"
[ "$(field "${UI[6]}" world)" = 256x128x256 ] || fail "the match is not on the handmade map: ${UI[6]}"
grep -q "^Playing on the handmade map new_map" "$LOG" || fail "the match was not played on new_map"
echo "UI map editor test OK: a map shaped, saved and played on"
