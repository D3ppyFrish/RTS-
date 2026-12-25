#!/usr/bin/env bash
# Scripted-input screenshot test for match statistics (issue #388). A match against the computer (seed 1234,
# started automated, on a 512 map) runs a few seconds, then you surrender: the Defeat panel shows each side's
# statistics (a row per side) and a graph of the match (a sample at the start and one at the end), switched from
# Army to Goods gathered and Kills. (Software rendering runs the game far slower than real time, so the match is
# kept short; MatchStatsTests check the sampling through a longer match.)
# Saves PNGs to OUT_DIR and fails if the panel does not show the statistics.
# Usage: scripts/ui-stats-screenshots.sh [OUT_DIR]
set -euo pipefail
OUT="$(realpath -m "${1:-screenshots/ui}")"
mkdir -p "$OUT"
cd "$(dirname "$0")/.."
dotnet build game/Game.csproj -v q -nologo >/dev/null
[ -d game/.godot ] || godot --headless --path game --import >/dev/null 2>&1 || true

fail() { echo "UI stats test failed: $1" >&2; exit 1; }

STEPS="
wait 10
ticks 120
wait 5
clickui surrender_button
wait 3
clickui surrender_yes
ticks 20
wait 5
clickui end_tab_stats
wait 3
shot $OUT/ui-stats-army.png
clickui stats_gathered
wait 3
shot $OUT/ui-stats-gathered.png
clickui stats_kills
wait 3
shot $OUT/ui-stats-kills.png
"
LOG="$OUT/ui-stats.log"
xvfb-run -a -s "-screen 0 1600x900x24" \
  godot --path game --rendering-driver opengl3 -- --seed=1234 --world=512x64x512 --ai --automation --replays="$OUT/replays" --input="$STEPS" 2>&1 \
  | grep -E "^(Saved screenshot|Screenshot|Input script|Match over|Match stats)" | tee "$LOG"

! grep -q '^Input script' "$LOG" || fail "a scripted step found nothing to click"
grep -q '^Match over' "$LOG" || fail "the match did not end"
STATS="$(grep '^Match stats' "$LOG" || true)"
[ -n "$STATS" ] || fail "the end panel shows no statistics"
[[ "$STATS" =~ sides=2 ]] || fail "expected a row for each of the 2 sides: $STATS"
[[ "$STATS" =~ samples=([0-9]+) ]] && [ "${BASH_REMATCH[1]}" -ge 2 ] || fail "expected a sample at the start and at the end: $STATS"
[ "$(grep -c "^Saved screenshot" "$LOG")" -eq 3 ] || fail "expected 3 screenshots"
echo "UI stats test passed"
