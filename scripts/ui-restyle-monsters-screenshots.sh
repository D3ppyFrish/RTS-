#!/usr/bin/env bash
# Look check for the restyled monsters (issue #303): every monster but Sawyer's stone giant, sculpted at the Meshy
# models' scale (scripts/restyle/monsters.py), in rows south of the west start, shot close up: the beasts first (wolf,
# boar, deer, shade stalker, blight hound, cave crawler, giant hornet, giant spider), then the big ones (giant crab, bog
# horror, blight brute, cave wyrm, blight horror, dusk warden) spaced out in a second run.
# Usage: scripts/ui-restyle-monsters-screenshots.sh [OUT_DIR]
# CI: skip (close-up look check, run by hand when the looks change)
set -euo pipefail
OUT="$(realpath -m "${1:-screenshots/restyle-monsters}")"
mkdir -p "$OUT"
cd "$(dirname "$0")/.."
dotnet build game/Game.csproj -v q -nologo >/dev/null
[ -d game/.godot ] || godot --headless --path game --import >/dev/null 2>&1 || true

fail() { echo "UI restyle test failed: $1" >&2; exit 1; }

# run NAME UNITS COUNT STEPS: one lineup of UNITS (player 0, seed 1234, focus 114,276: the row at z=267)
run() {
  local name=$1 units=$2 count=$3 steps=$4
  local log="$OUT/ui-restyle-$name.log"
  xvfb-run -a -s "-screen 0 1600x900x24" \
    godot --path game --rendering-driver opengl3 -- --world=512x64x512 --factions=settlers,orcs --lineup --lineup-units=$units \
    --focus=114,276 --input="$steps" 2>&1 | grep -E "^(Saved|Screenshot|Input script|Lineup)" | tee "$log"
  ! grep -q '^Input script' "$log" || fail "a scripted step failed: $(grep '^Input script' "$log")"
  ! grep -q '^Lineup: no room for settlers' "$log" || fail "a monster has no place: $(grep '^Lineup: no room' "$log")"
  grep -q "^Lineup: $count Settlers" "$log" || fail "expected $count monster types in the $name row"
}

# The beasts: 8 types at x=102..123, every third column.
run beasts wolf,boar,deer,shade_stalker,blight_hound,cave_crawler,giant_hornet,giant_spider 8 "
wait 20
camera 105,267 0 18 8
wait 5
shot $OUT/restyle-monsters-beasts-1.png
camera 117,267 0 18 8
wait 5
shot $OUT/restyle-monsters-beasts-2.png
camera 112,265 0 26 16
wait 5
shot $OUT/restyle-monsters-beasts-row.png
"

# The big ones: 6 types at x=105..120; each is shot on its own and then the row from further off.
run big giant_crab,bog_horror,blight_brute,cave_wyrm,blight_horror,dusk_warden 6 "
wait 20
camera 107,286 180 18 13
wait 5
shot $OUT/restyle-monsters-big-1.png
camera 117,286 180 18 13
wait 5
shot $OUT/restyle-monsters-big-2.png
camera 112,288 180 22 22
wait 5
shot $OUT/restyle-monsters-big-row.png
"
