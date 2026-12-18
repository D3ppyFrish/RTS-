#!/usr/bin/env bash
# Two game windows play a networked match on a handmade map (issue #429). The match runner makes a small handmade
# map (two starts on a field with a lake and a wood between them) in the host's maps folder only; the host hosts it
# (--net-host --net-map=lake_field) and the client, whose maps folder is empty, joins. The host sends the map with the
# start: both play on it (192 by 192), the host pauses, both stop at the same tick with the same state hash, and the
# client has kept the map in its own maps folder. Saves PNGs to OUT_DIR and fails if the UI state is not as expected.
# Usage: scripts/ui-netmap-screenshots.sh [OUT_DIR]
# CI: alone (several game windows that must keep time with each other)
set -euo pipefail
OUT="$(realpath -m "${1:-screenshots/netmap}")"
mkdir -p "$OUT"
cd "$(dirname "$0")/.."
dotnet build game/Game.csproj -v q -nologo >/dev/null
[ -d game/.godot ] || godot --headless --path game --import >/dev/null 2>&1 || true

fail() { echo "UI net map test failed: $1" >&2; exit 1; }
field() { [[ "$1" =~ (^| )$2=([^ ]+) ]] && echo "${BASH_REMATCH[2]}"; }

rm -rf "$OUT/host-maps" "$OUT/client-maps"
mkdir -p "$OUT/client-maps"
rm -f "$OUT/ui-netmap-lobby.png" "$OUT/ui-netmap-host.png" "$OUT/ui-netmap-client.png"
dotnet run -c Release --project tools/MatchRunner -- --make-map="$OUT/host-maps/lake_field.rtsmap"

PORT=$((20000 + RANDOM % 20000))
HOST_STEPS="
wait 10
shot $OUT/ui-netmap-lobby.png
waitmatch
ticks 200
key space
waitnet paused
wait 5
print
shot $OUT/ui-netmap-host.png
waitfile $OUT/ui-netmap-client.png
wait 5
"
CLIENT_STEPS="
waitmatch
waitnet paused
wait 5
print
shot $OUT/ui-netmap-client.png
"
ARGS=(--seed=7 --automation=off)
xvfb-run -a -s "-screen 0 1600x900x24" godot --path game --rendering-driver opengl3 -- \
  --net-host --net-port="$PORT" --net-map=lake_field --maps="$OUT/host-maps" "${ARGS[@]}" --input="$HOST_STEPS" >"$OUT/net-host.log" 2>&1 &
host=$!
for _ in $(seq 1 120); do [ -f "$OUT/ui-netmap-lobby.png" ] && break; sleep 1; done
[ -f "$OUT/ui-netmap-lobby.png" ] || { kill $host 2>/dev/null; cat "$OUT/net-host.log" >&2; fail "the host's lobby never showed"; }
xvfb-run -a -s "-screen 0 1600x900x24" godot --path game --rendering-driver opengl3 -- \
  --net-join="127.0.0.1:$PORT" --maps="$OUT/client-maps" "${ARGS[@]}" --input="$CLIENT_STEPS" >"$OUT/net-client.log" 2>&1 &
client=$!
wait $client || true
wait $host || true

mapfile -t H < <(grep '^UI ' "$OUT/net-host.log")
mapfile -t C < <(grep '^UI ' "$OUT/net-client.log")
[ "${#H[@]}" = 1 ] || { tail -20 "$OUT/net-host.log" >&2; fail "the host printed ${#H[@]} UI lines, not 1"; }
[ "${#C[@]}" = 1 ] || { tail -20 "$OUT/net-client.log" >&2; fail "the client printed ${#C[@]} UI lines, not 1"; }
for line in "${H[0]}" "${C[0]}"; do
  echo "paused: world=$(field "$line" world) tick=$(field "$line" tick) peer=$(field "$line" net_peer) hash=$(field "$line" net_hash) desync=$(field "$line" net_desync)"
  [ "$(field "$line" world)" = 192x64x192 ] || fail "a PC is not on the handmade map: $(field "$line" world)"
  [ "$(field "$line" net_paused)" = 1 ] || fail "the host's pause did not stop a PC"
  [ "$(field "$line" net_desync)" = 0 ] || fail "the PCs fell out of sync"
done
[ "$(field "${C[0]}" net_peer)" = 1 ] || fail "the client is not peer 1"
[ "$(field "${H[0]}" tick)" = "$(field "${C[0]}" tick)" ] || fail "the pause stopped them at different ticks"
[ "$(field "${H[0]}" net_hash)" = "$(field "${C[0]}" net_hash)" ] || fail "paused at the same tick, their states differ"
grep -q "^Kept the host's map lake_field" "$OUT/net-client.log" || fail "the client did not keep the host's map"
[ -f "$OUT/client-maps/lake_field.rtsmap" ] || fail "the host's map is not in the client's maps folder"
echo "UI net map test OK: both played the host's handmade map, paused at tick $(field "${H[0]}" tick) with hash $(field "${H[0]}" net_hash), and the client kept the map"
