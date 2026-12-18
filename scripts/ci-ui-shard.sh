#!/usr/bin/env bash
# Runs UI screenshot scripts and says which failed, as a CI shard does (.github/workflows/ci.yml).
# Each script gets its own empty Godot user folder (saves, replays, maps, options), as it had when every script ran
# on a runner of its own, and a time limit, so one that hangs cannot take the others in its shard with it. Up to
# UI_SCRIPT_JOBS scripts run at once; a script with a "# CI: alone" line (one that starts several game windows that
# must keep time with each other, say) runs after those, with nothing beside it. A script that fails is run once
# more, after all the others and alone: if it passes the second time it is reported as flaky (a warning on the run
# and a line in the job summary) and the shard still passes; if it fails twice, or runs into the time limit, the
# shard fails. Every script runs, whatever the others did. Each try's output is printed when the try ends and kept
# in OUT_DIR/logs; the pictures of a first try that failed are kept as OUT_DIR/NAME-first-try.
# The scripts keep only the lines of a game's output that they check, so a try that fails also leaves what there is
# to go on about the game itself: the last of what its game runs wrote to their error streams (a crash's last words),
# the end of the game's own log of its last run, and the machine's memory, printed after the try's output; the
# logs whole are kept in OUT_DIR/logs/NAME.N.game.
# Usage: scripts/ci-ui-shard.sh OUT_DIR NAME...       run these scripts (NAME as in scripts/NAME.sh), each writing
#                                                    to OUT_DIR/NAME
#        scripts/ci-ui-shard.sh OUT_DIR --shard K/N   run shard K of N (K from 1): every scripts/ui-*.sh without a
#                                                    "# CI: skip" line, sorted by name and dealt round the N shards
#                                                    in turn, so each script is in exactly one shard
#        scripts/ci-ui-shard.sh --list K/N            only print the names in that shard
#   UI_SCRIPT_JOBS    scripts run at once (default 1; CI runs 3 on its 4 processors)
#   UI_SCRIPT_LIMIT   time limit for one try of one script, as timeout(1) takes it (default 30m)
#   UI_SCRIPT_TRIES   tries a script gets (default 2)
set -uo pipefail
cd "$(dirname "$0")/.." || exit 2

# The names in shard K of N, for "K/N".
shard() {
  local k="${1%/*}" n="${1#*/}"
  [[ "$k" =~ ^[0-9]+$ && "$n" =~ ^[0-9]+$ ]] && [ "$k" -ge 1 ] && [ "$k" -le "$n" ] || { echo "not a shard: $1" >&2; exit 2; }
  grep -L '^# CI: skip' scripts/ui-*.sh | sed 's|^scripts/||; s|\.sh$||' | sort | awk -v n="$n" -v k="$k" 'NR % n == k % n'
}

