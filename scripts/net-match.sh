#!/usr/bin/env bash
# Networked match check (issue #382): one MatchRunner hosts a match on localhost and others join it, each
# playing its own players' computer players in lockstep over TCP; every PC must end on the same state hash.
# NET_WATCHERS=N adds N spectators (issue #409), each coming once the match is under way and catching up; they must
# end on the same state hash too.
# Usage: scripts/net-match.sh [OUT_DIR] [PEERS] [extra MatchRunner args, such as --minutes=10 --levels=normal]
set -euo pipefail
OUT="${1:-build/net-match}"; shift || true
PEERS="${1:-2}"; shift || true
cd "$(dirname "$0")/.."
mkdir -p "$OUT"
dotnet build tools/MatchRunner -c Release -v q -nologo >/dev/null
RUN=(dotnet run --no-build -c Release --project tools/MatchRunner --)
# The host takes any free port (NET_PORT picks one) and the others join once it says which: a port picked at random
# here was now and then still taken ("Address already in use"), and the joiners then failed with "Connection refused".
: >"$OUT/peer-0.txt"
"${RUN[@]}" --net-host="${NET_PORT:-0}" --peers="$PEERS" "$@" >"$OUT/peer-0.txt" 2>&1 &
pids=($!)
PORT=""
for ((t = 0; t < 600; t++)); do
  PORT="$(sed -n 's/^Hosting on port \([0-9]*\).*/\1/p' "$OUT/peer-0.txt")"
  [ -z "$PORT" ] || break
  kill -0 "${pids[0]}" 2>/dev/null || break
  sleep 0.1
done
if [ -z "$PORT" ]; then
  cat "$OUT/peer-0.txt"
  echo "The host never started listening (see above)" >&2
  kill "${pids[0]}" 2>/dev/null || true
  exit 1
fi
for ((k = 1; k < PEERS; k++)); do
  "${RUN[@]}" --net-join="127.0.0.1:$PORT" --name="runner$k" "$@" >"$OUT/peer-$k.txt" 2>&1 &
  pids+=($!)
done
WATCHERS="${NET_WATCHERS:-0}"
for ((k = 0; k < WATCHERS; k++)); do
  "${RUN[@]}" --net-watch="127.0.0.1:$PORT" --watch-after=$((5 + 3 * k)) --name="watcher$k" "$@" >"$OUT/watcher-$k.txt" 2>&1 &
  pids+=($!)
done
failed=0
for pid in "${pids[@]}"; do wait "$pid" || failed=1; done
cat "$OUT"/peer-*.txt
[ "$WATCHERS" = 0 ] || cat "$OUT"/watcher-*.txt
if [ "$failed" != 0 ]; then echo "A peer failed (see above)" >&2; exit 1; fi
files=("$OUT"/peer-*.txt)
for ((k = 0; k < WATCHERS; k++)); do files+=("$OUT/watcher-$k.txt"); done
hashes=$(grep -ho 'final hash [0-9A-F]*' "${files[@]}" | sort -u)
if [ "$(grep -c . <<<"$hashes")" != 1 ] || [ "$(grep -c 'final hash' "${files[@]}" | awk -F: '{s+=$2} END {print s}')" != "$((PEERS + WATCHERS))" ]; then
  echo "DESYNC: the peers ended on different states:" >&2
  grep -h 'Net match' "${files[@]}" >&2
  exit 1
fi
echo "Net match OK: $PEERS peers and $WATCHERS spectators ended on the same state ($hashes)"
