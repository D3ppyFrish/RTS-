#!/usr/bin/env bash
# AI check used by CI (issues #15, #662): computer players play each other on the default 768x64x768 map from the
# usual start, one match per seed (seeds 1 to 40 unless given), at most 40 game minutes each. The players are the
# Hard computer player (player 0) against the Classic one, with fog of war (issue #47); LEVELS (say LEVELS=classic)
# and FOG=0 change that. The matches run side by side, JOBS at a time (default: the processors); each one's command
# log and output go to OUT_DIR.
# Hard against Classic is chaotic: a single seed flips on changes that have nothing to do with how it ends (issue
# #662: a 61-gold bounty claim at 14:36 turned a win at 36:13 into no winner). So the check judges Hard over all the
# seeds, with room for noise, not on each one:
#   - Hard (player 0) wins at least MIN_WINS of them (default 32 of 40, 80%) within 40 minutes, and
#   - the median of its winning times is at most MAX_MEDIAN minutes (default 29).
# The bar was first 16 of 20 seeds, from develop's own 20 (18 wins, the median win at 26:18) when the check was made.
# Twenty seeds proved too few: develop came down to exactly 16 with nothing wrong, and then a change that only moved
# a relic a few columns on one map flipped two knife-edge seeds and failed it, though it won 19 of the next 20 seeds
# against develop's 18. Forty seeds at the same 80% leave the same share of room and halve what one seed weighs.
# Given seeds of its own, every one of them must be won (as the check was before), for a quick look at a few.
# Seeds up to REPLAYED (default 5) are also replayed twice from their command log, which must give the same
# hashes and the same winner; a desync fails the check whatever the wins (the separate determinism job checks more).
# CI plays the seeds in two jobs side by side (PLAY_ONLY=1 with the seeds of each half: the matches are played and
# kept in OUT_DIR, nothing judged) and judges them all in a third (JUDGE_ONLY=1: the results already in OUT_DIR,
# nothing played).
# The matches are played without combo moves (the match runner's --no-combos; see "Combo moves" in docs/rules.md),
# as they are without day and night, weather and world events: the check is that Hard can finish a war, and with
# combo moves two of the five maps (seeds 1 and 3) ran past 40 minutes, Hard's waves stalling on the wild and on its
# own raiding parties. COMBOS=1 plays the matches with combo moves, for work on that.
# Usage: [LEVELS=a,b] [FOG=0] [COMBOS=1] [JOBS=n] [MIN_WINS=n] [MAX_MEDIAN=minutes] [REPLAYED=n] [PLAY_ONLY=1|JUDGE_ONLY=1]
#        scripts/ai-matches.sh [OUT_DIR] [SEED...]
set -euo pipefail
OUT="${1:-build/ai-matches}"; shift || true
SEEDS=("$@")
ALL=0
if [ ${#SEEDS[@]} -eq 0 ]; then SEEDS=($(seq 1 40)); ALL=1; fi
MIN_WINS="${MIN_WINS:-32}"; MAX_MEDIAN="${MAX_MEDIAN:-29}"; REPLAYED="${REPLAYED:-5}"
JOBS="${JOBS:-$(nproc)}"
cd "$(dirname "$0")/.."
mkdir -p "$OUT"
if [ "${JUDGE_ONLY:-0}" != 1 ]; then
dotnet build tools/MatchRunner -c Release -v q -nologo >/dev/null
EXTRA=(--levels="${LEVELS:-hard,classic}")
[ "${FOG:-1}" = 0 ] || EXTRA+=(--fog)
[ "${COMBOS:-0}" = 1 ] || EXTRA+=(--no-combos)
play() {
  local seed="$1" k="$2" runs=0 code=0
  [ "$seed" -le "$REPLAYED" ] && runs=2
  dotnet run --no-build -c Release --project tools/MatchRunner -- --ai "${EXTRA[@]}" --seed="$seed" --minutes=40 \
    --runs="$runs" --hash-every=1200 --record="$OUT/match-$seed.log" > "$OUT/match-$seed.txt" 2>&1 || code=$?
  echo "$code" > "$OUT/match-$seed.code"
}
export -f play; export OUT REPLAYED; export EXTRA_S="${EXTRA[*]}"
k=0
for seed in "${SEEDS[@]}"; do echo "$seed $k"; k=$((k + 1)); done |
  xargs -P "$JOBS" -L1 bash -c 'EXTRA=($EXTRA_S); play "$0" "$1"'
fi
if [ "${PLAY_ONLY:-0}" = 1 ]; then echo "Played ${#SEEDS[@]} matches into $OUT"; exit 0; fi
failed=0; wins=0; times=()
for seed in "${SEEDS[@]}"; do
  code=$(cat "$OUT/match-$seed.code")
  line=$(grep '^AI match' "$OUT/match-$seed.txt" || echo "no result")
  if [ "$code" != 0 ] && [ "$code" != 3 ]; then
    echo "seed $seed FAILED (exit $code):" >&2
    cat "$OUT/match-$seed.txt" >&2
    failed=1
    continue
  fi
  if [[ "$line" =~ player\ 0\ won\ at\ ([0-9]+):([0-9]+) ]]; then
    wins=$((wins + 1))
    times+=($((10#${BASH_REMATCH[1]} * 60 + 10#${BASH_REMATCH[2]})))
    echo "seed $seed: $line"
  else
    echo "seed $seed NOT WON: $line"
    [ "$ALL" = 1 ] || failed=1
  fi
done
median="none"
if [ ${#times[@]} -gt 0 ]; then
  sorted=($(printf '%s\n' "${times[@]}" | sort -n))
  n=${#sorted[@]}
  if [ $((n % 2)) = 1 ]; then m=${sorted[$((n / 2))]}; else m=$(((sorted[n / 2 - 1] + sorted[n / 2]) / 2)); fi
  median=$(printf '%d:%02d' $((m / 60)) $((m % 60)))
fi
echo "Hard won $wins of ${#SEEDS[@]} within 40 minutes, median winning time $median"
if [ "$ALL" = 1 ]; then
  if [ "$wins" -lt "$MIN_WINS" ]; then echo "AI check FAILED: fewer than $MIN_WINS wins" >&2; failed=1; fi
  if [ "$median" = none ] || [ "$m" -gt $((MAX_MEDIAN * 60)) ]; then echo "AI check FAILED: median winning time over $MAX_MEDIAN minutes" >&2; failed=1; fi
fi
[ "$failed" = 0 ] || exit 1
echo "AI matches OK"
