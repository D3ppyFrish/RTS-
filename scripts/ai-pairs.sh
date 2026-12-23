#!/usr/bin/env bash
# Faction balance head to head: every pair of factions plays 1v1 computer matches at one level on the default
# map with fog of war, at most MINUTES game minutes each (default 40). Each pair plays SEEDS seeds (default 2),
# and on each seed both ways round (each faction once at each start), so map luck and starting side cancel out.
# Prints each match, then a win table (row faction's wins against the column faction, out of the games they
# played) and each faction's total. A match nobody won by the time limit counts as half a win to each.
# Usage: [LEVEL=hard] [MINUTES=40] [FACTIONS=a,b,...] [JOBS=n] scripts/ai-pairs.sh [SEEDS] [OUT_DIR]
#   (default: 2 seeds, build/ai-pairs; FACTIONS defaults to every faction in data/factions.json)
set -euo pipefail
N="${1:-2}"; OUT="${2:-build/ai-pairs}"
LEVEL="${LEVEL:-hard}"; MINUTES="${MINUTES:-40}"
cd "$(dirname "$0")/.."
mkdir -p "$OUT"
dotnet build tools/MatchRunner -c Release -v q -nologo >/dev/null
if [ -n "${FACTIONS:-}" ]; then IFS=, read -r -a FS <<< "$FACTIONS"
else FS=($(grep -o '"id": *"[a-z_]*"' data/factions.json | sed 's/.*"\([a-z_]*\)"$/\1/')); fi
F=${#FS[@]}
JOBS="${JOBS:-$(nproc)}"
run() {
  local seed="$1" a="$2" b="$3" f="$OUT/$2-$3-$1.txt"
  [ -s "$f" ] && grep -q '^AI match' "$f" && return 0
  dotnet run --no-build -c Release --project tools/MatchRunner -- --ai --fog --levels="$LEVEL,$LEVEL" --factions="$a,$b" \
    --seed="$seed" --minutes="$MINUTES" --runs=0 --standings > "$f" 2>&1 || true
}
export -f run; export OUT LEVEL MINUTES
jobs=()
for seed in $(seq 1 "$N"); do
  for ((i = 0; i < F; i++)); do for ((j = i + 1; j < F; j++)); do
    jobs+=("$seed ${FS[i]} ${FS[j]}" "$seed ${FS[j]} ${FS[i]}")
  done; done
done
printf '%s\n' "${jobs[@]}" | xargs -P "$JOBS" -L1 bash -c 'run "$0" "$1" "$2"'
# Scores in tenths so a draw is 5.
declare -A score games total played
for job in "${jobs[@]}"; do
  read -r seed a b <<< "$job"
  line="$(grep '^AI match' "$OUT/$a-$b-$seed.txt" || echo 'no result')"
  echo "seed $seed $a (p0) vs $b (p1): $line"
  if [[ "$line" =~ player\ 0\ won ]]; then sa=10; elif [[ "$line" =~ player\ 1\ won ]]; then sa=0; else sa=5; fi
  sb=$((10 - sa))
  score[$a,$b]=$(( ${score[$a,$b]:-0} + sa )); score[$b,$a]=$(( ${score[$b,$a]:-0} + sb ))
  games[$a,$b]=$(( ${games[$a,$b]:-0} + 1 )); games[$b,$a]=$(( ${games[$b,$a]:-0} + 1 ))
  total[$a]=$(( ${total[$a]:-0} + sa )); total[$b]=$(( ${total[$b]:-0} + sb ))
  played[$a]=$(( ${played[$a]:-0} + 1 )); played[$b]=$(( ${played[$b]:-0} + 1 ))
done
tenths() { local v="$1"; if (( v % 10 )); then echo "$((v / 10)).5"; else echo "$((v / 10))"; fi; }
echo
printf '%-11s' "wins vs"; for b in "${FS[@]}"; do printf '%11s' "$b"; done; printf '%11s\n' "total"
for a in "${FS[@]}"; do
  printf '%-11s' "$a"
  for b in "${FS[@]}"; do
    if [ "$a" = "$b" ]; then printf '%11s' "-"; else printf '%11s' "$(tenths "${score[$a,$b]}")/${games[$a,$b]}"; fi
  done
  printf '%11s\n' "$(tenths "${total[$a]}")/${played[$a]}"
done
