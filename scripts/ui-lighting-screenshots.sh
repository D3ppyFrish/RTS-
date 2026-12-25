#!/usr/bin/env bash
# Screenshots of the lighting on the full renderer (Forward+, the one the game is played on; the other screenshot
# scripts use the compatibility renderer, which draws Low whatever is picked): see game/scripts/WorldLighting.cs
# and its Quality, Sky and Traced parts. The west start with a few houses and torches, at each Lighting quality
# of the Options panel in turn:
#   dawn    looking low toward the rising sun: its shafts in the haze, the mist in the hollows
#   noon    from the usual height: bounced light, shade under the trees that the sky does not reach
#   dusk    the lit windows and torches in the last of the light
#   night   moonlight, the glow of the town in the haze
# and, at High:
#   torchlight.png   the town's torches, campfire and door lanterns by night, from close: the soldiers and the
#                    torch posts throw shadows away from each flame (WorldLighting.Lamps.cs; the run fails if no
#                    lamp casts a shadow)
#   lightning.png    a flash of lightning held in a storm at night: stark, cold, every tree's shadow with it
#   lava.png         the lava field by night, its glow on the rock round it
#   water-shore.png  the sea shore by the town from the usual height: the water clear and green over the shallows,
#                    the sun's ripples of light on the sand under it, dark blue over the deep, foam along a
#                    shoreline that follows the land (TerrainMaterials' water, LowPolyMesher.BuildWater)
#   water-low.png    the same shore from low over the sea
#   water-dusk.png   out over the sea toward the setting sun: the sky and the sun's glitter in it
#   water-swamp.png  the swamp's channels on the east coast: the trees mirrored in the water (the run fails if
#                    the water mirrors no land at High)
#   grade-dusk.png, grade-night.png   the town toward the sea at dusk and from above by night, graded
#                    (WorldLighting.Grade.cs), each beside the picture as the renderer leaves it
#                    (grade-dusk-off.png, grade-night-off.png); at dusk the sea runs on past the map's edge to
#                    the horizon (OuterSea.cs). The run fails if the picture is not graded or there is no sea
#                    beyond the edge
#   storm.png        a storm at noon: dark, the rain a grey veil, the windows lit
#   sea-night.png    out over the sea toward the moon: a broad, soft path of light on the water
#   close.png        the camera brought in close to the town at noon: the far woods softly out of focus
#                    (WorldLighting.Focus.cs), beside the same picture all sharp (close-sharp.png). The run fails if
#                    there is no soft focus that close
#   a stone wall put up beside the town in test mode, before and after: the traced light draws its field of the
#   land afresh, so the wall shades the ground beside it (wall-before.png, wall-after.png, and wall-field.png,
#   the engine's picture of that field; the run fails if the field was not drawn afresh).
# Saves PNGs to OUT_DIR as TIME-QUALITY.png (dawn-low.png, dawn-medium.png, dawn-high.png, ...) and fails if a
# screenshot is missing. QUALITIES picks the qualities ("low high" by default; "low medium high ultra" for all),
# RES the picture size (1280x720).
# Needs a Vulkan driver. Without a graphics card, a software one does (slowly, a second or more a frame):
# Mesa's lavapipe, found by itself in /opt/lavapipe or through VK_ICD_FILENAMES.
# Usage: scripts/ui-lighting-screenshots.sh [OUT_DIR]
# CI: skip (CI's machines have no Vulkan driver; run by hand when the lighting changes)
set -euo pipefail
OUT="$(realpath -m "${1:-screenshots/lighting}")"
mkdir -p "$OUT"
cd "$(dirname "$0")/.."
dotnet build game/Game.csproj -v q -nologo >/dev/null
[ -d game/.godot ] || godot --headless --path game --import >/dev/null 2>&1 || true
if [ -z "${VK_ICD_FILENAMES:-}" ] && [ -f /opt/lavapipe/lvp_icd.json ]; then export VK_ICD_FILENAMES=/opt/lavapipe/lvp_icd.json; fi
# Mesa keeps the shaders a software driver compiles on disk, as machine code for the CPU they were compiled on.
# Kept apart by CPU model here: a machine whose disk moved to another host crashes on the last one's otherwise
# ("Illegal instruction" as the game starts).
if [ -z "${MESA_SHADER_CACHE_DIR:-}" ] && [ -r /proc/cpuinfo ]; then
  cpu="$(awk -F': ' '/^cpu family|^model\t|^stepping/ {printf "%s-", $2} /^$/ {exit}' /proc/cpuinfo)"
  export MESA_SHADER_CACHE_DIR="${XDG_CACHE_HOME:-$HOME/.cache}/mesa_shader_cache_${cpu%-}"
  mkdir -p "$MESA_SHADER_CACHE_DIR"
fi

fail() { echo "Lighting test failed: $1" >&2; exit 1; }
field() { [[ "$1" =~ (^| )$2=([^ ]+) ]] && echo "${BASH_REMATCH[2]}"; }

QUALITIES="${QUALITIES:-low high}"
RES="${RES:-1280x720}"
LOG="$OUT/lighting.log"
: > "$LOG"
game() {
  xvfb-run -a -s "-screen 0 1600x900x24" \
    timeout 3000 godot --path game --rendering-driver vulkan --resolution "$RES" -- --seed=1234 --focus=start0 \
      --houses=6 --lights=8 --hud=off --draw=all "$@" 2>&1 | grep -E "^(UI|Saved|Input script)" | tee -a "$LOG" | grep -v "^UI" || true
}

