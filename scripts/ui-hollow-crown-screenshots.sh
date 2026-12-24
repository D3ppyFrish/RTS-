#!/usr/bin/env bash
# Scripted-input screenshot test for the second campaign, The Hollow Crown (the Gravebound; World/CampaignSystem.cs,
# data/missions.json). From the start screen the Campaign button opens the list and its second tab shows the Hollow
# Crown's five missions, the first open. "The Bell Beneath" plays from its Play button: the barrow and the first
# objective, souls to gather. Then "The Grave-shroud" (--mission): the Hollow King's warband marches on the drowned
# chapel until Hask's dead rise from the reeds and Hask speaks up. Then "The Sealed Deep": the panel's Look button shows
# the sealed vault deep under the land, the height slice cut over it. Then "Red Moon over the Free Towns": the blood moon
# rises over the army on the march to a city-state's town.
# Saves PNGs to OUT_DIR and fails if the UI state is not as expected.
# Usage: scripts/ui-hollow-crown-screenshots.sh [OUT_DIR]
set -euo pipefail
OUT="$(realpath -m "${1:-screenshots/hollow-crown}")"
mkdir -p "$OUT"
cd "$(dirname "$0")/.."
dotnet build game/Game.csproj -v q -nologo >/dev/null
[ -d game/.godot ] || godot --headless --path game --import >/dev/null 2>&1 || true

fail() { echo "UI Hollow Crown test failed: $1" >&2; exit 1; }
field() { [[ "$1" =~ (^| )$2=([^ ]+) ]] && echo "${BASH_REMATCH[2]}"; }
run() { # run LOG ARGS... (the steps in $STEPS)
  local log="$1"; shift
  xvfb-run -a -s "-screen 0 1600x900x24" \
    godot --path game --rendering-driver opengl3 -- "$@" --autosave=off --input="$STEPS" 2>&1 \
    | grep -E "^(UI|Saved|Screenshot|Input script)" | tee "$log"
  ! grep -q '^Input script' "$log" || fail "a scripted step found nothing to click or timed out ($log)"
}

# 1. The campaign list on its second tab, and the first mission from its Play button.
STEPS="
wait 10
clickui start_campaign
wait 5
clickui campaign_tab_1
wait 5
print
shot $OUT/ui-hollow-crown-list.png
clickui campaign_play_the_bell_beneath
waitmatch
wait 10
ticks 200
lookmission 30 55 40
wait 5
print
shot $OUT/ui-hollow-crown-bell.png
"
run "$OUT/ui-hollow-crown-menu.log" --menu --seed=1234
mapfile -t UI < <(grep '^UI ' "$OUT/ui-hollow-crown-menu.log")
[ "${#UI[@]}" -eq 2 ] || fail "expected 2 UI lines, got ${#UI[@]}"
[ "$(field "${UI[0]}" campaign_tab)" -eq 1 ] && [ "$(field "${UI[0]}" campaigns)" -eq 2 ] || fail "the second campaign's tab is not showing: ${UI[0]}"
line="${UI[1]}"
[ "$(field "$line" screen)" = match ] && [ "$(field "$line" mission)" = the_bell_beneath ] || fail "Play did not start the Bell Beneath: $line"
[ "$(field "$line" mission_stage)" -eq 0 ] && [ "$(field "$line" mission_lines)" -ge 3 ] || fail "the panel does not show the first objective's story: $line"

# 2. The Grave-shroud: the march on the drowned chapel, and Hask's dead rising from the reeds.
STEPS="
wait 10
ticks 20
print
missionmarch
key plus*2
untilmission force
key minus*2
ticks 60
lookmission 20 58 40
wait 5
print
shot $OUT/ui-hollow-crown-ambush.png
"
run "$OUT/ui-hollow-crown-shroud.log" --mission=the_grave_shroud --seed=1234
mapfile -t UI < <(grep '^UI ' "$OUT/ui-hollow-crown-shroud.log")
[ "${#UI[@]}" -eq 2 ] || fail "expected 2 UI lines in the fen, got ${#UI[@]}"
[ "$(field "${UI[0]}" mission)" = the_grave_shroud ] && [ "$(field "${UI[0]}" mission_hero)" -eq 1 ] || fail "--mission did not start the Grave-shroud with the King: ${UI[0]}"
[ "$(field "${UI[0]}" mission_forces_out)" -eq 0 ] || fail "Hask's dead should lie in wait at first: ${UI[0]}"
[ "$(field "${UI[1]}" mission_forces_out)" -eq 1 ] || fail "the dead did not rise as the King came near: ${UI[1]}"
[ "$(field "${UI[1]}" mission_lines)" -ge 3 ] || fail "Hask did not speak up as his dead rose: ${UI[1]}"

# 3. The Sealed Deep: the vault far under the land, looked at from the panel.
STEPS="
wait 10
ticks 40
clickui mission_look
wait 10
print
shot $OUT/ui-hollow-crown-vault.png
"
run "$OUT/ui-hollow-crown-deep.log" --mission=the_sealed_deep --seed=1234
mapfile -t UI < <(grep '^UI ' "$OUT/ui-hollow-crown-deep.log")
[ "${#UI[@]}" -eq 1 ] || fail "expected 1 UI line in the deep, got ${#UI[@]}"
[ "$(field "${UI[0]}" mission)" = the_sealed_deep ] && [ "$(field "${UI[0]}" mission_lost)" -eq 0 ] || fail "the Sealed Deep did not start: ${UI[0]}"

# 4. Red Moon over the Free Towns: the werewolves run mad at the barrow under the blood moon.
STEPS="
wait 10
ticks 20
key plus*2
ticks 2300
key minus*2
camera start0 25 50 46
wait 5
print
shot $OUT/ui-hollow-crown-red-moon.png
"
run "$OUT/ui-hollow-crown-moon.log" --mission=red_moon_over_the_free_towns --seed=1234
mapfile -t UI < <(grep '^UI ' "$OUT/ui-hollow-crown-moon.log")
[ "${#UI[@]}" -eq 1 ] || fail "expected 1 UI line under the moon, got ${#UI[@]}"
[ "$(field "${UI[0]}" mission)" = red_moon_over_the_free_towns ] && [ "$(field "${UI[0]}" mission_lost)" -eq 0 ] || fail "Red Moon did not start: ${UI[0]}"

[ "$(cat "$OUT"/ui-hollow-crown-*.log | grep -c '^Saved screenshot')" -eq 5 ] || fail "missing screenshots"
echo "UI Hollow Crown screenshot test OK: $OUT"
