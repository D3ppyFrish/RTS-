#!/usr/bin/env bash
# Scripted-input screenshot test for the elemental combos, in test mode: test mode floods a shallow pond on the open
# grass south-east of your town hall and puts enemy spearmen wading in it, your mages and knights on its north bank.
# Your mages' lightning runs through the water from the one they blast to the others wading; on auto-cast they freeze an ice bridge over the pond where the spearmen wade, freezing them fast in the ice;
# your knights' heavy blows shatter the frozen;
# and a siege engineer's fire pot melts the ice under an enemy on it, in steam. Each shot is taken paused, right as the
# combo goes off, and the state printed. Saves PNGs to OUT_DIR and fails if the UI state is not as expected.
# Usage: scripts/ui-combo-screenshots.sh [OUT_DIR]
set -euo pipefail
OUT="$(realpath -m "${1:-screenshots/combos}")"
mkdir -p "$OUT"
cd "$(dirname "$0")/.."
dotnet build game/Game.csproj -v q -nologo >/dev/null
[ -d game/.godot ] || godot --headless --path game --import >/dev/null 2>&1 || true

fail() { echo "UI combo test failed: $1" >&2; exit 1; }
field() { [[ "$1" =~ (^| )$2=([^ ]+) ]] && echo "${BASH_REMATCH[2]}"; }

# Seed 1234, west start: the pond is the top block of 154..172 x 398..405 turned to water, one block deep, so units
# wade it. The ice bridge goes from bank to bank across it (north to south).
STEPS="
wait 20
blocks 154,g,398 172,g,405 Water
camera 162,400 20 40 14
key f1
key f5
wait 5
spawn spearman 161,401 3 1
spawn spearman 166,402 3 1
spawn spearman 158,403 2 1
spawn mage 162,394 2
untilcombo conduct 1
key space
wait 3
shot $OUT/ui-combo-lightning.png
print
key space
untilcombo freeze 2
ticks 4
key space
wait 3
shot $OUT/ui-combo-frozen.png
print
key space
spawn knight 162,395 3
untilcombo shatter 1
key space
wait 3
shot $OUT/ui-combo-shatter.png
print
key space
spawn siege_engineer 163,394 1
untilcombo melt 1
ticks 6
key space
wait 3
shot $OUT/ui-combo-melt.png
print
key space
"
LOG="$OUT/ui-combo.log"
xvfb-run -a -s "-screen 0 1600x900x24" \
  godot --path game --rendering-driver opengl3 -- --test-mode --input="$STEPS" 2>&1 \
  | grep -E "^(UI|Saved|Screenshot|Input script)" > "$LOG"
grep -E "^(Saved|Screenshot|Input script)" "$LOG" || true

! grep -q '^Input script' "$LOG" || fail "a scripted step failed: $(grep '^Input script' "$LOG")"
mapfile -t UI < <(grep '^UI ' "$LOG")
[ "${#UI[@]}" -eq 4 ] || fail "expected 4 UI lines, got ${#UI[@]}"
[ "$(field "${UI[0]}" conducted)" -ge 1 ] || fail "no lightning ran through the water: ${UI[0]}"
[ "$(field "${UI[1]}" frozen_fast)" -ge 2 ] || fail "the mages froze nobody: ${UI[1]}"
[ "$(field "${UI[1]}" iced_drawn)" -ge 1 ] || fail "no frozen unit drawn in its ice: ${UI[1]}"
[ "$(field "${UI[2]}" shattered)" -ge 1 ] || fail "no knight shattered the ice: ${UI[2]}"
[ "$(field "${UI[3]}" melted)" -ge 1 ] || fail "no fire melted the ice: ${UI[3]}"
[ "$(field "${UI[3]}" combo_effects)" -ge 4 ] || fail "the combos were not drawn: ${UI[3]}"
[ "$(grep -c '^Saved screenshot' "$LOG")" -eq 4 ] || fail "missing screenshots"
echo "UI combo screenshot test OK: $OUT"
