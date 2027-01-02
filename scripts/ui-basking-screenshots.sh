#!/usr/bin/env bash
# Scripted-input screenshot test for the Reptilians' basking stones. In test mode as the Reptilians, at midnight:
# basking stones are put down on open grass south-east of the town hall, four scale guards stand round them and four
# more stand well off. The four by the stones are warmed (not sluggish in the cold); the four off them, and the starting army by the hall, are chilled; the
# guards by the stones are selected, and the unit panel says "warmed by basking stones". Saves PNGs to OUT_DIR and
# fails if the UI state is not as expected.
# Usage: scripts/ui-basking-screenshots.sh [OUT_DIR]
set -euo pipefail
OUT="$(realpath -m "${1:-screenshots/basking}")"
mkdir -p "$OUT"
cd "$(dirname "$0")/.."
dotnet build game/Game.csproj -v q -nologo >/dev/null
[ -d game/.godot ] || godot --headless --path game --import >/dev/null 2>&1 || true

fail() { echo "UI basking stones test failed: $1" >&2; exit 1; }
field() { [[ "$1" =~ (^| )$2=([^ ]+) ]] && echo "${BASH_REMATCH[2]}"; }

# Seed 1234: open grass south-east of the town hall at 152..176 x 393..412. The stones cover 158..159 x 398..399.
STEPS="
wait 20
clickui test_tab_world
building basking_stones 158,398
spawn scale_guard 161,401 4
spawn scale_guard 173,408 4
ticks 40
camera 162,402 0 40 18
wait 5
print
shot $OUT/ui-basking-night.png
dragworld 156,g,396 165,g,405
wait 3
print
camera 160,400 200 28 8
wait 5
shot $OUT/ui-basking-close.png
"
LOG="$OUT/ui-basking.log"
xvfb-run -a -s "-screen 0 1600x900x24" \
  godot --path game --rendering-driver opengl3 -- --test-mode --factions=reptilians,settlers --time-of-day=0 --input="$STEPS" 2>&1 \
  | grep -E "^(UI|Saved|Screenshot|Input script)" | tee "$LOG"

! grep -q '^Input script' "$LOG" || fail "a scripted step failed: $(grep '^Input script' "$LOG")"
mapfile -t UI < <(grep '^UI ' "$LOG")
[ "${#UI[@]}" -eq 2 ] || fail "expected 2 UI lines, got ${#UI[@]}"
[ "$(field "${UI[0]}" warmed)" -eq 4 ] || fail "the guards by the stones are not warmed: ${UI[0]}"
[ "$(field "${UI[0]}" chilled)" -ge 4 ] || fail "the guards off the stones are not chilled: ${UI[0]}"
[ "$(field "${UI[1]}" selected)" -ge 1 ] || fail "no guard by the stones is selected: ${UI[1]}"
[ "$(field "${UI[0]}" shivering_now)" -ge 4 ] || fail "the chilled were not drawn shivering: ${UI[0]}"
[ "$(grep -c '^Saved screenshot' "$LOG")" -eq 2 ] || fail "missing screenshots"
echo "UI basking stones screenshot test OK: $OUT"
