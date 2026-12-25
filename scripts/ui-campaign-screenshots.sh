#!/usr/bin/env bash
# Scripted-input screenshot test for the campaign's story missions (World/CampaignSystem.cs, data/missions.json). From the
# start screen the Campaign button opens the list: the first mission open, the rest locked (a scripted run has won none).
# Its Play button starts "Ashes on the Shore": the settlers land by ship and the mission panel shows the first objective
# and its story. Then "The Long Road" (--mission): the marshal's party marches on the waystone until the bandits lying in
# wait by the road spring out. Then "The Greywater Ford": the first wave of the hold stage comes at the town.
# Saves PNGs to OUT_DIR and fails if the UI state is not as expected.
# Usage: scripts/ui-campaign-screenshots.sh [OUT_DIR]
set -euo pipefail
OUT="$(realpath -m "${1:-screenshots/campaign}")"
mkdir -p "$OUT"
cd "$(dirname "$0")/.."
dotnet build game/Game.csproj -v q -nologo >/dev/null
[ -d game/.godot ] || godot --headless --path game --import >/dev/null 2>&1 || true

fail() { echo "UI campaign test failed: $1" >&2; exit 1; }
field() { [[ "$1" =~ (^| )$2=([^ ]+) ]] && echo "${BASH_REMATCH[2]}"; }
run() { # run LOG ARGS... (the steps in $STEPS)
  local log="$1"; shift
  xvfb-run -a -s "-screen 0 1600x900x24" \
    godot --path game --rendering-driver opengl3 -- "$@" --autosave=off --input="$STEPS" 2>&1 \
    | grep -E "^(UI|Saved|Screenshot|Input script)" | tee "$log"
  ! grep -q '^Input script' "$log" || fail "a scripted step found nothing to click or timed out ($log)"
}

# 1. The campaign list, and its first mission from the Play button.
STEPS="
wait 10
clickui start_campaign
wait 5
print
shot $OUT/ui-campaign-list.png
clickui campaign_play_ashes_on_the_shore
waitmatch
wait 10
ticks 40
wait 5
print
shot $OUT/ui-campaign-landfall.png
"
run "$OUT/ui-campaign-menu.log" --menu --seed=1234
mapfile -t UI < <(grep '^UI ' "$OUT/ui-campaign-menu.log")
[ "${#UI[@]}" -eq 2 ] || fail "expected 2 UI lines, got ${#UI[@]}"
[ "$(field "${UI[0]}" campaign_open)" -eq 1 ] || fail "the Campaign button did not open the list: ${UI[0]}"
[ "$(field "${UI[0]}" campaign)" = "open,locked,locked,locked,locked,open,locked,locked,locked,locked" ] || fail "only each campaign's first mission should be open: ${UI[0]}"
line="${UI[1]}"
[ "$(field "$line" screen)" = match ] && [ "$(field "$line" mission)" = ashes_on_the_shore ] || fail "Play did not start the first mission: $line"
[ "$(field "$line" mission_stage)" -eq 0 ] && [ "$(field "$line" mission_lines)" -ge 2 ] || fail "the panel does not show the first objective's story: $line"
[ "$(field "$line" landfall)" -eq 1 ] && [ "$(field "$line" computers)" -eq 0 ] || fail "the first mission lands by ship with no rival: $line"

# 2. The long road: the march on the waystone, and the ambush by the road.
STEPS="
wait 10
ticks 20
print
missionmarch
key plus*2
untilmission force
key minus*2
ticks 80
lookmission 20 62 44
wait 5
print
shot $OUT/ui-campaign-ambush.png
"
run "$OUT/ui-campaign-road.log" --mission=the_long_road --seed=1234
mapfile -t UI < <(grep '^UI ' "$OUT/ui-campaign-road.log")
[ "${#UI[@]}" -eq 2 ] || fail "expected 2 UI lines on the road, got ${#UI[@]}"
[ "$(field "${UI[0]}" mission)" = the_long_road ] && [ "$(field "${UI[0]}" mission_hero)" -eq 1 ] || fail "--mission did not start the long road with the marshal: ${UI[0]}"
[ "$(field "${UI[0]}" mission_forces_out)" -eq 0 ] || fail "the ambush should lie in wait at first: ${UI[0]}"
[ "$(field "${UI[1]}" mission_forces_out)" -eq 1 ] || fail "the ambush did not spring as the marshal came near: ${UI[1]}"

# 3. The ford: the first wave of the hold stage comes for the town.
STEPS="
wait 10
key plus*2
untilmission force
ticks 380
key minus*2
lookmission 20 60 46
wait 5
print
shot $OUT/ui-campaign-ford.png
"
run "$OUT/ui-campaign-ford.log" --mission=the_greywater_ford --seed=1234
mapfile -t UI < <(grep '^UI ' "$OUT/ui-campaign-ford.log")
[ "${#UI[@]}" -eq 1 ] || fail "expected 1 UI line at the ford, got ${#UI[@]}"
[ "$(field "${UI[0]}" mission)" = the_greywater_ford ] && [ "$(field "${UI[0]}" mission_forces_out)" -ge 1 ] \
  && [ "$(field "${UI[0]}" mission_lost)" -eq 0 ] || fail "the first wave did not come at the ford: ${UI[0]}"

[ "$(cat "$OUT"/ui-campaign-*.log | grep -c '^Saved screenshot')" -eq 4 ] || fail "missing screenshots"
echo "UI campaign screenshot test OK: $OUT"
