#!/usr/bin/env bash
# Scripted-input screenshot test for the general (rules: "The general" under Armies in docs/rules.md, ArmySystem.General.cs).
# Seed 1234, test mode at 260,416: two groups of five of your soldiers are put down there, one south and one north, with two
# enemy houses to the west. Each group is formed into an army (F8) and put Under the general; the general is first left
# defending our lands, then told to Take a town on the houses (a click on them): the armies gather short of it and strike
# together as one host, and the General line says so. Saves PNGs to OUT_DIR and fails if the UI state is not as expected.
# Usage: scripts/ui-general-screenshots.sh [OUT_DIR]
set -euo pipefail
OUT="$(realpath -m "${1:-screenshots/general}")"
mkdir -p "$OUT"
cd "$(dirname "$0")/.."
dotnet build game/Game.csproj -v q -nologo >/dev/null
[ -d game/.godot ] || godot --headless --path game --import >/dev/null 2>&1 || true

fail() { echo "UI general test failed: $1" >&2; exit 1; }
field() { [[ "$1" =~ (^| )$2=([^ ]+) ]] && echo "${BASH_REMATCH[2]}"; }

STEPS="
wait 20
building house 226,408 1
building house 220,422 1
spawn spearman 258,436 3
spawn archer 262,438 2
spawn spearman 258,396 3
spawn archer 262,394 2
ticks 2
key f1
camera 240,414 0 64 40
wait 5
dragworld 250,g,428 272,g,446
wait 2
key f8
ticks 2
clickui army_general
mouse 1000,300
ticks 2
dragworld 250,g,386 272,g,404
wait 2
key f8
ticks 2
clickui army_general
mouse 1000,300
ticks 60
wait 2
print
shot $OUT/ui-general-defending.png
clickui army_strategy_taketown
wait 2
print
clickworld 228,g,410
ticks 2
ticks 120
wait 2
print
shot $OUT/ui-general-gathering.png
ticks 600
wait 2
print
shot $OUT/ui-general-attack.png
"
LOG="$OUT/ui-general.log"
xvfb-run -a -s "-screen 0 1600x900x24" \
  godot --path game --rendering-driver opengl3 -- --seed=1234 --focus=260,416 --test-mode --input="$STEPS" 2>&1 \
  | grep -E "^(UI|Saved|Screenshot|Input script)" | tee "$LOG"

! grep -q '^Input script' "$LOG" || fail "a scripted step found nothing to click"
mapfile -t UI < <(grep '^UI ' "$LOG")
[ "${#UI[@]}" -eq 4 ] || fail "expected 4 UI lines, got ${#UI[@]}"
[ "$(field "${UI[0]}" general)" = defend ] && [ "$(field "${UI[0]}" under_general)" -eq 2 ] || fail "the two armies are not under a general defending: ${UI[0]}"
[ "$(field "${UI[0]}" army_under_general)" -eq 1 ] || fail "the selected army is not under the general: ${UI[0]}"
[ "$(field "${UI[1]}" tool)" = ArmyGoal ] || fail "Take a town did not start the click on the town: ${UI[1]}"
[ "$(field "${UI[2]}" general)" = taketown ] || fail "the general was not told to take the town: ${UI[2]}"
case "$(field "${UI[2]}" general_note)" in gathering|buildingup|attacking) ;; *) fail "the general is not gathering for the attack: ${UI[2]}" ;; esac
case "$(field "${UI[3]}" general_note)" in attacking|towntaken) ;; *) fail "the armies did not strike the town: ${UI[3]}" ;; esac
[ "$(grep -c '^Saved screenshot' "$LOG")" -eq 3 ] || fail "missing screenshots"
echo "UI general screenshot test OK: $OUT"
