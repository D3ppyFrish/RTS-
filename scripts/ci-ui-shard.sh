#!/usr/bin/env bash
# Runs UI screenshot scripts one after another and says which failed, as a CI shard does (.github/workflows/ci.yml).
# Each script gets its own empty Godot user folder (saves, replays, maps, options), as it had when every script ran
# on a runner of its own, and a time limit, so one that hangs cannot take the others in its shard with it. A script
# that fails is run once more: if it passes the second time it is reported as flaky (a warning on the run and a
# line in the job summary) and the shard still passes; if it fails twice, or runs into the time limit, the shard
# fails. Every script runs, whatever the ones before it did. The first try's output of a script that was run again
# is kept beside it, as NAME-first-try.
# Usage: scripts/ci-ui-shard.sh OUT_DIR NAME...       run these scripts (NAME as in scripts/NAME.sh), each writing
#                                                    to OUT_DIR/NAME
#        scripts/ci-ui-shard.sh OUT_DIR --shard K/N   run shard K of N (K from 1): every scripts/ui-*.sh without a
#                                                    "# CI: skip" line, sorted by name and dealt round the N shards
#                                                    in turn, so each script is in exactly one shard
#        scripts/ci-ui-shard.sh --list K/N            only print the names in that shard
#   UI_SCRIPT_LIMIT   time limit for one try of one script, as timeout(1) takes it (default 90m)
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
if [ "$1" = --shard ]; then
  [ $# -eq 2 ] || { echo "usage: $0 OUT_DIR --shard K/N" >&2; exit 2; }
  names="$(shard "$2")" || exit 2
  # shellcheck disable=SC2086
  set -- $names
  echo "Shard $2: $# UI scripts"
fi
LIMIT="${UI_SCRIPT_LIMIT:-90m}"
TRIES="${UI_SCRIPT_TRIES:-2}"
SUMMARY="${GITHUB_STEP_SUMMARY:-/dev/null}"
USERS="$(mktemp -d "${RUNNER_TEMP:-${TMPDIR:-/tmp}}/ui-users.XXXXXX")"
trap 'rm -rf "$USERS"' EXIT

# One try of one script, in a fresh user folder. timeout(1) leads a process group of everything the script starts:
# the time limit ends them all, and so does the end of the try, so a game window left open by a script that failed
# cannot hold a port or the processor against the scripts after it.
try() {
  local name="$1" user="$USERS/$1-$2" pid code
  mkdir -p "$user/data" "$user/config"
  XDG_DATA_HOME="$user/data" XDG_CONFIG_HOME="$user/config" \
    timeout -k 30 "$LIMIT" bash "scripts/$name.sh" "$OUT/$name" &
  pid=$!
  wait "$pid"
  code=$?
  kill -KILL -- "-$pid" 2>/dev/null
  return "$code"
}

{
  echo "| UI script | Result | Time |"
  echo "| --- | --- | --- |"
} >> "$SUMMARY"
failed=()
flaky=()
for name in "$@"; do
  start=$(date +%s)
  result=passed
  for ((n = 1; n <= TRIES; n++)); do
    echo "::group::$name$([ "$n" -gt 1 ] && echo " (try $n)")"
    try "$name" "$n"
    code=$?
    echo "::endgroup::"
    if [ "$code" -eq 0 ]; then
      [ "$n" -gt 1 ] && { result="flaky: passed on try $n"; flaky+=("$name"); }
      break
    fi
    result=FAILED
    if [ "$code" -eq 124 ] || [ "$code" -eq 137 ]; then
      echo "$name ran into its time limit of $LIMIT; not running it again"
      break
    fi
    if [ "$n" -lt "$TRIES" ]; then
      echo "$name failed (exit code $code); running it once more"
      rm -rf "$OUT/$name-first-try"
      [ -d "$OUT/$name" ] && mv "$OUT/$name" "$OUT/$name-first-try"
    fi
  done
  [ "$result" = FAILED ] && failed+=("$name")
  took=$(( $(date +%s) - start ))
  echo "$name: $result in ${took}s"
  echo "| $name | $result | ${took}s |" >> "$SUMMARY"
done

for name in "${flaky[@]}"; do
  echo "::warning title=Flaky UI script::$name failed, then passed when run again. Its first try's output is in the screenshots artifact as $name-first-try."
done
for name in "${failed[@]}"; do
  echo "::error title=UI script failed::$name failed; its output is in the job log above."
done
echo "${#failed[@]} of $# UI scripts failed, ${#flaky[@]} passed only on a second try"
[ "${#failed[@]}" -eq 0 ]
