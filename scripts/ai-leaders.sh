#!/usr/bin/env bash
# Leader against leader at one level (see "Leaders" in docs/rules.md): one match per seed on the default map from the
# usual start, with fog of war, at most 40 game minutes each. Leader A plays player 0 on odd seeds and player 1 on even
# seeds. A temperament should not make a level much stronger or weaker: a leader against a steady one (bram) at the same
# level should win about half. Prints each match and the tally.
# Usage: scripts/ai-leaders.sh [A] [B] [LEVEL] [SEEDS] [OUT_DIR]   (default: vessa bram hard 20 build/ai-leaders)
set -euo pipefail
A="${1:-vessa}"; B="${2:-bram}"; LEVEL="${3:-hard}"; N="${4:-20}"; OUT="${5:-build/ai-leaders/$A-$B-$LEVEL}"
cd "$(dirname "$0")/.."
mkdir -p "$OUT"
dotnet build tools/MatchRunner -c Release -v q -nologo >/dev/null
JOBS="${JOBS:-$(nproc)}"
run() {
  local seed="$1" leaders
  if (( seed % 2 )); then leaders="$A,$B"; else leaders="$B,$A"; fi
  dotnet run --no-build -c Release --project tools/MatchRunner -- --ai --fog --levels="$LEVEL,$LEVEL" --leaders="$leaders" \
    --seed="$seed" --minutes=40 --runs=1 > "$OUT/match-$seed.txt" 2>&1 || true
}
export -f run; export A B LEVEL OUT
seq 1 "$N" | xargs -P "$JOBS" -I{} bash -c 'run {}'
wins=0; losses=0; other=0
for seed in $(seq 1 "$N"); do
  line="$(grep '^AI match' "$OUT/match-$seed.txt" || echo "no result")"
  if (( seed % 2 )); then mine=0; else mine=1; fi
  if [[ "$line" =~ player\ ([0-9]+)\ won ]]; then
    if [ "${BASH_REMATCH[1]}" = "$mine" ]; then wins=$((wins + 1)); r="$A won"; else losses=$((losses + 1)); r="$B won"; fi
  else other=$((other + 1)); r="no winner"; fi
  echo "seed $seed ($A is player $mine): $r. $line"
done
echo "$A against $B at $LEVEL over $N seeds: $wins wins, $losses losses, $other without a winner"
