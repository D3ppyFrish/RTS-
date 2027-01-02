#!/usr/bin/env bash
# Scripted-input screenshot test for the haunted ruins (World/RuinSystem.Haunts.cs): a band of ten knights south of the
# second haunted ruin, its three wardfires cold and a pale shade floating over it. Selected, a right click on the ruin wakes its
# dead and sends the nearest knight to each dark wardfire while the rest march in to fight (the ruin button, "Light the
# wardfires", does the same). Once all three burn and the last shade is cut down in their glow, the button searches the ruin and its
# find comes up as an alert. Saves PNGs to OUT_DIR and fails if the UI state is not as expected.
# Usage: scripts/ui-haunt-screenshots.sh [OUT_DIR]
set -euo pipefail
OUT="$(realpath -m "${1:-screenshots/haunts}")"
mkdir -p "$OUT"
cd "$(dirname "$0")/.."
dotnet build game/Game.csproj -v q -nologo >/dev/null
[ -d game/.godot ] || godot --headless --path game --import >/dev/null 2>&1 || true

# Seed 1234: the second haunted ruin has its middle at 274,107, clear of the wild's roaming packs.
SEL="clickunit 1
wait 1"
for n in 2 3 4 5 6 7 8 9 10; do SEL="$SEL
clickunit $n shift
wait 1"; done
STEPS="
wait 20
hour 19
spawnhaunt 1 knight 10 20
ticks 4
camera haunt1 30 40 22
wait 8
$SEL
wait 2
print
shot $OUT/ui-haunt-cold.png
clickworld 274,g,107 right
ticks 302
wait 2
print
ticks 500
camera haunt1 30 38 18
wait 6
print
shot $OUT/ui-haunt-wardfires.png
ticks 1200
clickui ruin_search
untilsearched 3000
wait 5
camera haunt1 30 40 22
wait 5
print
shot $OUT/ui-haunt-laid.png
"
LOG="$OUT/ui-haunts.log"
xvfb-run -a -s "-screen 0 1600x900x24" \
  godot --path game --rendering-driver opengl3 -- --input="$STEPS" 2>&1 | grep -E "^(UI|Saved|Screenshot|Input script)" | tee "$LOG"

fail() { echo "UI haunts test failed: $1" >&2; exit 1; }
field() { [[ "$1" =~ (^| )$2=([^ ]+) ]] && echo "${BASH_REMATCH[2]}"; }
mapfile -t UI < <(grep '^UI ' "$LOG")
[ "${#UI[@]}" -eq 4 ] || fail "expected 4 UI lines, got ${#UI[@]}"
[ "$(field "${UI[0]}" haunts)" -eq 2 ] && [ "$(field "${UI[0]}" haunts_woken)" -eq 0 ] || fail "the dead should still sleep: ${UI[0]}"
[ "$(field "${UI[0]}" own)" -ge 10 ] || fail "the knights should be selected: ${UI[0]}"
[ "$(field "${UI[1]}" haunts_woken)" -eq 1 ] && [ "$(field "${UI[1]}" shades)" -ge 1 ] || fail "the knights should have woken the dead: ${UI[1]}"
[[ "$(field "${UI[1]}" alert_kinds)" =~ HauntWoken|WardfireLit ]] || fail "the dead rising (or the fires lit) should come up as an alert: ${UI[1]}"
[ "$(field "${UI[2]}" wardfires_lit)" -ge 1 ] || fail "the knights sent to the wardfires should have lit them: ${UI[2]}"
[ "$(field "${UI[2]}" camp_fires)" -gt "$(field "${UI[0]}" camp_fires)" ] || fail "no flames stand in the lit wardfires: ${UI[2]}"
[ "$(field "${UI[3]}" haunts_laid)" -eq 1 ] && [ "$(field "${UI[3]}" haunts_searched)" -eq 1 ] || fail "the ruin should be laid to rest and searched: ${UI[3]}"
[[ "$(field "${UI[3]}" alert_kinds)" == *RuinSearched* ]] || fail "the find should come up as an alert: ${UI[3]}"
[ "$(grep -c '^Saved screenshot' "$LOG")" -eq 3 ] || fail "missing screenshots"
echo "UI haunts screenshot test OK: $OUT"
