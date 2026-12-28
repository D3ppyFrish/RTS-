#!/usr/bin/env bash
# Scripted-input screenshot test for the gargoyles (MonsterSystem.Gargoyles.cs; looks: DetailedUnits.Perch.cs,
# CombatRenderer.Gargoyles.cs). Seed 1234 in test mode with day and night on: the test panel puts a gargoyle roost on the
# ground east of the west start at noon, its gargoyles crouched on their plinths as stone (gargoyles_stone >= 3). The clock
# is set to midnight: they crack awake out of their stone (stone chips, ember eyes), and one stoops on the west town,
# knocking someone flat (stoops >= 1).
# Saves PNGs to OUT_DIR and fails if the UI state is not as expected.
# Usage: scripts/ui-gargoyle-screenshots.sh [OUT_DIR]
set -euo pipefail
OUT="$(realpath -m "${1:-screenshots/ui}")"
mkdir -p "$OUT"
cd "$(dirname "$0")/.."
dotnet build game/Game.csproj -v q -nologo >/dev/null
[ -d game/.godot ] || godot --headless --path game --import >/dev/null 2>&1 || true

fail() { echo "UI gargoyle test failed: $1" >&2; exit 1; }
field() { [[ "$1" =~ (^| )$2=([^ ]+) ]] && echo "${BASH_REMATCH[2]}"; }
LOG="$OUT/ui-gargoyle.log"
xvfb-run -a -s "-screen 0 1600x900x24" \
  godot --path game --rendering-driver opengl3 -- --test-mode --daynight=on --input="
wait 20
clickui test_cat_lair
clickui test_place
select test_item Gargoyle
clickworld 175,g,404
key escape
clickui test_tab_world
clickui test_time_12
ticks 30
key f1
print
lookgargoyle 300 14 5
wait 5
shot $OUT/ui-gargoyle-stone.png
key f1
clickui test_time_0
key f1
untilawake 1500
ticks 4
lookgargoyle 300 16 6
wait 3
shot $OUT/ui-gargoyle-wake.png
untilstoop 1 2400
print
lookgargoyle stoop 120 30 9
wait 3
shot $OUT/ui-gargoyle-stoop.png
" 2>&1 | grep -E "^(UI|Saved|Screenshot|Input script)" > "$LOG"
grep -oE "^(Saved.*|Input script.*)|(gargoyles|gargoyles_stone|gargoyles_cracking|stoops|stranded)=[^ ]+" "$LOG" | tr "\n" " "; echo
! grep -q '^Input script' "$LOG" || fail "a scripted step found nothing to click"
mapfile -t UI < <(grep '^UI ' "$LOG")
[ "${#UI[@]}" -eq 2 ] || fail "expected 2 UI lines, got ${#UI[@]}"
[ "$(field "${UI[0]}" gargoyles_stone)" -ge 3 ] || fail "fewer than three gargoyles stand as stone at noon: ${UI[0]}"
[ "$(field "${UI[1]}" stoops)" -ge 1 ] || fail "no gargoyle stooped on anyone by night: ${UI[1]}"
[ "$(field "${UI[1]}" gargoyles_stone)" -lt "$(field "${UI[1]}" gargoyles)" ] || fail "every gargoyle is still stone at night: ${UI[1]}"
for f in stone wake stoop; do [ -f "$OUT/ui-gargoyle-$f.png" ] || fail "missing ui-gargoyle-$f.png"; done
echo "UI gargoyle screenshot test OK: $OUT"
