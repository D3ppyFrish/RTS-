#!/usr/bin/env bash
# Scripted-input screenshot test for how building looks (ConstructionRenderer.cs, BuildingDressing.Sites.cs): in
# test mode workers put up a barracks on open grass south-east of the town hall (scaffolding in the faction's style,
# a hoist lifting loads, each block set with a knock of dust, the scaffolding coming down at the end); then a house is
# upgraded (scaffolding round it rising with the work, a flare when it reaches its new tier) and a hurt storehouse
# repaired (blocks going back in). Saves PNGs to OUT_DIR and fails if the construction is not drawn.
# RECORD=1 also films it (OUT_DIR/construction.mp4); RTS_ARGS adds game arguments (--construction=off for the old look).
# Usage: [RECORD=1] scripts/ui-construction-screenshots.sh [OUT_DIR]
set -euo pipefail
OUT="$(realpath -m "${1:-screenshots/construction}")"
mkdir -p "$OUT"
cd "$(dirname "$0")/.."
dotnet build game/Game.csproj -v q -nologo >/dev/null
[ -d game/.godot ] || godot --headless --path game --import >/dev/null 2>&1 || true

fail() { echo "UI construction test failed: $1" >&2; exit 1; }
field() { [[ "$1" =~ (^| )$2=([^ ]+) ]] && echo "${BASH_REMATCH[2]}"; }

# Seed 1234: open grass south-east of the town hall at 152..176 x 393..412. The main scene (Settlers): three more
# workers put up a barracks (with the town's four walking over), then the house beside it is made a large house and
# the storehouse, knocked about, mended (both by every worker). FACTIONS="dwarves elves orcs" also has each of those put up a
# barracks, photographed halfway (its people's scaffolding) and as it finishes.
# A long wait to pass over in a film: "draw off" and "draw on" there, nothing otherwise.
skip() { if [ "${RECORD:-0}" = 1 ]; then echo "draw $1"; fi; }

main_steps() {
  cat <<STEPS
$(skip off)
wait 20
building house 167,395
building storehouse 167,404
spawn worker 160,402 3
key f1
ticks 2
camera 158,398 30 30 11
wait 5
$(skip on)
site barracks 155,395
key escape
ticks 60
print
shot $OUT/ui-construction-scaffold.png
ticks 30
shot $OUT/ui-construction-rising.png
untilbuilt
ticks 8
print
shot $OUT/ui-construction-finish.png
ticks 40
camera 168,397 -30 30 12
wait 3
upgrade 168,396
ticks 90
print
shot $OUT/ui-construction-upgrade.png
$(skip off)
untilbuilt upgrades
$(skip on)
ticks 10
print
shot $OUT/ui-construction-tier.png
ticks 40
damage 169,406 70 blow 175,412
camera 169,405 -30 30 10
wait 3
repair 169,406
ticks 40
print
shot $OUT/ui-construction-repair.png
$(skip off)
ticks 150
$(skip on)
ticks 10
print
quit
STEPS
}

faction_steps() {
  cat <<STEPS
$(skip off)
wait 20
spawn worker 158,402 4
key f1
ticks 2
camera 158,398 30 30 11
wait 5
$(skip on)
site barracks 155,395
key escape
ticks 70
print
shot $OUT/ui-construction-$1.png
untilbuilt
ticks 10
print
shot $OUT/ui-construction-$1-finish.png
ticks 40
quit
STEPS
}

run() { # $1 log name, $2 steps, rest: game args
  local name="$1" log="$OUT/$1.log" steps="$2"; shift 2
  local movie=() draw=()
  if [ "${RECORD:-0}" = 1 ]; then movie=(--write-movie "$OUT/$name.avi" --fixed-fps 30 --resolution 1280x720); draw=(--draw=all); fi
  xvfb-run -a -s "-screen 0 1280x720x24" \
    godot --path game --rendering-driver opengl3 "${movie[@]}" -- --test-mode --trees=1 --goods=900 --hud=off "${draw[@]}" ${RTS_ARGS:-} "$@" --input="$steps" 2>&1 \
    | grep -E "^(UI|Saved|Screenshot|Input script)" > "$log" || true
  grep -v '^UI' "$log" || true
  if [ "${RECORD:-0}" = 1 ] && [ -f "$OUT/$name.avi" ]; then
    ffmpeg -y -loglevel error -i "$OUT/$name.avi" -an -c:v libx264 -crf 22 -pix_fmt yuv420p "$OUT/$name.mp4"
    rm -f "$OUT/$name.avi"
  fi
}

run construction "$(main_steps)"
mapfile -t UI < <(grep '^UI ' "$OUT/construction.log")
[ "${#UI[@]}" -eq 6 ] || fail "expected 6 UI lines, got ${#UI[@]}"
if [ "$(field "${UI[0]}" construction)" = on ]; then
  [ "$(field "${UI[0]}" hoists)" -ge 1 ] || fail "no hoist by the site: ${UI[0]}"
  [ "$(field "${UI[0]}" blocks_set)" -ge 5 ] || fail "no blocks set in place: ${UI[0]}"
  [ "$(field "${UI[1]}" finishes)" -ge 1 ] && [ "$(field "${UI[1]}" scaffold_falls)" -ge 10 ] || fail "the scaffolding did not come down: ${UI[1]}"
  [ "$(field "${UI[2]}" upgrade_scaffolds)" -ge 1 ] || fail "no scaffolding round the upgrade: ${UI[2]}"
  [ "$(field "${UI[3]}" tier_flares)" -ge 1 ] || fail "no flare for the new tier: ${UI[3]}"
  [ "$(field "${UI[5]}" blocks_mended)" -ge 1 ] || fail "no blocks put back by the repair: ${UI[5]}"
fi
for F in ${FACTIONS:-}; do
  run "construction-$F" "$(faction_steps "$F")" --factions="$F"
done
echo "UI construction test passed"
