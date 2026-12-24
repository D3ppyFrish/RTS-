#!/usr/bin/env bash
# Scripted-input screenshot test for the vast map (1536 by 1536 blocks) and its frontier. Vast is picked on the start
# screen and the match starts on a world that size, with elder lairs and motherlodes out in the frontier; the camera
# looks at the first motherlode and its keepers. Saves PNGs to OUT_DIR and fails if the UI state is not as expected.
# Usage: scripts/ui-vast-screenshots.sh [OUT_DIR]
set -euo pipefail
OUT="$(realpath -m "${1:-screenshots/vast}")"
mkdir -p "$OUT"
cd "$(dirname "$0")/.."
dotnet build game/Game.csproj -v q -nologo >/dev/null
[ -d game/.godot ] || godot --headless --path game --import >/dev/null 2>&1 || true

fail() { echo "UI vast map test failed: $1" >&2; exit 1; }
field() { [[ "$1" =~ (^| )$2=([^ ]+) ]] && echo "${BASH_REMATCH[2]}"; }

run() {
  xvfb-run -a -s "-screen 0 1600x900x24" \
    godot --path game --rendering-driver opengl3 -- --menu --seed=1234 --input="$1" 2>&1 \
    | grep -E "^(UI|Saved|Screenshot|Input script)" | tee -a "$LOG"
}
LOG="$OUT/ui-vast.log"; : > "$LOG"

# First run: pick Vast, start, read where the motherlodes are.
run "
wait 10
select start_size 2
wait 3
print
shot $OUT/ui-vast-start-screen.png
clickui start_button
waitmatch
wait 10
print
"
! grep -q '^Input script' "$LOG" || fail "a scripted step failed: $(grep '^Input script' "$LOG")"
mapfile -t UI < <(grep '^UI ' "$LOG")
[ "${#UI[@]}" -eq 2 ] || fail "expected 2 UI lines, got ${#UI[@]}"
[ "$(field "${UI[0]}" size)" = 1536 ] || fail "Vast was not picked: ${UI[0]}"
[ "$(field "${UI[1]}" screen)" = match ] || fail "the match did not start: ${UI[1]}"
[ "$(field "${UI[1]}" world)" = 1536x128x1536 ] || fail "the world is not the vast map: ${UI[1]}"
elders="$(field "${UI[1]}" elder_lairs)"
[ "${elders:-0}" -ge 10 ] || fail "only ${elders:-0} elder lairs on the vast map: ${UI[1]}"
lodes="$(field "${UI[1]}" motherlodes)"
count="$(echo "$lodes" | tr ';' '\n' | grep -c ',' || true)"
[ "$count" -ge 5 ] || fail "only $count motherlodes on the vast map: ${UI[1]}"
first="${lodes%%;*}"

# Second run, with no fog of war: the camera over the first motherlode and its keepers.
run "
wait 10
select start_size 2
wait 3
clickui start_fog
wait 2
clickui start_button
waitmatch
wait 10
camera $first 38 45 30
wait 30
shot $OUT/ui-vast-motherlode.png
camera $first 200 60 0
wait 30
shot $OUT/ui-vast-frontier.png
"
! grep -q '^Input script' "$LOG" || fail "a scripted step failed: $(grep '^Input script' "$LOG")"
echo "UI vast map test OK: Vast picked, a 1536x128x1536 world with $elders elder lairs and $count motherlodes (first at $first)"
