#!/usr/bin/env bash
# Scripted-input screenshot test for the bandits (MonsterSystem.Bandits.cs). Seed 1234 in test mode: the test panel puts a
# bandit hideout on the open grass south-east of the west start (a hideout placed in test mode is strong enough to send a
# party at once), and a caravan of the west player's is sent east along a road south of it. Four bandits slip off to the
# road where it passes nearest the hideout and lie in wait there, crouched and hidden (bandit_state=waiting,
# lying_in_wait=4), shot as the caravan comes up. Then they fall on it (ambushes >= 1) and are shot robbing it. Saves PNGs
# to OUT_DIR and fails if the UI state is not as expected.
# Usage: scripts/ui-bandit-screenshots.sh [OUT_DIR]
set -euo pipefail
OUT="$(realpath -m "${1:-screenshots/ui}")"
mkdir -p "$OUT"
cd "$(dirname "$0")/.."
dotnet build game/Game.csproj -v q -nologo >/dev/null
[ -d game/.godot ] || godot --headless --path game --import >/dev/null 2>&1 || true

fail() { echo "UI bandit test failed: $1" >&2; exit 1; }
field() { [[ "$1" =~ (^| )$2=([^ ]+) ]] && echo "${BASH_REMATCH[2]}"; }
LOG="$OUT/ui-bandit.log"
xvfb-run -a -s "-screen 0 1600x900x24" \
  godot --path game --rendering-driver opengl3 -- --test-mode --input="
wait 20
camera 166,404 30 55 40
wait 5
clickui test_cat_lair
clickui test_place
select test_item Bandit
clickworld 165,g,404
key escape
ticks 3
spawn caravan 110,428 1 0
ticks 3
clickunit 1
clickworld 230,g,428 right
ticks 200
print
camera 160,428 190 40 18
wait 10
shot $OUT/ui-bandit-waiting.png
ticks 40
print
camera 157,428 190 40 14
wait 10
shot $OUT/ui-bandit-ambush.png
" 2>&1 | grep -E "^(UI|Saved|Screenshot|Input script)" > "$LOG"
grep -oE "^(Saved.*|Input script.*)|(hideouts|bandit_state|ambushes|bandits_robbed|lying_in_wait)=[^ ]+" "$LOG" | tr "\n" " "; echo
! grep -q '^Input script' "$LOG" || fail "a scripted step found nothing to click"
mapfile -t UI < <(grep '^UI ' "$LOG")
[ "${#UI[@]}" -eq 2 ] || fail "expected 2 UI lines, got ${#UI[@]}"
[ "$(field "${UI[0]}" hideouts)" -ge 1 ] || fail "no bandit hideout was placed: ${UI[0]}"
[ "$(field "${UI[0]}" bandit_state)" = waiting ] || fail "the bandits are not lying in wait: ${UI[0]}"
[ "$(field "${UI[0]}" lying_in_wait)" -ge 4 ] || fail "fewer than four bandits lie in wait: ${UI[0]}"
[ "$(field "${UI[1]}" ambushes)" -ge 1 ] || fail "the bandits did not fall on the caravan: ${UI[1]}"
for f in waiting ambush; do [ -f "$OUT/ui-bandit-$f.png" ] || fail "missing ui-bandit-$f.png"; done
echo "UI bandit screenshot test OK: $OUT"
