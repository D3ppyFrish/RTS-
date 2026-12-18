#!/usr/bin/env bash
# Spectators in a networked match (issue #409). The first game window hosts (--net-host) on a 256 by 256 map, seed 7;
# a second joins it as a player and the match starts by itself. Once it is under way a third window comes to watch
# (--net-watch): it is sent the match so far, plays it through to catch up, and then watches it live with no fog of
# war. Its Space calls no pause and the players never wait for it; when the host pauses, all three stop at the same
# tick with the same state hash. Saves PNGs to OUT_DIR and fails if the UI state is not as expected.
# Usage: scripts/ui-watch-screenshots.sh [OUT_DIR]
# CI: alone (several game windows that must keep time with each other)
set -euo pipefail
OUT="$(realpath -m "${1:-screenshots/ui}")"
mkdir -p "$OUT"
cd "$(dirname "$0")/.."
dotnet build game/Game.csproj -v q -nologo >/dev/null
[ -d game/.godot ] || godot --headless --path game --import >/dev/null 2>&1 || true

fail() { echo "UI watch test failed: $1" >&2; exit 1; }
field() { [[ "$1" =~ (^| )$2=([^ ]+) ]] && echo "${BASH_REMATCH[2]}"; }

PORT=$((20000 + RANDOM % 20000))
rm -f "$OUT/ui-watch-lobby.png" "$OUT/ui-watch-started.png" "$OUT/ui-watch-catching-up.png" "$OUT/ui-watch-live.png" \
  "$OUT/ui-watch-paused-host.png" "$OUT/ui-watch-paused-spectator.png"
HOST_STEPS="
wait 10
shot $OUT/ui-watch-lobby.png
waitmatch
ticks 200
shot $OUT/ui-watch-started.png
waitfile $OUT/ui-watch-live.png
ticks 60
key space
waitnet paused
wait 5
print
shot $OUT/ui-watch-paused-host.png
waitfile $OUT/ui-watch-paused-spectator.png
wait 3
key space
waitnet running
ticks 20
"
PLAYER_STEPS="
waitmatch
waitfile $OUT/ui-watch-paused-spectator.png
wait 3
print
waitnet running
ticks 20
"
WATCH_STEPS="
waitmatch
shot $OUT/ui-watch-catching-up.png
waitnet caughtup
key space
ticks 60
print
shot $OUT/ui-watch-live.png
waitnet paused
wait 5
print
shot $OUT/ui-watch-paused-spectator.png
"
ARGS=(--seed=7 --world=256x64x256 --automation=off)
run() { xvfb-run -a -s "-screen 0 1600x900x24" godot --path game --rendering-driver opengl3 -- "$@"; }
run --net-host --net-port="$PORT" "${ARGS[@]}" --input="$HOST_STEPS" >"$OUT/watch-host.log" 2>&1 &
host=$!
# The player joins once the host is listening (its lobby is up): a join that finds nobody there gives up at once.
for _ in $(seq 1 120); do [ -f "$OUT/ui-watch-lobby.png" ] && break; sleep 1; done
[ -f "$OUT/ui-watch-lobby.png" ] || { kill $host 2>/dev/null; grep -v ALSA "$OUT/watch-host.log" | tail -20 >&2; fail "the host's lobby never showed"; }
run --net-join="127.0.0.1:$PORT" "${ARGS[@]}" --input="$PLAYER_STEPS" >"$OUT/watch-player.log" 2>&1 &
player=$!
# The spectator comes once the match is under way.
for _ in $(seq 1 300); do [ -f "$OUT/ui-watch-started.png" ] && break; sleep 1; done
[ -f "$OUT/ui-watch-started.png" ] || { kill $host $player 2>/dev/null; for who in host player; do echo "--- $who" >&2; grep -v ALSA "$OUT/watch-$who.log" | tail -20 >&2; done; fail "the match never started"; }
run --net-watch="127.0.0.1:$PORT" "${ARGS[@]}" --input="$WATCH_STEPS" >"$OUT/watch-spectator.log" 2>&1 &
spectator=$!
wait $spectator || true
wait $player || true
wait $host || true

mapfile -t H < <(grep '^UI ' "$OUT/watch-host.log")
mapfile -t P < <(grep '^UI ' "$OUT/watch-player.log")
mapfile -t W < <(grep '^UI ' "$OUT/watch-spectator.log")
printf 'host:      %s\n' "${H[@]}" | cut -c1-80
printf 'player:    %s\n' "${P[@]}" | cut -c1-80
printf 'spectator: %s\n' "${W[@]}" | cut -c1-80
[ "${#H[@]}" = 1 ] || { tail -20 "$OUT/watch-host.log" >&2; fail "the host printed ${#H[@]} UI lines, not 1"; }
[ "${#P[@]}" = 1 ] || { tail -20 "$OUT/watch-player.log" >&2; fail "the player printed ${#P[@]} UI lines, not 1"; }
[ "${#W[@]}" = 2 ] || { tail -20 "$OUT/watch-spectator.log" >&2; fail "the spectator printed ${#W[@]} UI lines, not 2"; }
for line in "${W[@]}"; do
  [ "$(field "$line" net_watching)" = 1 ] || fail "the third window is not watching"
  [ "$(field "$line" net_catching_up)" = 0 ] || fail "the spectator did not catch up"
  [ "$(field "$line" net_pauses)" = 0 ] || fail "the spectator has pauses"
done
(( $(field "${W[0]}" net_peer) >= 64 )) || fail "the spectator took a player's peer number"
[ "$(field "${W[0]}" net_paused)" = 0 ] || fail "the spectator's Space paused the match"
for line in "${H[0]}" "${P[0]}"; do
  [ "$(field "$line" net_watching)" = 0 ] || fail "a player shows as watching"
done
for line in "${H[0]}" "${P[0]}" "${W[1]}"; do
  [ "$(field "$line" net_paused)" = 1 ] || fail "the host's pause did not stop every PC"
  [ "$(field "$line" net_desync)" = 0 ] || fail "the PCs fell out of sync"
done
[ "$(field "${H[0]}" tick)" = "$(field "${W[1]}" tick)" ] || fail "the pause stopped the host and the spectator at different ticks"
[ "$(field "${H[0]}" net_hash)" = "$(field "${W[1]}" net_hash)" ] || fail "paused at the same tick, the spectator's state differs"
[ "$(field "${P[0]}" net_hash)" = "$(field "${W[1]}" net_hash)" ] || fail "the player's and the spectator's states differ"
echo "UI watch test OK: the spectator came in late, caught up, and paused with the players at tick $(field "${H[0]}" tick) with hash $(field "${H[0]}" net_hash)"
