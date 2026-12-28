#!/usr/bin/env bash
# Screenshots of the weather and atmosphere (see game/scripts/Atmosphere.cs and Ambience.cs): the west start
# at noon in clear weather (a few fair-weather clouds drift over and their shadows cross the land), under a
# cloudy sky (more and greyer clouds), looking low toward the horizon in the late afternoon (the clouds in the
# sky, birds overhead), at dawn in fog (banks of mist rolling over the land), in the wind and rain (leaves blowing
# past), on a clear night, and in a gale from the north-west (streaks of wind racing over the land, the trees bent and
# clouds racing toward the south-east, the HUD saying where it blows from).
# Saves PNGs to OUT_DIR as clear.png, cloudy.png, horizon.png, fog.png, windy.png, night.png and gale.png, and fails if a
# screenshot is missing.
# Usage: scripts/ui-weather-screenshots.sh [OUT_DIR]
set -euo pipefail
OUT="$(realpath -m "${1:-screenshots/weather}")"
mkdir -p "$OUT"
cd "$(dirname "$0")/.."
dotnet build game/Game.csproj -v q -nologo >/dev/null
[ -d game/.godot ] || godot --headless --path game --import >/dev/null 2>&1 || true

fail() { echo "Weather test failed: $1" >&2; exit 1; }

LOG="$OUT/weather.log"
: > "$LOG"
run() {
  local name=$1 hour=$2; shift 2
  xvfb-run -a -s "-screen 0 1600x900x24" \
    timeout 600 godot --path game --rendering-driver opengl3 -- --seed=1234 --focus=start0 --houses=3 \
      --cam-yaw=45 --time-of-day="$hour" "$@" --input="
wait 20
shot $OUT/$name.png
" 2>&1 | grep -E "^(Saved|Input script)" | tee -a "$LOG"
}
run clear 13 --cam-pitch=50 --cam-distance=70
run cloudy 11 --weather=cloudy --cam-pitch=50 --cam-distance=70
run horizon 17 --cam-pitch=8 --cam-distance=40
run fog 7 --weather=fog --cam-pitch=35 --cam-distance=50
run windy 15 --weather=rain --cam-pitch=30 --cam-distance=25
run night 23 --cam-pitch=40 --cam-distance=45
run gale 14 --weather=gale --wind=7 --cam-pitch=32 --cam-distance=34
[ "$(grep -c '^Saved screenshot' "$LOG")" -eq 7 ] || fail "missing screenshots"
echo "Weather screenshots OK: $OUT"
