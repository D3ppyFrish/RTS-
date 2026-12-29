#!/usr/bin/env bash
# Scripted-input screenshot test for quests out in the wild: Old Maren, a shepherd, waits by her lantern south of the
# west start with a scroll floating over her. The starting units are drag-selected and sent to her with a right click
# beside her; once they have stood by her a few seconds they have heard her out and the quest is theirs (an alert,
# the quests button on the top bar), and a gold mark floats over the wolves' den she wants cleared. Saves PNGs to
# OUT_DIR and fails if the UI state is not as expected.
# Usage: scripts/ui-quests-screenshots.sh [OUT_DIR]
set -euo pipefail
OUT="$(realpath -m "${1:-screenshots/quests}")"
mkdir -p "$OUT"
cd "$(dirname "$0")/.."
dotnet build game/Game.csproj -v q -nologo >/dev/null
[ -d game/.godot ] || godot --headless --path game --import >/dev/null 2>&1 || true

# Seed 1234, west start: town hall at 128..134 x 381..387, starting units in rows just south of it. Old Maren stands at
# 132,461 (level 83); the wolves' den she wants cleared is the start lair at 171,384.
STEPS="
wait 20
print
camera 132,461 30 40 12
wait 10
shot $OUT/ui-quest-giver.png
camera 131,389 45 55 22
wait 5
down 520,260
mouse 800,450
mouse 1080,640
up 1080,640
wait 2
print
camera 132,461 30 35 14
wait 5
clickworld 134,g,461 right
ticks 2
print
ticks 700
wait 5
print
shot $OUT/ui-quest-taken.png
camera 165,400 40 55 30
wait 10
shot $OUT/ui-quest-goal.png
"
LOG="$OUT/ui-quests.log"
xvfb-run -a -s "-screen 0 1600x900x24" \
  godot --path game --rendering-driver opengl3 -- --houses=1 --input="$STEPS" 2>&1 | grep -E "^(UI|Saved|Screenshot)" | tee "$LOG"

fail() { echo "UI quests test failed: $1" >&2; exit 1; }
field() { [[ "$1" =~ (^| )$2=([^ ]+) ]] && echo "${BASH_REMATCH[2]}"; }
mapfile -t UI < <(grep '^UI ' "$LOG")
[ "${#UI[@]}" -eq 4 ] || fail "expected 4 UI lines, got ${#UI[@]}"
[ "$(field "${UI[0]}" quests)" -ge 3 ] || fail "the map should have quest givers: ${UI[0]}"
[ "$(field "${UI[1]}" quests_taken)" -eq 0 ] || fail "no quest should be taken yet: ${UI[1]}"
[ "$(field "${UI[3]}" quests_taken)" -eq 1 ] || fail "standing by the giver should take her quest: ${UI[3]}"
[[ "$(field "${UI[3]}" alert_kinds)" == *QuestTaken* ]] || fail "taking the quest should come up as an alert: ${UI[3]}"
[ "$(field "${UI[3]}" folk_pointed)" -ge 1 ] || fail "the giver should point the way once her quest is taken: ${UI[3]}"
[ "$(grep -c '^Saved screenshot' "$LOG")" -eq 3 ] || fail "missing screenshots"
echo "UI quests screenshot test OK: $OUT"
