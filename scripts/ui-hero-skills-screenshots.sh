#!/usr/bin/env bash
# Scripted-input screenshot test for hero levels and skills: the game starts with --xp=500 (Settlers), the starting
# spearmen become knights and one knight the Marshal. It earns renown for two hero levels (renown 400): the hero row
# offers its level 2 skills, Sweeping blows is picked, the row offers the level 3 skills, and then the game is let
# pick for you (Auto skills), which takes one of them at once.
# Saves PNGs to OUT_DIR and fails if the UI state is not as expected.
# Usage: scripts/ui-hero-skills-screenshots.sh [OUT_DIR]
set -euo pipefail
OUT="$(realpath -m "${1:-screenshots/ui}")"
mkdir -p "$OUT"
cd "$(dirname "$0")/.."
dotnet build game/Game.csproj -v q -nologo >/dev/null
[ -d game/.godot ] || godot --headless --path game --import >/dev/null 2>&1 || true

# Seed 1234, west start: the starting units in rows from 126,388, a spearman at 127,388 (see ui-hero-screenshots.sh).
STEPS="
wait 20
camera 131,389 45 55 22
wait 5
down 520,260
mouse 800,450
mouse 1080,640
up 1080,640
wait 2
ticks 2
clickui evolve_knight
ticks 2
camera 130,389 20 40 9
wait 5
clickworld 127,g+1,388
wait 2
clickui evolve_marshal
ticks 2
wait 2
renown 400
ticks 2
wait 2
print
shot $OUT/ui-hero-skills-offered.png
clickui skill_marshal_sweep
ticks 2
wait 2
print
shot $OUT/ui-hero-skills-level3.png
clickui auto_skills
ticks 25
wait 2
print
shot $OUT/ui-hero-skills-auto.png
"
LOG="$OUT/ui-hero-skills.log"
xvfb-run -a -s "-screen 0 1600x900x24" \
  godot --path game --rendering-driver opengl3 -- --xp=500 --input="$STEPS" 2>&1 | grep -E "^(UI|Saved|Screenshot|Input script)" | tee "$LOG"

fail() { echo "UI hero skills test failed: $1" >&2; exit 1; }
field() { [[ "$1" =~ (^| )$2=([^ ]+) ]] && echo "${BASH_REMATCH[2]}"; }
! grep -q '^Input script' "$LOG" || fail "a scripted step failed: $(grep '^Input script' "$LOG")"
mapfile -t UI < <(grep '^UI ' "$LOG")
[ "${#UI[@]}" -eq 3 ] || fail "expected 3 UI lines, got ${#UI[@]}"
[ "$(field "${UI[0]}" unit)" = marshal ] && [ "$(field "${UI[0]}" hero_level)" -eq 3 ] && [ "$(field "${UI[0]}" hero_pick)" -eq 1 ] \
  && [ "$(field "${UI[0]}" skills_learned)" -eq 0 ] || fail "the Marshal did not reach level 3 with a pick waiting: ${UI[0]}"
[ "$(field "${UI[1]}" skills_learned)" -eq 1 ] && [ "$(field "${UI[1]}" hero_pick)" -eq 1 ] \
  || fail "the level 2 skill was not learned, or level 3 is not offered: ${UI[1]}"
[ "$(field "${UI[2]}" auto_skills)" -eq 1 ] && [ "$(field "${UI[2]}" skills_learned)" -eq 2 ] && [ "$(field "${UI[2]}" hero_pick)" -eq 0 ] \
  || fail "the game did not pick the level 3 skill: ${UI[2]}"
[ "$(grep -c '^Saved screenshot' "$LOG")" -eq 3 ] || fail "missing screenshots"
echo "UI hero skills screenshot test OK: $OUT"
