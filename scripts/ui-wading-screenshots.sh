#!/usr/bin/env bash
# Scripted-input screenshot test for how units go through water (UnitRenderer.Water.cs, Detail/DetailedUnits.Water.cs,
# SplashRenderer.cs): the rules let everyone wade through water a block deep, and it is drawn.
# In a real match (test mode) soldiers, a worker and a rider wade a channel, leaving rings, foam and drops behind them and
# dripping on the far bank; a scale guard and two merfolk swim it; then two sides fight in the water: it splashes where
# they are struck, clouds with their blood, and those struck down fall into it. Then the same crossing with
# --wading=off: none of it.
# Saves PNGs to OUT_DIR and fails if the UI state is not as expected.
# Usage: scripts/ui-wading-screenshots.sh [OUT_DIR]
set -euo pipefail
OUT="$(realpath -m "${1:-screenshots/wading}")"
mkdir -p "$OUT"
cd "$(dirname "$0")/.."
dotnet build game/Game.csproj -v q -nologo >/dev/null
[ -d game/.godot ] || godot --headless --path game --import >/dev/null 2>&1 || true

fail() { echo "UI wading test failed: $1" >&2; exit 1; }
field() { [[ "$1" =~ (^| )$2=([^ ]+) ]] && echo "${BASH_REMATCH[2]}"; }

run() { # run LOG STEPS ARG ...: runs the steps; their UI lines are left in UI
  local log="$1" steps="$2"
  shift 2
  xvfb-run -a -s "-screen 0 1600x900x24" \
    godot --path game --rendering-driver opengl3 -- --hud=off --test-mode --factions=settlers,orcs "$@" ${RTS_ARGS:-} --input="$steps" 2>&1 \
    | grep -E "^(UI|Saved|Screenshot|Input script)" | tee "$log"
  ! grep -q '^Input script' "$log" || fail "a scripted step failed: $(grep '^Input script' "$log")"
  mapfile -t UI < <(grep '^UI ' "$log")
  [ "${#UI[@]}" -eq "$(grep -c '^print$' <<< "$steps")" ] || fail "a UI line is missing in $log: got ${#UI[@]}"
}

# A channel eight columns wide on the open grass south-east of the town hall, too long to be walked round, and a party
# sent across it. $1 names the picture.
crossing() {
  echo "blocks 151,g,388 159,g,414 Water
ticks 12
spawn spearman 148,400 2
spawn archer 147,402 1
spawn worker 148,403 1
spawn rider 146,398 1
spawn scale_guard 148,397 1
spawn merfolk_trident 147,405 2
ticks 5
camera 150,401 0 40 18
wait 3
dragworld 141,g,393 150,g,409
wait 2
clickworld 165,g,401 right
camera 155,401 335 26 6
ticks 34
wait 3
shot $OUT/ui-wading-$1.png
print
ticks 60
print"
}

run "$OUT/ui-wading-match.log" "
wait 20
key f1
$(crossing across)
key escape
spawn spearman 153,411 3
spawn knight 153,408 2
spawn spearman 157,410 5 1
ticks 2
charge 1 157,410 152,410
charge 0 153,410 158,410
camera 155,410 335 30 6
ticks 40
wait 3
shot $OUT/ui-wading-fight.png
ticks 60
print
"
[ "$(field "${UI[0]}" wading)" -ge 3 ] || fail "the soldiers are not wading: ${UI[0]}"
[ "$(field "${UI[0]}" swimming)" -ge 2 ] || fail "the scale guard and the merfolk are not swimming: ${UI[0]}"
[ "$(field "${UI[0]}" water_steps)" -ge 20 ] || fail "their steps do not stir the water: ${UI[0]}"
[ "$(field "${UI[0]}" water_plunges)" -ge 3 ] || fail "they did not splash into the water off the bank: ${UI[0]}"
[ "$(field "${UI[0]}" water_drops)" -ge 40 ] || fail "no drops fly: ${UI[0]}"
[ "$(field "${UI[1]}" swimming)" = "0" ] || fail "somebody still swims on the far bank: ${UI[1]}"
[ "$(field "${UI[1]}" water_drips)" -ge 5 ] || fail "nobody drips on the far bank: ${UI[1]}"
[ "$(field "${UI[2]}" water_strikes)" -ge 3 ] || fail "the water does not jump round those struck in it: ${UI[2]}"
[ "$(field "${UI[2]}" water_blood)" -ge 3 ] || fail "no blood in the water: ${UI[2]}"
[ "$(field "${UI[2]}" water_falls)" -ge 1 ] || fail "nobody struck down fell into the water: ${UI[2]}"

run "$OUT/ui-wading-off.log" "
wait 20
key f1
$(crossing off)
" --wading=off
for line in "${UI[@]}"; do
  [ "$(field "$line" most_wading)" = "0" ] && [ "$(field "$line" most_swimming)" = "0" ] && [ "$(field "$line" water_steps)" = "0" ] \
    || fail "units were drawn wading with --wading=off: $line"
done
echo "UI wading screenshot test OK: $OUT"
