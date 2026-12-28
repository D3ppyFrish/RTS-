#!/usr/bin/env bash
# Scripted-input screenshot test for scout reports. Seed 1234, a battle setup (--battle=8) at 260,416 with fog on:
# you select your whole army and press Explore (F9); they walk off to ground you have never seen, running from what
# chases them, and each lair, enemy town or city-state they come upon for the first time is reported. Lairs, city-states
# and town sites share one gold "Scouts found: ..." line (issue #687), so a flood of finds takes one slot of the alert
# column; hovering it lists them all, and clicking it looks at each in turn. Saves PNGs to OUT_DIR and fails if the UI
# state is not as expected.
set -euo pipefail
OUT="$(realpath -m "${1:-screenshots/scout-reports}")"
mkdir -p "$OUT"
cd "$(dirname "$0")/.."
dotnet build game/Game.csproj -v q -nologo >/dev/null
[ -d game/.godot ] || godot --headless --path game --import >/dev/null 2>&1 || true

fail() { echo "UI scout reports test failed: $1" >&2; exit 1; }
field() { [[ "$1" =~ (^| )$2=([^ ]+) ]] && echo "${BASH_REMATCH[2]}"; }

STEPS="
wait 20
camera 248,416 0 55 40
wait 5
clickui army_button
wait 2
clickui explore
ticks 2
wait 2
print
ticks 600
wait 2
print
shot $OUT/ui-scout-reports.png
key Space
wait 2
hoveralert Sighted
wait 40
shot $OUT/ui-scout-report-list.png
key Space
wait 2
clickalert Scouts found
wait 6
print
shot $OUT/ui-scout-report-clicked.png
"
LOG="$OUT/ui-scout-reports.log"
xvfb-run -a -s "-screen 0 1600x900x24" \
  godot --path game --rendering-driver opengl3 -- --seed=1234 --focus=260,416 --battle=8 --fog --input="$STEPS" 2>&1 | grep -E "^(UI|Saved|Screenshot)" | tee "$LOG"

mapfile -t UI < <(grep '^UI ' "$LOG")
[ "${#UI[@]}" -eq 3 ] || fail "expected 3 UI lines, got ${#UI[@]}"
[ "$(field "${UI[0]}" exploring)" -ge 1 ] || fail "nobody is exploring: ${UI[0]}"
# Which lairs the scouts come upon first, and when, changes as the wilds do: some reports will do, all on one line
# (an enemy town found may have a line of its own).
[ "$(field "${UI[1]}" scout_reports)" -ge 2 ] || fail "too few scout reports: ${UI[1]}"
[ "$(field "${UI[1]}" scout_roll)" -ge 2 ] || fail "the scout reports are not on one line: ${UI[1]}"
sighted=$(field "${UI[1]}" alert_kinds | tr ',' '\n' | grep -c '^Sighted$' || true)
[ "$sighted" -le 2 ] || fail "scout reports take $sighted lines: ${UI[1]}"
[ "$(field "${UI[2]}" camera)" != "$(field "${UI[1]}" camera)" ] || fail "clicking the scout line did not look there: ${UI[2]}"
[ "$(grep -c '^Saved screenshot' "$LOG")" -eq 3 ] || fail "missing screenshots"
echo "UI scout reports screenshot test OK: $OUT"
