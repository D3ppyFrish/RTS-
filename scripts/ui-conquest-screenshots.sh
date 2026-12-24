#!/usr/bin/env bash
# Scripted-input screenshot test for the conquest (World/ConquestRun.cs, World/ConquestSystem.cs, data/conquest.json,
# data/boons.json; game: ConquestPanel.cs, ConquestBook.cs). From the start screen the Conquest button opens the map,
# asking how hard and for a faction over the chronicle of past conquests (a scripted run starts with none). Marching with
# the Settlers at the Squire's difficulty (5 banners) deals the realm (holders and twists) and opens the Border Marches;
# Attack starts its battle. Two soldiers earn valour, the rival gives up, and the battle is won: the start screen opens
# the conquest map again, the region taken and three rewards offered. Picking one opens the regions bordering it, and the
# next battle, for a region with this run's twist on it, starts with the honour guard and the reward given beside the
# town hall.
# Saves PNGs to OUT_DIR and fails if the UI state is not as expected.
# Usage: scripts/ui-conquest-screenshots.sh [OUT_DIR]
set -euo pipefail
OUT="$(realpath -m "${1:-screenshots/conquest}")"
mkdir -p "$OUT"
cd "$(dirname "$0")/.."
dotnet build game/Game.csproj -v q -nologo >/dev/null
[ -d game/.godot ] || godot --headless --path game --import >/dev/null 2>&1 || true

fail() { echo "UI conquest test failed: $1" >&2; exit 1; }
field() { [[ "$1" =~ (^| )$2=([^ ]+) ]] && echo "${BASH_REMATCH[2]}"; }

STEPS="
wait 10
clickui start_conquest
wait 5
clickui conquest_difficulty_squire
wait 5
print
shot $OUT/ui-conquest-pick.png
clickui conquest_faction_settlers
wait 5
print
shot $OUT/ui-conquest-map.png
clickui conquest_attack
waitmatch
wait 10
ticks 40
print
valor 400,150
ticks 10
surrender rivals
ticks 40
wait 10
print
shot $OUT/ui-conquest-taken.png
clickui end_new
wait 20
print
shot $OUT/ui-conquest-reward.png
clickui conquest_boon_1
wait 5
clickui conquest_region_ironcrag
wait 5
print
shot $OUT/ui-conquest-guard.png
clickui conquest_attack
waitmatch
wait 10
ticks 20
print
lookconquest
wait 5
shot $OUT/ui-conquest-next.png
"
LOG="$OUT/ui-conquest.log"
xvfb-run -a -s "-screen 0 1600x900x24" \
  godot --path game --rendering-driver opengl3 -- --menu --autosave=off --input="$STEPS" 2>&1 \
  | grep -E "^(UI|Saved|Screenshot|Input script|Match over)" | tee "$LOG"
! grep -q '^Input script' "$LOG" || fail "a scripted step found nothing to click or timed out"
mapfile -t UI < <(grep '^UI ' "$LOG")
[ "${#UI[@]}" -eq 7 ] || fail "expected 7 UI lines, got ${#UI[@]}"
[ "$(field "${UI[0]}" conquest_open)" -eq 1 ] && [ "$(field "${UI[0]}" conquest)" = none ] || fail "the Conquest button did not open the faction pick: ${UI[0]}"
[ "$(field "${UI[0]}" conquest_difficulty)" = squire ] && [ "$(field "${UI[0]}" conquest_chronicle)" -eq 0 ] || fail "the Squire's difficulty was not picked: ${UI[0]}"
[ "$(field "${UI[1]}" conquest)" = marching ] && [ "$(field "${UI[1]}" conquest_faction)" = settlers ] || fail "marching with the Settlers did not begin a conquest: ${UI[1]}"
[ "$(field "${UI[1]}" conquest_difficulty)" = squire ] && [ "$(field "${UI[1]}" conquest_banners)" -eq 5 ] && [ "$(field "${UI[1]}" conquest_dealt)" -eq 1 ] || fail "the conquest should be a Squire's, 5 banners, the realm dealt: ${UI[1]}"
[[ "$(field "${UI[1]}" conquest_picked_rivals)" != *settlers* ]] || fail "the Settlers should not hold a region against themselves: ${UI[1]}"
[ "$(field "${UI[1]}" conquest_attackable)" = border_marches ] || fail "only the start region should be open: ${UI[1]}"
[ "$(field "${UI[2]}" screen)" = match ] && [ "$(field "${UI[2]}" conquest_battle)" = border_marches ] || fail "Attack did not start the Border Marches: ${UI[2]}"
grep -q '^Match over.*conquest border_marches won' "$LOG" || fail "the battle was not won"
[ "$(field "${UI[4]}" conquest_open)" -eq 1 ] && [ "$(field "${UI[4]}" conquest_taken)" -eq 1 ] || fail "the map did not open again with the region taken: ${UI[4]}"
[ "$(field "${UI[4]}" conquest_offer)" != none ] && [ "$(field "${UI[4]}" conquest_guard)" -ge 2 ] || fail "no reward offered or no honour guard: ${UI[4]}"
[ "$(field "${UI[5]}" conquest_offer)" = none ] && [ "$(field "${UI[5]}" conquest_boons)" != none ] || fail "picking a reward did not take: ${UI[5]}"
[ "$(field "${UI[5]}" conquest_attackable)" = "mistfen,ironcrag" ] || fail "taking the marches should open Mistfen and Ironcrag: ${UI[5]}"
[ "$(field "${UI[5]}" conquest_picked)" = ironcrag ] && [ "$(field "${UI[5]}" conquest_picked_twist)" != none ] || fail "Ironcrag should have this run's twist: ${UI[5]}"
[ "$(field "${UI[6]}" conquest_battle)" != none ] && [ "$(field "${UI[6]}" conquest_given)" -ge 2 ] || fail "the next battle did not start with the guard and reward: ${UI[6]}"
[ "$(grep -c '^Saved screenshot' "$LOG")" -eq 6 ] || fail "missing screenshots"
echo "UI conquest screenshot test OK: $OUT"
