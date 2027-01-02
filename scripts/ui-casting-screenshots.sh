#!/usr/bin/env bash
# Scripted-input screenshot test for casting the mana spells cast at a stroke (CastWatch.cs, CombatRenderer.Casts.cs):
# in test mode, a Fey enchanter throws an enchanted sleep on Settler spearmen and weaves a glamour; a Clan Kage shadow
# caster curses a rival barracks, holds its ground and throws a pall of darkness on archers and steps through the shadows; a Dwarf
# runesmith carves a rune of warding. A picture is taken of each just after it is cast, and the test fails if any
# cast is not found or not drawn. The Fey's own units are invulnerable: a bolt the enchanter loosed before the sleep
# can land on a sleeper and wake it, and the spearmen woken must not kill it before it weaves the glamour.
# Saves PNGs to OUT_DIR.
# Usage: scripts/ui-casting-screenshots.sh [OUT_DIR]
set -euo pipefail
OUT="$(realpath -m "${1:-screenshots/casting}")"
mkdir -p "$OUT"
cd "$(dirname "$0")/.."
dotnet build game/Game.csproj -v q -nologo >/dev/null
[ -d game/.godot ] || godot --headless --path game --import >/dev/null 2>&1 || true

fail() { echo "UI casting test failed: $1" >&2; exit 1; }
field() { [[ "$1" =~ (^| )$2=([^ ]+) ]] && echo "${BASH_REMATCH[2]}"; }

run() { # NAME FACTIONS EXTRA STEPS: prints the UI lines
  local log="$OUT/ui-casting-$1.log"
  xvfb-run -a -s "-screen 0 1600x900x24" \
    godot --path game --rendering-driver opengl3 -- --test-mode --factions="$2" $3 --input="$4" 2>&1 \
    | grep -E "^(UI|Saved|Screenshot|Input script)" > "$log" || true
  ! grep -q '^Input script' "$log" || fail "a scripted step failed: $(grep '^Input script' "$log")"
}

# Open grass south-east of the west town hall (152..176 x 393..412). Each caster is picked from far out, then the
# camera comes close for the cast.
SELECT="camera 164,401 330 40 18
wait 2
dragworld 157,g,398 163,g,404
wait 2"

run fey fey,settlers "" "
wait 20
clickui test_tab_world
clickui test_techs_0
clickui test_tab_cheats
clickui test_cheat_invulnerable_0
goods 500
spawn enchanter 160,401 1
ticks 20
$SELECT
spawn spearman 169,400 3 1
ticks 2
camera 165,401 330 36 13
clickui slumber
wait 1
clickworld 169,g,401
wait 2
shot $OUT/ui-casting-sleep.png
print
ticks 30
$SELECT
camera 161,401 330 36 12
clickui glamour
wait 2
shot $OUT/ui-casting-glamour.png
print
"
mapfile -t UI < <(grep '^UI ' "$OUT/ui-casting-fey.log")
[ "${#UI[@]}" -eq 2 ] || fail "expected 2 UI lines for the Fey, got ${#UI[@]}"
[ "$(field "${UI[0]}" sleeps)" -ge 1 ] || fail "no sleep was cast: ${UI[0]}"
[ "$(field "${UI[0]}" mana_casts)" -ge 1 ] || fail "the sleep's caster was not found: ${UI[0]}"
[ "$(field "${UI[0]}" casts_drawn)" -ge 1 ] || fail "the sleep was not drawn: ${UI[0]}"
[ "$(field "${UI[1]}" illusions_woven)" -ge 1 ] || fail "no glamour was woven: ${UI[1]}"
[ "$(field "${UI[1]}" mana_casts)" -ge 2 ] || fail "the glamour's caster was not found: ${UI[1]}"

run kage kage,settlers "--time-of-day=19.5" "
wait 20
clickui test_tab_world
clickui test_techs_0
goods 500
spawn shadow_caster 160,401 1
building barracks 166,393 1
ticks 20
$SELECT
key v
wait 1
camera 164,398 330 38 14
clickui curse
wait 1
clickworld 168,g,395
wait 3
shot $OUT/ui-casting-curse.png
print
camera 165,401 330 36 13
spawn archer 171,402 3 1
clickui darkness
wait 1
clickworld 171,g,402
wait 2
shot $OUT/ui-casting-darkness.png
print
camera 163,402 330 38 14
clickui shadow_step
wait 1
clickworld 165,g,405
wait 2
shot $OUT/ui-casting-step.png
print
"
mapfile -t UI < <(grep '^UI ' "$OUT/ui-casting-kage.log")
[ "${#UI[@]}" -eq 3 ] || fail "expected 3 UI lines for Clan Kage, got ${#UI[@]}"
[ "$(field "${UI[0]}" curses)" -ge 1 ] || fail "no curse was cast: ${UI[0]}"
[ "$(field "${UI[0]}" mana_casts)" -ge 1 ] || fail "the curse's caster was not found: ${UI[0]}"
[ "$(field "${UI[1]}" palls_cast)" -ge 1 ] || fail "no darkness was cast: ${UI[1]}"
[ "$(field "${UI[1]}" mana_casts)" -ge 2 ] || fail "the darkness's caster was not found: ${UI[1]}"
[ "$(field "${UI[2]}" shadow_steps)" -ge 1 ] || fail "no shadow step was made: ${UI[2]}"
[ "$(field "${UI[2]}" mana_casts)" -ge 3 ] || fail "the shadow step's caster was not found: ${UI[2]}"
[ "$(field "${UI[2]}" casts_drawn)" -ge 3 ] || fail "the casts were not drawn: ${UI[2]}"

run dwarf dwarves,settlers "" "
wait 20
clickui test_tab_world
clickui test_techs_0
goods 500
spawn runesmith 160,401 1
ticks 20
$SELECT
camera 164,401 330 36 13
clickui ward
wait 1
clickworld 165,g,401
wait 3
shot $OUT/ui-casting-ward.png
print
"
mapfile -t UI < <(grep '^UI ' "$OUT/ui-casting-dwarf.log")
[ "${#UI[@]}" -eq 1 ] || fail "expected 1 UI line for the Dwarves, got ${#UI[@]}"
[ "$(field "${UI[0]}" runes_carved)" -ge 1 ] || fail "no rune was carved: ${UI[0]}"
[ "$(field "${UI[0]}" mana_casts)" -ge 1 ] || fail "the rune's carver was not found: ${UI[0]}"
[ "$(field "${UI[0]}" casts_drawn)" -ge 1 ] || fail "the rune was not drawn: ${UI[0]}"

echo "UI casting screenshot test OK: $OUT"
