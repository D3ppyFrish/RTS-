#!/usr/bin/env bash
# A player drops out of a networked match and rejoins it (issue #400). The first game window hosts (--net-host) on a
# 256 by 256 map, seed 7; a second joins it and the match starts by itself. After a while the second window quits,
# as a crashed game or a lost connection would: the host plays on without waiting and shows the time the player has
# to rejoin. A third window joins the same host under the same name: it gets the match so far, plays it through to
# catch up, and plays on. The host then pauses, and both must stop at the same tick with the same state hash.
# The rejoined window stays until the host has printed its paused state: leaving sooner would make the host see the
# player as away again in that print.
# Saves PNGs to OUT_DIR and fails if the UI state is not as expected.
# Usage: scripts/ui-rejoin-screenshots.sh [OUT_DIR]
# CI: alone (several game windows that must keep time with each other)
set -euo pipefail
OUT="$(realpath -m "${1:-screenshots/ui}")"
mkdir -p "$OUT"
cd "$(dirname "$0")/.."
dotnet build game/Game.csproj -v q -nologo >/dev/null
[ -d game/.godot ] || godot --headless --path game --import >/dev/null 2>&1 || true

fail() { echo "UI rejoin test failed: $1" >&2; exit 1; }
field() { [[ "$1" =~ (^| )$2=([^ ]+) ]] && echo "${BASH_REMATCH[2]}"; }

PORT=$((20000 + RANDOM % 20000))
rm -f "$OUT/ui-rejoin-lobby.png" "$OUT/ui-rejoin-away.png" "$OUT/ui-rejoin-catching-up.png" \
  "$OUT/ui-rejoin-back-host.png" "$OUT/ui-rejoin-back-client.png"
HOST_STEPS="
wait 10
shot $OUT/ui-rejoin-lobby.png
waitmatch
waitnet away
print
ticks 100
wait 5
print
shot $OUT/ui-rejoin-away.png
waitnet back
ticks 60
key space
waitnet paused
wait 5
print
shot $OUT/ui-rejoin-back-host.png
waitfile $OUT/ui-rejoin-back-client.png
wait 3
key space
waitnet running
ticks 20
"
FIRST_STEPS="
waitmatch
ticks 300
print
quit
"
AGAIN_STEPS="
waitmatch
shot $OUT/ui-rejoin-catching-up.png
waitnet caughtup
print
waitnet paused
wait 5
print
shot $OUT/ui-rejoin-back-client.png
waitfile $OUT/ui-rejoin-back-host.png
"
ARGS=(--seed=7 --world=256x64x256 --automation=off)
run() { xvfb-run -a -s "-screen 0 1600x900x24" godot --path game --rendering-driver opengl3 -- "$@"; }
run --net-host --net-port="$PORT" "${ARGS[@]}" --input="$HOST_STEPS" >"$OUT/rejoin-host.log" 2>&1 &
host=$!
for _ in $(seq 1 120); do [ -f "$OUT/ui-rejoin-lobby.png" ] && break; sleep 1; done
[ -f "$OUT/ui-rejoin-lobby.png" ] || { kill $host 2>/dev/null; cat "$OUT/rejoin-host.log" >&2; fail "the host's lobby never showed"; }
run --net-join="127.0.0.1:$PORT" "${ARGS[@]}" --input="$FIRST_STEPS" >"$OUT/rejoin-first.log" 2>&1 || true
# The host plays on alone for a while (its away screenshot) before the player comes back.
for _ in $(seq 1 180); do [ -f "$OUT/ui-rejoin-away.png" ] && break; sleep 1; done
[ -f "$OUT/ui-rejoin-away.png" ] || { kill $host 2>/dev/null; tail -20 "$OUT/rejoin-host.log" >&2; fail "the host did not play on after the drop"; }
run --net-join="127.0.0.1:$PORT" "${ARGS[@]}" --input="$AGAIN_STEPS" >"$OUT/rejoin-again.log" 2>&1 &
again=$!
wait $again || true
wait $host || true

mapfile -t H < <(grep '^UI ' "$OUT/rejoin-host.log")
mapfile -t F < <(grep '^UI ' "$OUT/rejoin-first.log")
mapfile -t A < <(grep '^UI ' "$OUT/rejoin-again.log")
printf 'host:  %s\n' "${H[@]}" | cut -c1-80
printf 'first: %s\n' "${F[@]}" | cut -c1-80
printf 'again: %s\n' "${A[@]}" | cut -c1-80
[ "${#H[@]}" = 3 ] || { tail -20 "$OUT/rejoin-host.log" >&2; fail "the host printed ${#H[@]} UI lines, not 3"; }
[ "${#F[@]}" = 1 ] || { tail -20 "$OUT/rejoin-first.log" >&2; fail "the first client printed ${#F[@]} UI lines, not 1"; }
[ "${#A[@]}" = 2 ] || { tail -20 "$OUT/rejoin-again.log" >&2; fail "the rejoining client printed ${#A[@]} UI lines, not 2"; }
for line in "${H[0]}" "${H[1]}"; do
  [ "$(field "$line" net_away)" = 1 ] || fail "the host does not show the dropped player as away"
done
[ "$(field "${H[1]}" net_waiting)" = 0 ] || fail "the host waits for the dropped player"
(( $(field "${H[1]}" tick) >= $(field "${H[0]}" tick) + 100 )) || fail "the match did not go on without the dropped player"
[ "$(field "${A[0]}" net_peer)" = 1 ] || fail "the rejoining client did not get its old seat"
[ "$(field "${A[0]}" player)" = 1 ] || fail "the rejoining client does not play player 1"
[ "$(field "${A[0]}" net_catching_up)" = 0 ] || fail "the rejoining client did not catch up"
for line in "${H[2]}" "${A[1]}"; do
  [ "$(field "$line" net_paused)" = 1 ] || fail "the host's pause did not stop both"
  [ "$(field "$line" net_away)" = 0 ] || fail "a PC still shows the player as away"
  [ "$(field "$line" net_desync)" = 0 ] || fail "the PCs fell out of sync"
done
[ "$(field "${H[2]}" tick)" = "$(field "${A[1]}" tick)" ] || fail "the pause stopped them at different ticks"
[ "$(field "${H[2]}" net_hash)" = "$(field "${A[1]}" net_hash)" ] || fail "paused at the same tick, their states differ"
echo "UI rejoin test OK: the client dropped at tick $(field "${F[0]}" tick), rejoined, and paused with the host at tick $(field "${H[2]}" tick) with hash $(field "${H[2]}" net_hash)"