# Each time of day at each quality, in one run: the light is given time to gather after every change.
steps=""
count=0
for q in $QUALITIES; do
  steps+="lighting $q
hour 6.6
camera start0 60 16 34
wait 30
shot $OUT/dawn-$q.png
hour 13
camera start0 45 48 60
wait 24
shot $OUT/noon-$q.png
hour 18.6
camera start0 60 16 34
wait 24
shot $OUT/dusk-$q.png
hour 22.5
camera start0 45 40 45
wait 24
shot $OUT/night-$q.png
"
  count=$((count + 4))
done
game --time-of-day=6.6 --input="$steps"

# Lamplight by night (the match's clock stays at noon, only the look is night's): the campfire --lights puts south
# of the town hall from close, a held flash of lightning, the lava field.
game --lighting=high --input="
hour 23
camera 133,393 30 35 7
wait 30
print
shot $OUT/torchlight.png
sky storm
camera start0 45 35 30
wait 20
flash 1
wait 3
shot $OUT/lightning.png
flash off
sky off
camera lava 30 28 16
wait 30
shot $OUT/lava.png
"
LAMPS="$(grep '^UI' "$LOG" | tail -1)"
[ "$(field "$LAMPS" lamp_shadows)" -gt 0 ] || fail "no lamp casts a shadow: lamps=$(field "$LAMPS" lamps) lamp_shadows=$(field "$LAMPS" lamp_shadows)"

# The water: the sea shore by the town, the sea toward the setting sun, the swamp's channels under its trees.
game --lighting=high --input="
hour 13
camera 97,377 45 45 36
wait 40
print
shot $OUT/water-shore.png
camera 100,384 100 18 24
wait 12
shot $OUT/water-low.png
hour 19.7
camera 36,384 323 16 30
wait 24
shot $OUT/water-dusk.png
hour 13
camera 408,266 24 26 30
wait 150
shot $OUT/water-swamp.png
"
WATER="$(grep '^UI' "$LOG" | tail -1)"
[ "$(field "$WATER" water_mirror)" -gt 0 ] || fail "the water mirrors no land: ${WATER:0:200}"

# The grade: the town at dusk and by night, as the renderer leaves the picture and graded; a storm at noon.
game --lighting=high --input="
hour 19.6
camera start0 315 18 32
grade off
wait 40
shot $OUT/grade-dusk-off.png
grade on
wait 3
print
shot $OUT/grade-dusk.png
hour 23
camera start0 45 30 28
grade off
wait 30
shot $OUT/grade-night-off.png
grade on
wait 3
shot $OUT/grade-night.png
hour 13
sky storm
wait 30
shot $OUT/storm.png
"
GRADE="$(grep '^UI' "$LOG" | tail -1)"
[ "$(field "$GRADE" grade)" = on ] || fail "the picture is not graded: ${GRADE:0:200}"
[ "$(field "$GRADE" grade_writes)" -gt 0 ] || fail "the grade's table was never written"
[[ "$(field "$GRADE" outer_sea)" =~ ^[0-9]+$ ]] || fail "no sea beyond the map's edge: outer_sea=$(field "$GRADE" outer_sea)"

# Moonlight on the sea, and soft focus up close: the camera in among the houses, the far woods sharp and then soft.
game --lighting=high --input="
hour 23
camera 36,384 323 16 30
wait 40
shot $OUT/sea-night.png
hour 12
camera start0 45 16 12
softfocus off
wait 30
shot $OUT/close-sharp.png
softfocus on
wait 3
print
shot $OUT/close.png
"
FOCUS="$(grep '^UI' "$LOG" | tail -1)"
[ "$(field "$FOCUS" soft_focus)" = 1.00 ] || fail "no soft focus with the camera in close: soft_focus=$(field "$FOCUS" soft_focus)"
[ "$(field "$FOCUS" sea_marked)" = 1 ] || fail "the sea's surface is not marked for the soft focus: sea_marked=$(field "$FOCUS" sea_marked)"
[[ "$(field "$FOCUS" outer_bed)" =~ ^[0-9]+$ ]] || fail "no bed under the sea beyond the map's edge: outer_bed=$(field "$FOCUS" outer_bed)"

# A wall going up: the traced light follows it.
game --time-of-day=15 --lighting=high --test-mode --cam-yaw=45 --cam-pitch=35 --cam-distance=30 --input="
key f1
wait 30
shot $OUT/wall-before.png
blocks 140,g+1,376 143,g+12,394 Stone
wait 16
shot $OUT/wall-after.png
print
debugdraw Sdfgi
wait 3
shot $OUT/wall-field.png
"
WALL="$(grep '^UI' "$LOG" | tail -1)"
[ "$(field "$WALL" trace_refreshes)" -gt 0 ] || fail "the traced light did not draw its field afresh for the wall"
[ "$(grep -c '^Saved screenshot' "$LOG")" -eq $((count + 18)) ] || fail "missing screenshots"
! grep -q '^Input script:' "$LOG" || fail "a step went wrong: $(grep '^Input script:' "$LOG" | head -1)"
echo "Lighting screenshots OK: $OUT"
