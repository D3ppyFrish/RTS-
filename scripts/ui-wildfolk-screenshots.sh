#!/usr/bin/env bash
# Scripted-input screenshot test for the last figures to come out of the block look: the warlord and his four
# marauders, the necromancer and his risen dead, the skinchanger, the vaults' sentinel and the delver, remade from
# rigged units by scripts/restyle/wildfolk.py and rigged by scripts/rig-lowpoly.py; and for the walking dead's own way
# of going (Detail/DetailedUnits.Dead.cs).
# First the ten are put through everything in turn in a row (--lab=reel): standing, walking, blows, a flinch and their
# death. All ten must be on the bones of their rig files. Then a real fight in test mode (seed 1234): risen dead, a
# barrow wight and a haunted ruin's shade set down by militia on the open grass south-east of the west start. The dead
# come on shambling (shambling, and the steps they take on their good leg: lurches) and the shade drifts (drifting).
# Saves PNGs to OUT_DIR and fails if the UI state is not as expected.
# Usage: scripts/ui-wildfolk-screenshots.sh [OUT_DIR]
set -euo pipefail
OUT="$(realpath -m "${1:-screenshots/wildfolk}")"
mkdir -p "$OUT"
cd "$(dirname "$0")/.."
dotnet build game/Game.csproj -v q -nologo >/dev/null
[ -d game/.godot ] || godot --headless --path game --import >/dev/null 2>&1 || true

fail() { echo "UI wildfolk test failed: $1" >&2; exit 1; }
field() { [[ "$1" =~ (^| )$2=([^ ]+) ]] && echo "${BASH_REMATCH[2]}"; }

# A round of the reel is 12 seconds: the blows fall from the fifth second to the eighth, the death from the ninth.
MODELS=warlord,marauder,marauder_shield,marauder_pike,marauder_bow,necromancer,risen_dead,skinchanger,vault_sentinel,delver
STEPS="
wait 20
lab 20 10 6 2 0.9
ticks 110
shot $OUT/ui-wildfolk-1.png
lab 20 10 6 7 0.9
ticks 10
shot $OUT/ui-wildfolk-2.png
"
LOG="$OUT/ui-wildfolk.log"
xvfb-run -a -s "-screen 0 1600x900x24" \
  godot --path game --rendering-driver opengl3 -- --hud=off --plants=off --world=512x64x512 --units=0 --focus=100,276 \
    --lab=reel:$MODELS --lab-gap=2.4 --input="$STEPS" 2>&1 \
  | grep -E "^(UI|Saved|Screenshot|Input script|Lab)" | tee "$LOG"
! grep -q '^Input script' "$LOG" || fail "a scripted step failed: $(grep '^Input script' "$LOG")"
grep -q '^Lab: 10 models' "$LOG" || fail "the lab did not stand the ten in a row: $(grep '^Lab:' "$LOG")"
grep -q "^Lab on bones: $MODELS\$" "$LOG" || fail "not every one of the ten is on bones: $(grep '^Lab on bones' "$LOG")"
[ "$(grep -c '^Saved screenshot' "$LOG")" -eq 2 ] || fail "missing screenshots"

LOG2="$OUT/ui-wildfolk-dead.log"
xvfb-run -a -s "-screen 0 1600x900x24" \
  godot --path game --rendering-driver opengl3 -- --test-mode --input="
wait 20
key escape
key f1
camera 170,404 20 24 8
wait 5
print
spawn militia 166,404 5 0
spawn risen_dead 174,403 5 7
spawn barrow_wight 174,406 1 7
spawn restless_shade 172,408 1 7
ticks 24
shot $OUT/ui-wildfolk-dead.png
ticks 20
print
" 2>&1 | grep -E "^(UI|Saved|Screenshot|Input script)" > "$LOG2"
grep -oE "^(Saved.*|Input script.*)|(shambling|lurches|drifting|units_washed)=[^ ]+" "$LOG2" | tr "\n" " "; echo
! grep -q '^Input script' "$LOG2" || fail "a scripted step found nothing to click: $(grep '^Input script' "$LOG2")"
mapfile -t UI < <(grep '^UI ' "$LOG2")
[ "${#UI[@]}" -eq 2 ] || fail "expected 2 UI lines from the fight, got ${#UI[@]}"
[ "$(field "${UI[0]}" lurches)" = 0 ] || fail "somebody shambles before the dead are there: ${UI[0]}"
[ "$(field "${UI[1]}" shambling)" -ge 5 ] || fail "the dead do not come on shambling: ${UI[1]}"
[ "$(field "${UI[1]}" lurches)" -ge 5 ] || fail "the dead take no steps: ${UI[1]}"
[ "$(field "${UI[1]}" drifting)" -ge 1 ] || fail "the shade does not drift: ${UI[1]}"
[ "$(field "${UI[1]}" units_washed)" -ge 1 ] || fail "the shade is not drawn on its bones in its cold light: ${UI[1]}"
[ -f "$OUT/ui-wildfolk-dead.png" ] || fail "missing ui-wildfolk-dead.png"
echo "UI wildfolk screenshot test OK: $OUT"
