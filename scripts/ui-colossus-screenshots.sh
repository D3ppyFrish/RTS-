#!/usr/bin/env bash
# Scripted-input screenshot test for the colossi (CombatSystem.Colossi.cs; "Colossi" in docs/rules.md). Seed 1234 in
# test mode, on the open grass by the west start: the Settlers' iron colossus, the Orcs' war mammoth and the Gravebound's
# bone colossus put down side by side. Shot as they come (the dust thrown out by their first steps: colossi_arrived >=
# 3), close up standing in a line, as enemy spearmen close on the iron colossus (a move winding up: boss_windups >= 1), as the bone
# colossus goes over (toppling >= 1) and once it has landed (colossi_fallen >= 1, its bones up as skeletons), then as
# the war mammoth lands and its crew leap clear; then the Elves' elder treant, the Dwarves' rune golem and the Deepfolk's
# brood mother side by side once she has hatched her first skitterlings (colossi_hatched >= 2), and close on her;
# last the Reptilians' swamp leviathan, Clan Kage's shadow oni and the Fey's Erlking (colossi_arrived >= 9).
# Saves PNGs to OUT_DIR and fails if the UI state is not as expected.
# Usage: scripts/ui-colossus-screenshots.sh [OUT_DIR]
set -euo pipefail
OUT="$(realpath -m "${1:-screenshots/ui}")"
mkdir -p "$OUT"
cd "$(dirname "$0")/.."
dotnet build game/Game.csproj -v q -nologo >/dev/null
[ -d game/.godot ] || godot --headless --path game --import >/dev/null 2>&1 || true

fail() { echo "UI colossus test failed: $1" >&2; exit 1; }
field() { [[ "$1" =~ (^| )$2=([^ ]+) ]] && echo "${BASH_REMATCH[2]}"; }

STEPS="
wait 20
camera 166,404 30 50 30
wait 5
spawn iron_colossus 160,404 1 0
spawn war_mammoth 166,404 1 0
spawn bone_colossus 172,404 1 0
key escape
camera 166,404 20 26 30
untilcolossus arrived 60
ticks 4
print
shot $OUT/ui-colossus-arrive.png
camera 166,404 15 18 20
ticks 40
shot $OUT/ui-colossus-lineup.png
spawn spearman 160,398 6 1
camera 162,401 30 22 22
untilboss windup 900
ticks 8
print
shot $OUT/ui-colossus-fight.png
camera 162,401 60 24 20
killcolossus
untilcolossus toppling 30
ticks 25
print
shot $OUT/ui-colossus-topple.png
untilcolossus landed 120
ticks 6
print
shot $OUT/ui-colossus-landed.png
camera 162,401 100 24 20
killcolossus
untilcolossus landed 200
ticks 8
print
shot $OUT/ui-colossus-mammoth-falls.png
spawn elder_treant 156,412 1 0
spawn rune_golem 166,412 1 0
spawn brood_mother 176,412 1 0
key escape
camera 166,412 22 20 26
untilcolossus arrived 60
ticks 30
shot $OUT/ui-colossus-lineup2.png
ticks 400
print
camera 166,412 30 22 28
shot $OUT/ui-colossus-grove.png
camera 176,412 30 30 24
shot $OUT/ui-colossus-brood.png
spawn swamp_leviathan 154,422 1 0
spawn shadow_oni 166,422 1 0
spawn erlking 177,422 1 0
key escape
camera 166,422 24 20 26
untilcolossus arrived 60
ticks 40
print
shot $OUT/ui-colossus-lineup3.png
camera 170,422 200 22 18
shot $OUT/ui-colossus-oni-erlking.png
"
LOG="$OUT/ui-colossus.log"
xvfb-run -a -s "-screen 0 1600x900x24" \
  godot --path game --rendering-driver opengl3 -- --test-mode ${RTS_ARGS:-} --input="$STEPS" 2>&1 \
  | grep -E "^(UI|Saved|Screenshot|Input script)" | tee "$LOG"
! grep -q '^Input script' "$LOG" || fail "a scripted step found nothing to click or waited in vain"
mapfile -t UI < <(grep '^UI ' "$LOG")
[ "${#UI[@]}" -eq 7 ] || fail "expected 7 UI lines, got ${#UI[@]}"
[ "$(field "${UI[0]}" colossi_arrived)" -ge 3 ] || fail "the three colossi did not come: ${UI[0]}"
[ "$(field "${UI[1]}" boss_windups)" -ge 1 ] || fail "no colossus is winding up a move"
[ "$(field "${UI[2]}" toppling)" -ge 1 ] || fail "the bone colossus is not toppling"
[ "$(field "${UI[3]}" colossi_fallen)" -ge 1 ] || fail "the bone colossus did not fall"
[ "$(field "${UI[4]}" colossi_fallen)" -ge 2 ] || fail "the war mammoth did not fall"
[ "$(field "${UI[5]}" colossi_arrived)" -ge 6 ] || fail "the elder treant, rune golem and brood mother did not come: ${UI[5]}"
[ "$(field "${UI[5]}" colossi_hatched)" -ge 2 ] || fail "the brood mother hatched nothing: ${UI[5]}"
[ "$(field "${UI[6]}" colossi_arrived)" -ge 9 ] || fail "the swamp leviathan, shadow oni and Erlking did not come: ${UI[6]}"
for f in arrive lineup fight topple landed mammoth-falls lineup2 grove brood lineup3 oni-erlking; do [ -f "$OUT/ui-colossus-$f.png" ] || fail "missing ui-colossus-$f.png"; done
echo "UI colossus screenshot test OK: $OUT"
