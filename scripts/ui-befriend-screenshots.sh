#!/usr/bin/env bash
# Scripted-input screenshot test for befriending beasts (Friends of the wood), in test mode playing the Elves: Friends of
# the wood is given, a wild wolf is put down on open grass south-east of the town hall with a druid near it, and a wild
# boar nearer the hall. The druid is box-selected and right-clicks the wolf: it walks up and sings to it, staff raised (a
# warm ring under the wolf, motes floating up) until the wolf is the Elves', with an alert and a gold burst. Then
# automatic befriending is switched on from the work priorities panel, and the idle druid wins the boar over on its own.
# Saves PNGs to OUT_DIR and fails if the UI state is not as expected.
# Usage: scripts/ui-befriend-screenshots.sh [OUT_DIR]
set -euo pipefail
OUT="$(realpath -m "${1:-screenshots/befriend}")"
mkdir -p "$OUT"
cd "$(dirname "$0")/.."
dotnet build game/Game.csproj -v q -nologo >/dev/null
[ -d game/.godot ] || godot --headless --path game --import >/dev/null 2>&1 || true

fail() { echo "UI befriend test failed: $1" >&2; exit 1; }
field() { [[ "$1" =~ (^| )$2=([^ ]+) ]] && echo "${BASH_REMATCH[2]}"; }

# Seed 1234, west start: open grass south-east of the town hall (152..176 x 393..412), as in the stampede script.
STEPS="
wait 20
grant elf_wood_friends
goods 500
spawn wolf 166,402 1 7
spawn boar 150,400 1 7
spawn druid 160,404
ticks 5
camera 163,404 0 55 26
wait 3
dragworld 159,g,403 161,g,405
wait 2
clickworld 166,g,402 right
ticks 2
print
ticks 100
camera 165,402 20 40 12
wait 4
print
shot $OUT/ui-befriend-coaxing.png
ticks 90
wait 2
print
shot $OUT/ui-befriend-won.png
key ctrl+j
wait 3
clickui prio_befriend
wait 2
key ctrl+j
ticks 600
camera 152,400 20 42 16
wait 4
print
shot $OUT/ui-befriend-auto.png
"
LOG="$OUT/ui-befriend.log"
xvfb-run -a -s "-screen 0 1600x900x24" \
  godot --path game --rendering-driver opengl3 -- --test-mode --factions=elves,orcs --input="$STEPS" 2>&1 \
  | grep -E "^(UI|Saved|Screenshot|Input script)" | tee "$LOG"

! grep -q '^Input script' "$LOG" || fail "a scripted step found nothing to click"
mapfile -t UI < <(grep '^UI ' "$LOG")
[ "${#UI[@]}" -eq 4 ] || fail "expected 4 UI lines, got ${#UI[@]}"
[ "$(field "${UI[0]}" coaxing)" -eq 1 ] || fail "the right click on the wolf should send the druid to it: ${UI[0]}"
[ "$(field "${UI[1]}" coax_ticks)" -gt 0 ] || fail "the druid should be coaxing the wolf: ${UI[1]}"
[ "$(field "${UI[1]}" coax_poses)" -gt 0 ] || fail "the druid should be drawn singing to the wolf: ${UI[1]}"
[ "$(field "${UI[2]}" befriended)" -ge 1 ] && [ "$(field "${UI[2]}" beasts_kept)" -ge 1 ] || fail "the wolf should be won over: ${UI[2]}"
[[ "$(field "${UI[2]}" alert_kinds)" == *BeastBefriended* ]] || fail "winning the wolf over should come up as an alert: ${UI[2]}"
[ "$(field "${UI[3]}" auto_befriend)" -eq 1 ] || fail "automatic befriending should be on: ${UI[3]}"
[ "$(field "${UI[3]}" beasts_kept)" -ge 2 ] || fail "the idle druid should have won the boar over: ${UI[3]}"
[ "$(grep -c '^Saved screenshot' "$LOG")" -eq 3 ] || fail "missing screenshots"
echo "UI befriend screenshot test OK: $OUT"
