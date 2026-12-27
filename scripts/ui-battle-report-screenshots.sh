#!/usr/bin/env bash
# Scripted-input screenshot test for battle reports (BattleReports.cs, game: BattleReportPanel.cs). Seed 1234 in test mode,
# a battle setup (--battle=8) at 260,416 and a barracks of yours to the south: you put your eight soldiers in an army (F8)
# and five enemy riders ride in with the enemy's own eight. Once the fighting is over the Battles button in the alerts
# column lights up; clicking it opens the report (who won, losses, standouts, what the army decided, suggestions), a
# suggestion is applied with its button, and Past battles lists the report. Saves PNGs to OUT_DIR and fails if the UI
# state is not as expected.
# Usage: scripts/ui-battle-report-screenshots.sh [OUT_DIR]
set -euo pipefail
OUT="$(realpath -m "${1:-screenshots/battle-report}")"
mkdir -p "$OUT"
cd "$(dirname "$0")/.."
dotnet build game/Game.csproj -v q -nologo >/dev/null
[ -d game/.godot ] || godot --headless --path game --import >/dev/null 2>&1 || true

fail() { echo "UI battle report test failed: $1" >&2; exit 1; }
field() { [[ "$1" =~ (^| )$2=([^ ]+) ]] && echo "${BASH_REMATCH[2]}"; }

STEPS="
wait 20
building barracks 258,432
camera 252,410 0 55 34
wait 5
dragworld 248,g,404 258,g,428
wait 2
key f8
ticks 2
spawn rider 272,412 5 1
clickui army_charge
ticks 2
print
ticks 700
camera 262,414 0 55 30
wait 5
mouseworld 290,g,418
wait 2
print
shot $OUT/ui-battle-alert.png
clickui battle_button
mouseworld 290,g,418
wait 3
print
shot $OUT/ui-battle-report.png
clickui battle_advice_0
ticks 2
print
clickui battle_report_list
mouseworld 290,g,418
wait 3
print
shot $OUT/ui-battle-list.png
"
LOG="$OUT/ui-battle-report.log"
xvfb-run -a -s "-screen 0 1600x900x24" \
  godot --path game --rendering-driver opengl3 -- --test-mode --seed=1234 --focus=260,416 --battle=8 --input="$STEPS" 2>&1 \
  | grep -E "^(UI|Saved|Screenshot|Input script)" | tee "$LOG"

! grep -q '^Input script' "$LOG" || fail "a scripted step found nothing to click"
mapfile -t UI < <(grep '^UI ' "$LOG")
[ "${#UI[@]}" -eq 5 ] || fail "expected 5 UI lines, got ${#UI[@]}"
[ "$(field "${UI[0]}" battle_button)" -eq 0 ] && [ "$(field "${UI[0]}" battles)" -eq 0 ] || fail "a report before any battle: ${UI[0]}"
[ "$(field "${UI[1]}" battles)" -ge 1 ] && [ "$(field "${UI[1]}" battle_button)" -eq 2 ] || fail "no battle report alert after the fight: ${UI[1]}"
[ "$(field "${UI[2]}" battle_report)" -ge 1 ] && [ "$(field "${UI[2]}" battle_outcome)" != none ] || fail "the Battles button did not open the report: ${UI[2]}"
[ "$(field "${UI[2]}" battle_advice)" -ge 1 ] || fail "the report suggests nothing: ${UI[2]}"
[ "$(field "${UI[3]}" battle_applied)" -eq 1 ] || fail "the suggestion's button did nothing: ${UI[3]}"
[ "$(field "${UI[4]}" battle_list)" -eq 1 ] || fail "Past battles did not list the reports: ${UI[4]}"
[ "$(grep -c '^Saved screenshot' "$LOG")" -eq 3 ] || fail "missing screenshots"
echo "UI battle report screenshot test OK: $OUT"
