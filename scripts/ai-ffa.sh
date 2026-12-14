#!/usr/bin/env bash
# Faction balance in free-for-alls (issue #324): computer players of one level, each a different faction, play
# a free-for-all on the default map with fog of war, at most MINUTES game minutes each (default 60). Match k
# (from 1) seats the factions rotated by k, so over as many matches as there are factions each faction plays
# every seat and meets every other. Prints each match's standings, then per faction: wins, how often it was
# the first side out, the earliest it went out, and how many times it was still in when time ran out.
# Usage: [LEVEL=hard] [PLAYERS=4] [MINUTES=60] [JOBS=n] [REPORT=1] scripts/ai-ffa.sh [MATCHES] [OUT_DIR]
#   (default: 8 matches, build/ai-ffa). REPORT=1 plays nothing and only reports on the matches already in OUT_DIR.
set -euo pipefail
N="${1:-8}"; OUT="${2:-build/ai-ffa}"
LEVEL="${LEVEL:-hard}"; PLAYERS="${PLAYERS:-4}"; MINUTES="${MINUTES:-60}"
cd "$(dirname "$0")/.."
mkdir -p "$OUT"
FACTIONS=($(grep -o '"id": *"[a-z_]*"' data/factions.json | sed 's/.*"\([a-z_]*\)"$/\1/'))
F=${#FACTIONS[@]}
JOBS="${JOBS:-$(nproc)}"
seats() {
  local k="$1" list=() i
  for ((i = 0; i < PLAYERS; i++)); do list+=("${FACTIONS[$(((k + i) % F))]}"); done
  local IFS=,; echo "${list[*]}"
}
run() {
  dotnet run --no-build -c Release --project tools/MatchRunner -- --ai --fog --levels="$LEVEL" --players="$PLAYERS" \
    --factions="$2" --seed="$1" --minutes="$MINUTES" --runs=1 --standings > "$OUT/ffa-$1.txt" 2>&1 || true
}
export -f run; export OUT LEVEL PLAYERS MINUTES
if [ "${REPORT:-0}" != 1 ]; then
  dotnet build tools/MatchRunner -c Release -v q -nologo >/dev/null
  for k in $(seq 1 "$N"); do echo "$k $(seats "$k")"; done | xargs -P "$JOBS" -L1 bash -c 'run "$0" "$1"'
fi
for k in $(seq 1 "$N"); do
  echo "match $k ($(seats "$k")): $(grep '^AI match' "$OUT/ffa-$k.txt" || echo 'no result')"
  grep '^standing' "$OUT/ffa-$k.txt" | sed 's/^/  /' || true
done
echo
echo "faction     played  wins  first-out  earliest-out  in-at-end"
for f in "${FACTIONS[@]}"; do
  played=0; wins=0; first=0; earliest=""; alive=0
  for k in $(seq 1 "$N"); do
    file="$OUT/ffa-$k.txt"
    line="$(grep -E "^standing p[0-9]+ $f " "$file" || true)"
    [ -n "$line" ] || continue
    played=$((played + 1))
    p="$(sed -E 's/^standing p([0-9]+).*/\1/' <<<"$line")"
    grep -q "^AI match.*player $p won" "$file" && wins=$((wins + 1))
    if [[ "$line" =~ out\ at\ ([0-9]+):([0-9]+) ]]; then
      secs=$((10#${BASH_REMATCH[1]} * 60 + 10#${BASH_REMATCH[2]}))
      [ -z "$earliest" ] || (( secs < earliest )) && earliest=$secs
      firstsecs="$(grep -oE 'out at [0-9]+:[0-9]+' "$file" | awk '{split($3,a,":"); print a[1]*60+a[2]}' | sort -n | head -1)"
      (( secs == firstsecs )) && first=$((first + 1))
    elif ! grep -q "^AI match.*player $p won" "$file"; then alive=$((alive + 1))
    fi
  done
  e="-"; [ -z "$earliest" ] || e="$((earliest / 60)):$(printf %02d $((earliest % 60)))"
  printf "%-11s %6d %5d %10d %13s %10d\n" "$f" "$played" "$wins" "$first" "$e" "$alive"
done