if [ "${1:-}" = --list ] && [ $# -eq 2 ]; then
  shard "$2"
  exit
fi
[ $# -ge 2 ] || { echo "usage: $0 OUT_DIR NAME... | OUT_DIR --shard K/N | --list K/N" >&2; exit 2; }
OUT="$(realpath -m "$1")"; shift
JOBS="${UI_SCRIPT_JOBS:-1}"
if [ "$1" = --shard ]; then
  [ $# -eq 2 ] || { echo "usage: $0 OUT_DIR --shard K/N" >&2; exit 2; }
  which="$2"
  names="$(shard "$which")" || exit 2
  # shellcheck disable=SC2086
  set -- $names
  echo "Shard $which: $# UI scripts, $JOBS at once"
fi
LIMIT="${UI_SCRIPT_LIMIT:-30m}"
TRIES="${UI_SCRIPT_TRIES:-2}"
[[ "$JOBS" =~ ^[1-9][0-9]*$ && "$TRIES" =~ ^[1-9][0-9]*$ ]] || { echo "UI_SCRIPT_JOBS and UI_SCRIPT_TRIES must be 1 or more" >&2; exit 2; }
for name in "$@"; do
  [ -f "scripts/$name.sh" ] || { echo "no such script: scripts/$name.sh" >&2; exit 2; }
done
SUMMARY="${GITHUB_STEP_SUMMARY:-/dev/null}"
LOGS="$OUT/logs"
mkdir -p "$LOGS"
USERS="$(mktemp -d "${RUNNER_TEMP:-${TMPDIR:-/tmp}}/ui-users.XXXXXX")"
trap 'rm -rf "$USERS"' EXIT

# A godot in front of the real one on the PATH: the same program (same process, same exit code), with what it
# writes to its error stream also added to the file a try names in UI_GAME_ERRORS.
GODOT="$(command -v godot || true)"
if [ -n "$GODOT" ]; then
  mkdir -p "$USERS/bin"
  {
    echo '#!/usr/bin/env bash'
    echo "exec \"$GODOT\" \"\$@\" 2> >(tee -a \"\${UI_GAME_ERRORS:-/dev/null}\" >&2)"
  } > "$USERS/bin/godot"
  chmod +x "$USERS/bin/godot"
  PATH="$USERS/bin:$PATH"
fi

# What a failed try leaves to go on, for the end of its output: see the top of this file.
autopsy() {
  local name="$1" n="$2" user="$3" code="$4" keep="$LOGS/$1.$2.game" last
  echo "--- $name ended with exit code $code. The last of what its game runs wrote to their error streams:"
  if [ -s "$user/errors.log" ]; then grep -av '^ALSA lib' "$user/errors.log" | tail -n 60 | cut -c1-600; else echo "(nothing)"; fi
  mkdir -p "$keep"
  [ -f "$user/errors.log" ] && cp -p "$user/errors.log" "$keep/"
  find "$user/data" -path '*/logs/*.log' -exec cp -p -t "$keep" {} + 2>/dev/null
  last="$(ls -t "$keep"/godot*.log 2>/dev/null | head -n 1)"
  if [ -n "$last" ]; then
    echo "--- The end of the game's own log of its last run (every run's: logs/$name.$n.game in the screenshots artifact):"
    tail -n 30 "$last" | cut -c1-600
  fi
  echo "--- Memory in MB, and the kernel on memory and crashes:"
  free -m 2>/dev/null | sed -n '1,3p'
  { dmesg 2>/dev/null || sudo -n dmesg 2>/dev/null; } | grep -iE 'out of memory|oom-kill|killed process|segfault|general protection' | tail -n 5
  return 0
}

# One try of one script, in a fresh user folder, its output in LOGS/NAME.N.log and its exit code in LOGS/NAME.N.code.
# timeout(1) leads a process group of everything the script starts: the time limit ends them all, and so does the
# end of the try, so a game window left open by a script that failed cannot hold a port or the processor against
# the scripts after it.
try() {
  local name="$1" n="$2" user="$USERS/$1-$2" pid code start=$SECONDS
  mkdir -p "$user/data" "$user/config"
  XDG_DATA_HOME="$user/data" XDG_CONFIG_HOME="$user/config" UI_GAME_ERRORS="$user/errors.log" \
    timeout -k 30 "$LIMIT" bash "scripts/$name.sh" "$OUT/$name" > "$LOGS/$name.$n.log" 2>&1 &
  pid=$!
  wait "$pid"
  code=$?
  kill -KILL -- "-$pid" 2>/dev/null
  [ "$code" -eq 0 ] || autopsy "$name" "$n" "$user" "$code" >> "$LOGS/$name.$n.log" 2>&1
  echo "$code $((SECONDS - start))" > "$LOGS/$name.$n.code"
}

declare -A result took first
again=()
# Prints a finished try and notes how it went.
finish() {
  local name="$1" n="$2" code=1 secs=0
  [ -f "$LOGS/$name.$n.code" ] && read -r code secs < "$LOGS/$name.$n.code"
  rm -f "$LOGS/$name.$n.code"
  touch "$LOGS/$name.$n.log"
  took[$name]=$(( ${took[$name]:-0} + secs ))
  echo "::group::$name$([ "$n" -gt 1 ] && echo " (try $n)")"
  cat "$LOGS/$name.$n.log"
  echo "::endgroup::"
  if [ "$code" -eq 0 ]; then
    result[$name]=passed
    [ "$n" -gt 1 ] && result[$name]="flaky: passed on try $n (the first ended with exit code ${first[$name]:-?})"
  elif [ "$code" -eq 124 ] || [ "$code" -eq 137 ]; then
    result[$name]=FAILED
    echo "$name ran into its time limit of $LIMIT; not running it again"
  elif [ "$n" -lt "$TRIES" ]; then
    result[$name]=again
    first[$name]=$code
    again+=("$name")
    echo "$name failed (exit code $code) in ${secs}s; it will be run once more after the others"
    rm -rf "$OUT/$name-first-try"
    [ -d "$OUT/$name" ] && mv "$OUT/$name" "$OUT/$name-first-try"
    return
  else
    result[$name]=FAILED
  fi
  echo "$name: ${result[$name]} in ${took[$name]}s$([ "$n" -gt 1 ] && echo " over its $n tries")"
}

# Waits for one of the tries running to end, and prints it (and any other that has ended).
running=()
reap() {
  local n="$1" k code
  local -a left=()
  wait -n
  code=$?
  for k in "${running[@]}"; do
    if [ -f "$LOGS/$k.$n.code" ]; then finish "$k" "$n"; else left+=("$k"); fi
  done
  # Nothing is running and nothing finished: the tries were killed from outside. They count as failed.
  if [ "$code" -eq 127 ] && [ "${#left[@]}" -eq "${#running[@]}" ]; then
    for k in "${left[@]}"; do finish "$k" "$n"; done
    left=()
  fi
  running=("${left[@]}")
}

# Runs a try of each script named, up to $1 of them at once.
run() {
  local jobs="$1" n="$2" name; shift 2
  for name in "$@"; do
    while [ "${#running[@]}" -ge "$jobs" ]; do reap "$n"; done
    try "$name" "$n" &
    running+=("$name")
  done
  while [ "${#running[@]}" -gt 0 ]; do reap "$n"; done
}

together=()
alone=()
for name in "$@"; do
  if grep -q '^# CI: alone' "scripts/$name.sh"; then alone+=("$name"); else together+=("$name"); fi
done
[ "${#together[@]}" -eq 0 ] || run "$JOBS" 1 "${together[@]}"
[ "${#alone[@]}" -eq 0 ] || run 1 1 "${alone[@]}"
for ((n = 2; n <= TRIES && ${#again[@]} > 0; n++)); do
  retry=("${again[@]}")
  again=()
  run 1 "$n" "${retry[@]}"
done

{
  echo "| UI script | Result | Time |"
  echo "| --- | --- | --- |"
} >> "$SUMMARY"
failed=0
flaky=0
for name in "$@"; do
  echo "| $name | ${result[$name]} | ${took[$name]}s |" >> "$SUMMARY"
  case "${result[$name]}" in
    flaky*)
      flaky=$((flaky + 1))
      echo "::warning title=Flaky UI script::$name failed (exit code ${first[$name]:-?}), then passed when run again. Its first try's output, with what the game last wrote, is in this job's log and in the screenshots artifact: logs/$name.1.log, logs/$name.1.game and $name-first-try."
      ;;
    FAILED)
      failed=$((failed + 1))
      echo "::error title=UI script failed::$name failed; its output is in the job log above."
      ;;
  esac
done
echo "$failed of $# UI scripts failed, $flaky passed only on a second try"
[ "$failed" -eq 0 ]
