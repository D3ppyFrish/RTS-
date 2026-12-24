#!/usr/bin/env bash
# Scripted-input screenshot test for the skinchangers (MonsterSystem.Skinchangers.cs).
# Seed 1234 in test mode: the test panel puts a skinchanger hollow on the grass east of the west start (a hollow placed in
# test mode sends its first raid within seconds). The skinchanger walks into the west town in the shape of one of its
# workers (in_disguise >= 1), does its mischief there (mischiefs >= 1), and a spearman put down beside it right after
# catches it in the act (unmasked >= 1).
# Saves PNGs to OUT_DIR and fails if the UI state is not as expected.
# Usage: scripts/ui-skinchanger-screenshots.sh [OUT_DIR]
set -euo pipefail
OUT="$(realpath -m "${1:-screenshots/ui}")"
mkdir -p "$OUT"
cd "$(dirname "$0")/.."
dotnet build game/Game.csproj -v q -nologo >/dev/null
[ -d game/.godot ] || godot --headless --path game --import >/dev/null 2>&1 || true

fail() { echo "UI skinchanger test failed: $1" >&2; exit 1; }
field() { [[ "$1" =~ (^| )$2=([^ ]+) ]] && echo "${BASH_REMATCH[2]}"; }
LOG="$OUT/ui-skinchanger.log"
xvfb-run -a -s "-screen 0 1600x900x24" \
  godot --path game --rendering-driver opengl3 -- --test-mode --input="
wait 20
camera 166,404 30 55 40
wait 5
clickui test_cat_lair
clickui test_place
select test_item Skinchanger
clickworld 165,g,404
key escape
key f1
ticks 400
print
lookimpostor 200 40 16
wait 10
shot $OUT/ui-skinchanger-disguised.png
untilmischief 1 6000
ticks 2
spawn spearman impostor 2
untilunmasked 1 600
ticks 30
print
lookimpostor 200 40 16
wait 10
shot $OUT/ui-skinchanger-unmasked.png
" 2>&1 | grep -E "^(UI|Saved|Screenshot|Input script)" > "$LOG"
grep -oE "^(Saved.*|Input script.*)|(hollows|impostors|in_disguise|unmasked|skin_mischiefs|impostor_state)=[^ ]+" "$LOG" | tr "\n" " "; echo
! grep -q '^Input script' "$LOG" || fail "a scripted step found nothing to click"
mapfile -t UI < <(grep '^UI ' "$LOG")
[ "${#UI[@]}" -eq 2 ] || fail "expected 2 UI lines, got ${#UI[@]}"
[ "$(field "${UI[0]}" in_disguise)" -ge 1 ] || fail "no skinchanger walking in disguise: ${UI[0]}"
[ "$(field "${UI[1]}" skin_mischiefs)" -ge 1 ] || fail "no mischief done: ${UI[1]}"
[ "$(field "${UI[1]}" unmasked)" -ge 1 ] || fail "no skinchanger unmasked: ${UI[1]}"
for f in disguised unmasked; do [ -f "$OUT/ui-skinchanger-$f.png" ] || fail "missing ui-skinchanger-$f.png"; done
echo "UI skinchanger screenshot test OK: $OUT"
