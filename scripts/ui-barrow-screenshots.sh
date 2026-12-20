#!/usr/bin/env bash
# Scripted-input screenshot test for the barrow wights (MonsterSystem.Barrows.cs). Seed 1234 in test mode with day and
# night: the test panel puts a barrow on the open grass south-east of the west start. First at noon: its wights lie still
# in it (barrows_asleep >= 1) and are shot close up. Then at eleven at night: the same barrow, its wights out walking on
# the west start's town (walking_dead > 0). Last at noon again: a healer with an escort of spearmen stands at the barrow,
# the roused wights fight, and the rite lays them to rest (consecrated=1). Saves PNGs to OUT_DIR and fails if the UI
# state is not as expected.
# Usage: scripts/ui-barrow-screenshots.sh [OUT_DIR]
set -euo pipefail
OUT="$(realpath -m "${1:-screenshots/ui}")"
mkdir -p "$OUT"
cd "$(dirname "$0")/.."
dotnet build game/Game.csproj -v q -nologo >/dev/null
[ -d game/.godot ] || godot --headless --path game --import >/dev/null 2>&1 || true

fail() { echo "UI barrow test failed: $1" >&2; exit 1; }
field() { [[ "$1" =~ (^| )$2=([^ ]+) ]] && echo "${BASH_REMATCH[2]}"; }
run() { # run NAME HOUR STEPS
  local log="$OUT/ui-barrow-$1.log"
  xvfb-run -a -s "-screen 0 1600x900x24" \
    godot --path game --rendering-driver opengl3 -- --test-mode --daynight --time-of-day="$2" --input="$3" 2>&1 \
    | grep -E "^(UI|Saved|Screenshot|Input script)" > "$log"; grep -oE "^(Saved.*|Input script.*)|(barrows|barrows_asleep|walking_dead|barrow_walks|rite|consecrated)=[^ ]+" "$log" | tr "\n" " "; echo
  ! grep -q '^Input script' "$log" || fail "a scripted step found nothing to click ($1)"
  mapfile -t UI < <(grep '^UI ' "$log")
  [ "${#UI[@]}" -eq 1 ] || fail "expected 1 UI line ($1), got ${#UI[@]}"
}

PLACE="
wait 20
camera 166,404 30 55 40
wait 5
clickui test_cat_lair
clickui test_place
select test_item Barrow wight
clickworld 160,g,404
key escape
ticks 3
"

run day 12 "$PLACE
ticks 60
print
camera 160,408 16 35 14
wait 10
shot $OUT/ui-barrow-asleep.png
"
[ "$(field "${UI[0]}" barrows_asleep)" -ge 1 ] || fail "the wights are not lying still by day: ${UI[0]}"
[ "$(field "${UI[0]}" walking_dead)" -eq 0 ] || fail "the wights walk by day: ${UI[0]}"

run night 23 "$PLACE
ticks 100
print
camera 155,400 24 45 26
wait 10
shot $OUT/ui-barrow-walk.png
"
[ "$(field "${UI[0]}" walking_dead)" -ge 1 ] || fail "the wights do not walk by night: ${UI[0]}"
[ "$(field "${UI[0]}" barrow_walks)" -ge 1 ] || fail "no walk counted: ${UI[0]}"

run rite 12 "$PLACE
spawn spearman 160,407 8 0
spawn healer 161,406 1 0
ticks 160
camera 160,408 16 35 14
wait 10
shot $OUT/ui-barrow-rite.png
ticks 400
print
"
[ "$(field "${UI[0]}" consecrated)" -ge 1 ] || fail "the healer did not consecrate the barrow: ${UI[0]}"
for f in asleep walk rite; do [ -f "$OUT/ui-barrow-$f.png" ] || fail "missing ui-barrow-$f.png"; done
echo "UI barrow screenshot test OK: $OUT"
