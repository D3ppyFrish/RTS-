#!/usr/bin/env bash
# Scripted-input screenshot test for treasure chests and mimics (Units/MonsterSystem.Mimics.cs; looks: MimicRenderer.cs).
# Seed 1234 in test mode: a real chest and a mimic posing as one are put on the ground east of the west start, both shut
# (chests_shut=2). Four spearmen are sent with a right click to open the real one: they pry it open and its goods go home
# (chests_opened >= 1). Then a right click on the other: the mimic springs on the first to reach it and bites
# (mimic_bites >= 1), and the spearmen kill it for its hoard.
# Saves PNGs to OUT_DIR and fails if the UI state is not as expected.
# Usage: scripts/ui-mimic-screenshots.sh [OUT_DIR]
set -euo pipefail
OUT="$(realpath -m "${1:-screenshots/ui}")"
mkdir -p "$OUT"
cd "$(dirname "$0")/.."
dotnet build game/Game.csproj -v q -nologo >/dev/null
[ -d game/.godot ] || godot --headless --path game --import >/dev/null 2>&1 || true

fail() { echo "UI mimic test failed: $1" >&2; exit 1; }
field() { [[ "$1" =~ (^| )$2=([^ ]+) ]] && echo "${BASH_REMATCH[2]}"; }
LOG="$OUT/ui-mimic.log"
xvfb-run -a -s "-screen 0 1600x900x24" \
  godot --path game --rendering-driver opengl3 -- --test-mode --input="
wait 20
key f1
chest 186,396 real
chest 186,410 mimic
spawn spearman 176,402 4
ticks 20
camera 182,403 0 50 26
wait 3
print
lookchest -1 200 22 6
wait 3
shot $OUT/ui-mimic-posing.png
camera 182,403 0 50 26
wait 3
dragworld 172,g,398 180,g,406
clickworld 186,g,396 right
untilmimic opened 1 1500
ticks 6
lookchest -2 200 24 7
wait 3
shot $OUT/ui-mimic-opened.png
camera 182,403 0 50 26
wait 3
clickworld 186,g,410 right
untilmimic bite 1 1500
print
ticks 2
lookchest -1 200 24 7
wait 2
shot $OUT/ui-mimic-bite.png
untilmimic dead 1 2400
ticks 20
print
lookchest -1 200 24 7
wait 3
shot $OUT/ui-mimic-hoard.png
" 2>&1 | grep -E "^(UI|Saved|Screenshot|Input script)" > "$LOG"
grep -oE "^(Saved.*|Input script.*)|(chests|chests_shut|chests_opened|mimics_sprung|mimic_bites|mimic_breaths)=[^ ]+" "$LOG" | tr "\n" " "; echo
! grep -q '^Input script' "$LOG" || fail "a scripted step found nothing to click"
mapfile -t UI < <(grep '^UI ' "$LOG")
[ "${#UI[@]}" -eq 3 ] || fail "expected 3 UI lines, got ${#UI[@]}"
[ "$(field "${UI[0]}" chests_shut)" -ge 2 ] || fail "the two chests do not both stand shut: ${UI[0]}"
[ "$(field "${UI[2]}" chests_opened)" -ge 1 ] || fail "nobody opened the real chest: ${UI[2]}"
[ "$(field "${UI[2]}" chest_heaves)" -ge 1 ] && [ "$(field "${UI[2]}" finds_held_up)" -ge 1 ] || fail "nobody was seen heaving at the lid or holding up the gold: ${UI[2]}"
[ "$(field "${UI[2]}" mimic_bites)" -ge 1 ] || fail "the mimic never bit anyone: ${UI[2]}"
for f in posing opened bite hoard; do [ -f "$OUT/ui-mimic-$f.png" ] || fail "missing ui-mimic-$f.png"; done
echo "UI mimic screenshot test OK: $OUT"
