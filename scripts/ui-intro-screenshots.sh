#!/usr/bin/env bash
# Scripted-input screenshot test for the intro film (issue #757; core: src/Sim/Cinematics/IntroFilm.cs, game:
# IntroCinematic.cs, Main.Intro.cs). The game started with --intro plays the film before the start screen: a staged
# match on its own map, directed tick by tick. The script skips to a moment of each scene and holds it for a picture:
# the Settlers' ships coming in at dawn, the six peoples before their halls with their names, the town, the army on
# the march, the battle (both sides must lose soldiers, and it must slow as the lines meet), the dark power awake
# over the Heartscar and the title. The film must then end on the start screen by itself; the start screen's Intro
# button must play it again, and Esc must skip it. Saves PNGs to OUT_DIR and fails if the UI state is not as expected.
# Usage: scripts/ui-intro-screenshots.sh [OUT_DIR]
set -euo pipefail
OUT="$(realpath -m "${1:-screenshots/intro}")"
mkdir -p "$OUT"
cd "$(dirname "$0")/.."
dotnet build game/Game.csproj -v q -nologo >/dev/null
[ -d game/.godot ] || godot --headless --path game --import >/dev/null 2>&1 || true

fail() { echo "UI intro test failed: $1" >&2; exit 1; }
field() { [[ "$1" =~ (^| )$2=([^ ]+) ]] && echo "${BASH_REMATCH[2]}"; }

# Each moment: the scene and the seconds into it, and the picture's name.
MOMENTS="landfall+8:landfall orcs+4.4:orcs elves+2.4:elves dwarves+2.4:dwarves deepfolk+2.4:deepfolk fey+2.4:fey
gravebound+2.4:gravebound town+4:town march+3.5:march battle+7.6:battle-shock battle+12.5:battle dark+6:dark title+4.5:title"
STEPS="wait 5"
for m in $MOMENTS; do
  STEPS="$STEPS
intro ${m%%:*}
wait 4
print
shot $OUT/ui-intro-${m##*:}.png"
done
STEPS="$STEPS
intro over
wait 20
print
shot $OUT/ui-intro-start-screen.png
clickui start_intro
intro landfall+2
wait 4
print
key escape
intro over
wait 20
print
"
LOG="$OUT/ui-intro.log"
xvfb-run -a -s "-screen 0 1600x900x24" \
  godot --path game --rendering-driver opengl3 -- --intro --input="$STEPS" ${RTS_ARGS:-} 2>&1 \
  | grep -E "^(UI|Saved|Screenshot|Input script|Intro film)" | tee "$LOG"

! grep -q '^Input script' "$LOG" || fail "a scripted step found nothing to click or timed out"
mapfile -t UI < <(grep '^UI ' "$LOG")
[ "${#UI[@]}" -eq 16 ] || fail "expected 16 UI lines, got ${#UI[@]}"
SCENES=(landfall orcs elves dwarves deepfolk fey gravebound town march battle battle dark title)
PEOPLE=(none THE_ORCS THE_ELVES THE_DWARVES THE_DEEPFOLK THE_FEY THE_GRAVEBOUND none none none none none none)
for i in "${!SCENES[@]}"; do
  [ "$(field "${UI[$i]}" screen)" = intro ] && [ "$(field "${UI[$i]}" intro)" = playing ] || fail "the film is not playing at moment $i: ${UI[$i]}"
  [ "$(field "${UI[$i]}" intro_scene)" = "${SCENES[$i]}" ] || fail "moment $i is not in the ${SCENES[$i]} scene: ${UI[$i]}"
  [ "$(field "${UI[$i]}" intro_people)" = "${PEOPLE[$i]}" ] || fail "moment $i does not name ${PEOPLE[$i]}: ${UI[$i]}"
  [ "$i" = 0 ] || [ "$(field "${UI[$i]}" intro_cover)" = 0.00 ] || fail "moment $i is not clear of the black between scenes: ${UI[$i]}"
done
for i in 0 7 8 10 11; do
  [ "$(field "${UI[$i]}" intro_line)" = 1 ] || fail "moment $i shows no line of the story: ${UI[$i]}"
done
[ "$(field "${UI[7]}" intro_town)" -ge 12 ] || fail "the town did not grow: ${UI[7]}"
ARMY="$(field "${UI[8]}" intro_army)"; HOST="$(field "${UI[8]}" intro_host)"
[ "${ARMY%%/*}" = "${ARMY##*/}" ] && [ "${HOST%%/*}" = "${HOST##*/}" ] && [ "${ARMY##*/}" -ge 40 ] || fail "the armies are not whole on the march: ${UI[8]}"
[ "$(field "${UI[9]}" intro_slow)" = 1 ] || fail "the battle does not slow as the lines meet: ${UI[9]}"
ARMY="$(field "${UI[10]}" intro_army)"; HOST="$(field "${UI[10]}" intro_host)"
[ "${ARMY%%/*}" -lt "${ARMY##*/}" ] && [ "${HOST%%/*}" -lt "${HOST##*/}" ] || fail "the two sides did not both lose soldiers in the battle: ${UI[10]}"
[ "$(field "${UI[10]}" music_floor)" != 0.00 ] || fail "the battle music is not held up in the battle: ${UI[10]}"
[ "$(field "${UI[11]}" intro_dark)" = 3 ] || fail "the dark power is not awake in its scene: ${UI[11]}"
[ "$(field "${UI[12]}" intro_title)" = 1 ] || fail "the title is not up in the last scene: ${UI[12]}"
[ "$(field "${UI[13]}" screen)" = start ] && [ "$(field "${UI[13]}" intros_played)" = 1 ] && [ "$(field "${UI[13]}" intros_skipped)" = 0 ] \
  || fail "the film did not end on the start screen by itself: ${UI[13]}"
[ "$(field "${UI[14]}" screen)" = intro ] && [ "$(field "${UI[14]}" intro_scene)" = landfall ] || fail "the Intro button did not play the film again: ${UI[14]}"
[ "$(field "${UI[15]}" screen)" = start ] && [ "$(field "${UI[15]}" intros_skipped)" = 1 ] || fail "Esc did not skip the film to the start screen: ${UI[15]}"
grep -q '^Intro film played' "$LOG" || fail "the film never played to its end"
grep -q '^Intro film skipped' "$LOG" || fail "the film was never skipped"
echo "UI intro test passed: screenshots in $OUT"
