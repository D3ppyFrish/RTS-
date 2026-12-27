#!/usr/bin/env bash
# Scripted-input screenshot test for first-time hints (game/scripts/HintPopup.cs, src/Sim/Tutorial/Hints.cs), at
# 1280x720, 1600x900 and 1920x1080. Seed 1234, a battle setup (--battle=8) at 260,416, hints on (--hints): you select
# your eight soldiers and the "Form an army" hint comes up by itself beside the Form army button, pointing at it,
# inside the window and not over it. Got it dismisses it; F8 forms the army and the fighting styles hint is shown
# (hint battle_plans) by the Style row. A hint about the world (the boss's wind-up) sits under the top bar.
# Its Guide button opens the Encyclopedia's Guide tab on that page, and searching the guide finds the spell combos.
# Saves PNGs to OUT_DIR and fails if the UI state is not as expected.
# Usage: scripts/ui-hints-screenshots.sh [OUT_DIR]
set -euo pipefail
OUT="$(realpath -m "${1:-screenshots/hints}")"
mkdir -p "$OUT"
cd "$(dirname "$0")/.."
dotnet build game/Game.csproj -v q -nologo >/dev/null
[ -d game/.godot ] || godot --headless --path game --import >/dev/null 2>&1 || true

fail() { echo "UI hints test failed: $1" >&2; exit 1; }
field() { [[ "$1" =~ (^| )$2=([^ ]+) ]] && echo "${BASH_REMATCH[2]}"; }

for SIZE in 1280x720 1600x900 1920x1080; do
  # Your soldiers stand at x 254, z 409..423; the enemy's at x 266.
  # The world's own hints (harpies in sight, the mage's spell combos) are counted seen, so the army's come first.
  STEPS="
hintsseen sky_raiders,spell_combos,warlord,boss
wait 20
camera 252,410 0 55 34
wait 5
dragworld 248,g,404 258,g,428
wait 40
print
shot $OUT/ui-hint-army-$SIZE.png
clickui hint_ok
wait 2
key f8
ticks 2
wait 2
hint battle_plans
wait 4
print
shot $OUT/ui-hint-plans-$SIZE.png
hint boss
wait 4
print
shot $OUT/ui-hint-world-$SIZE.png
clickui hint_guide
wait 4
print
clickui codex_search
type lightning
wait 4
print
shot $OUT/ui-hint-guide-$SIZE.png
"
  LOG="$OUT/ui-hints-$SIZE.log"
  xvfb-run -a -s "-screen 0 ${SIZE}x24" \
    godot --path game --rendering-driver opengl3 --resolution "$SIZE" -- --seed=1234 --focus=260,416 --battle=8 --hints --input="$STEPS" 2>&1 \
    | grep -E "^(UI|Saved|Screenshot|Input script)" | tee "$LOG" | cut -c1-200

  ! grep -q '^Input script' "$LOG" || fail "$SIZE: a scripted step found nothing to click"
  mapfile -t UI < <(grep '^UI ' "$LOG")
  [ "${#UI[@]}" -eq 5 ] || fail "$SIZE: expected 5 UI lines, got ${#UI[@]}"
  L="${UI[0]}"
  [ "$(field "$L" hint)" = armies ] && [ "$(field "$L" hint_target)" = army_form ] || fail "$SIZE: selecting soldiers did not bring up the army hint by Form army: $L"
  [ "$(field "$L" hint_over_target)" -eq 0 ] && [ "$(field "$L" hint_inside)" -eq 1 ] || fail "$SIZE: the army hint covers its button or leaves the window: $L"
  L="${UI[1]}"
  [ "$(field "$L" army_size)" -eq 8 ] || fail "$SIZE: no army of eight: $L"
  [ "$(field "$L" hint)" = battle_plans ] && [ "$(field "$L" hint_target)" = army_style_cautious ] || fail "$SIZE: the styles hint is not by the Style row: $L"
  [ "$(field "$L" hint_over_target)" -eq 0 ] && [ "$(field "$L" hint_inside)" -eq 1 ] || fail "$SIZE: the plans hint covers its button or leaves the window: $L"
  [ "$(field "$L" hints_seen)" -eq 6 ] || fail "$SIZE: expected the four counted seen and two shown: $L"
  L="${UI[2]}"
  [ "$(field "$L" hint)" = boss ] && [ "$(field "$L" hint_target)" = none ] && [ "$(field "$L" hint_inside)" -eq 1 ] || fail "$SIZE: the boss hint is not shown in the window: $L"
  L="${UI[3]}"
  [ "$(field "$L" codex)" -eq 1 ] && [ "$(field "$L" codex_tab)" = guide ] && [ "$(field "$L" codex_page)" = boss ] || fail "$SIZE: Guide did not open the boss's guide page: $L"
  [ "$(field "$L" hint)" = none ] || fail "$SIZE: the hint stayed up over the Encyclopedia: $L"
  L="${UI[4]}"
  [ "$(field "$L" codex_entries)" -ge 1 ] && [ "$(field "$L" codex_page)" = spell_combos ] || fail "$SIZE: searching the guide for lightning did not find spell combos: $L"
  [ "$(grep -c '^Saved screenshot' "$LOG")" -eq 4 ] || fail "$SIZE: missing screenshots"
done
echo "UI hints screenshot test OK: $OUT"
