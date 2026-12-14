#!/usr/bin/env bash
# Networked match check (issue #382): one MatchRunner hosts a match on localhost and others join it, each
# playing its own players' computer players in lockstep over TCP; every PC must end on the same state hash.
# Usage: scripts/net-match.sh [OUT_DIR] [PEERS] [extra MatchRunner args, such as --minutes=10 --levels=normal]
set -euo pipefail
OUT="${1:-build/net-match}"; shift || true
PEERS="${1:-2}"; shift || true
cd "$(dirname "$0")/.."
mkdir -p "$OUT"
dotnet build tools/MatchRunner -c Release -v q -nologo >/dev/null
RUN=(dotnet run --no-build -c Release --project tools/MatchRunner --)
PORT="${NET_PORT:-$((20000 + RANDOM % 20000))}"
"${RUN[@]}" --net-host="$PORT" --peers="$PEERS" "$@" >"$OUT/peer-0.txt" 2>&1 &
pids=($!)
for ((k = 1; k < PEERS; k++)); do
  "${RUN[@]}" --net-join="127.0.0.1:$PORT" --name="runner$k" "$@" >"$OUT/peer-$k.txt" 2>&1 &
  pids+=($!)
done
failed=0
for pid in "${pids[@]}"; do wait "$pid" || failed=1; done
cat "$OUT"/peer-*.txt
if [ "$failed" != 0 ]; then echo "A peer failed (see above)" >&2; exit 1; fi
hashes=$(grep -ho 'final hash [0-9A-F]*' "$OUT"/peer-*.txt | sort -u)
if [ "$(grep -c . <<<"$hashes")" != 1 ] || [ "$(grep -c 'final hash' "$OUT"/peer-*.txt | awk -F: '{s+=$2} END {print s}')" != "$PEERS" ]; then
  echo "DESYNC: the peers ended on different states:" >&2
  grep -h 'Net match' "$OUT"/peer-*.txt >&2
  exit 1
fi
echo "Net match OK: $PEERS peers ended on the same state ($hashes)"
