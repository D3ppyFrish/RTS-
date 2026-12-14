#!/usr/bin/env bash
# Two game windows play a networked match against each other on this PC (issue #382). The first hosts (--net-host)
# on a 256 by 256 map, seed 7; once its lobby is up the second joins it (--net-join), and the match starts by itself.
# The host pauses: both stop at the same tick with the same state hash, "Paused by player 0" on the client. The
# client ends the pause (anyone can), and both play on. Saves PNGs to OUT_DIR and fails if the UI state is not as
# expected.
# Usage: scripts/ui-net-screenshots.sh [OUT_DIR]
set -euo pipefail
OUT="$(realpath -m "${1:-screenshots/ui}")"
mkdir -p "$OUT"
cd "$(dirname "$0")/.."
dotnet build game/Game.csproj -v q -nologo >/dev/null
[ -d game/.godot ] || godot --headless --path game --import >/dev/null 2>&1 || true

fail() { echo "UI net test failed: $1" >&2; exit 1; }
field() { [[ "$1" =~ (^| )$2=([^ ]+) ]] && echo "${BASH_REMATCH[2]}"; }

PORT=$((20000 + RANDOM % 20000))
rm -f "$OUT/ui-net-lobby.png" "$OUT/ui-net-paused-host.png" "$OUT/ui-net-paused-client.png"
HOST_STEPS="
wait 10
shot $OUT/ui-net-lobby.png
waitmatch
ticks 200
key space
waitnet paused
wait 5
print
shot $OUT/ui-net-paused-host.png
waitnet running
ticks 60
print
"
CLIENT_STEPS="
waitmatch
waitnet paused
wait 5
print
shot $OUT/ui-net-paused-client.png
waitfile $OUT/ui-net-paused-host.png
wait 3
key space
ticks 60
print
"
ARGS=(--seed=7 --world=256x64x256 --automation=off)
xvfb-run -a -s "-screen 0 1600x900x24" godot --path game --rendering-driver opengl3 -- \
  --net-host --net-port="$PORT" "${ARGS[@]}" --input="$HOST_STEPS" >"$OUT/net-host.log" 2>&1 &
host=$!
for _ in $(seq 1 120); do [ -f "$OUT/ui-net-lobby.png" ] && break; sleep 1; done
[ -f "$OUT/ui-net-lobby.png" ] || { kill $host 2>/dev/null; cat "$OUT/net-host.log" >&2; fail "the host's lobby never showed"; }
xvfb-run -a -s "-screen 0 1600x900x24" godot --path game --rendering-driver opengl3 -- \
  --net-join="127.0.0.1:$PORT" "${ARGS[@]}" --input="$CLIENT_STEPS" >"$OUT/net-client.log" 2>&1 &
client=$!
wait $client || true
wait $host || true

mapfile -t H < <(grep '^UI ' "$OUT/net-host.log")
mapfile -t C < <(grep '^UI ' "$OUT/net-client.log")
printf 'host:   %s\n' "${H[@]}" | cut -c1-80
printf 'client: %s\n' "${C[@]}" | cut -c1-80
[ "${#H[@]}" = 2 ] || { tail -20 "$OUT/net-host.log" >&2; fail "the host printed ${#H[@]} UI lines, not 2"; }
[ "${#C[@]}" = 2 ] || { tail -20 "$OUT/net-client.log" >&2; fail "the client printed ${#C[@]} UI lines, not 2"; }
for line in "${H[0]}" "${C[0]}"; do
  echo "paused: tick=$(field "$line" tick) peer=$(field "$line" net_peer) paused=$(field "$line" net_paused) hash=$(field "$line" net_hash) desync=$(field "$line" net_desync)"
done
[ "$(field "${H[0]}" net_peer)" = 0 ] || fail "the host is not peer 0"
[ "$(field "${C[0]}" net_peer)" = 1 ] || fail "the client is not peer 1"
[ "$(field "${C[0]}" player)" = 1 ] || fail "the client does not play player 1"
[ "$(field "${H[0]}" net_paused)" = 1 ] || fail "the host's pause did not stop the host"
[ "$(field "${C[0]}" net_paused)" = 1 ] || fail "the host's pause did not stop the client"
[ "$(field "${H[0]}" tick)" = "$(field "${C[0]}" tick)" ] || fail "the pause stopped them at different ticks"
[ "$(field "${H[0]}" net_hash)" = "$(field "${C[0]}" net_hash)" ] || fail "paused at the same tick, their states differ"
[ "$(field "${H[0]}" net_pauses)" = 2 ] || fail "the host should have 2 pauses left"
for line in "${H[1]}" "${C[1]}"; do
  [ "$(field "$line" net_paused)" = 0 ] || fail "the client's Space did not end the pause"
  [ "$(field "$line" net_desync)" = 0 ] || fail "the PCs fell out of sync"
  (( $(field "$line" tick) > $(field "${H[0]}" tick) )) || fail "the match did not go on after the pause"
done
echo "UI net test OK: host and client paused at tick $(field "${H[0]}" tick) with hash $(field "${H[0]}" net_hash), then played on"
