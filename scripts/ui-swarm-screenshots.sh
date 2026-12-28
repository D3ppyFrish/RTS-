#!/usr/bin/env bash
# Scripted-input screenshot test for the Deepfolk's Swarm frenzy. In test mode as the Deepfolk with every tech, by day:
# the start units are counted first, then a lone skitterling stands apart on open grass and a swarm of eight packs together; the swarm is flushed red, in a
# frenzy (the lone one is not), and one of it is selected so the unit panel says how much harder it strikes. Then
# Settler spearmen are set down beside the swarm and the fight starts: the frenzied swarm's blows land harder.
# Saves PNGs to OUT_DIR and fails if the UI state is not as expected.
# Usage: scripts/ui-swarm-screenshots.sh [OUT_DIR]
set -euo pipefail
OUT="$(realpath -m "${1:-screenshots/swarm}")"
mkdir -p "$OUT"
cd "$(dirname "$0")/.."
dotnet build game/Game.csproj -v q -nologo >/dev/null
[ -d game/.godot ] || godot --headless --path game --import >/dev/null 2>&1 || true

fail() { echo "UI swarm test failed: $1" >&2; exit 1; }
field() { [[ "$1" =~ (^| )$2=([^ ]+) ]] && echo "${BASH_REMATCH[2]}"; }

# Open grass south-east of the west town hall (152..176 x 393..412).
STEPS="
wait 20
clickui test_tab_world
clickui test_techs_0
ticks 4
print
spawn skitterling 156,396 1
spawn skitterling 164,401 3
spawn skitterling 165,402 3
spawn skitterling 164,403 2
ticks 20
camera 163,401 330 40 16
wait 3
clickworld 165,g,402
wait 2
print
shot $OUT/ui-swarm-frenzy.png
spawn spearman 168,401 3 1
ticks 60
print
shot $OUT/ui-swarm-fight.png
"
LOG="$OUT/ui-swarm.log"
xvfb-run -a -s "-screen 0 1600x900x24" \
  godot --path game --rendering-driver opengl3 -- --test-mode --factions=deepfolk,settlers --input="$STEPS" 2>&1 \
  | grep -E "^(UI|Saved|Screenshot|Input script)" | tee "$LOG"

! grep -q '^Input script' "$LOG" || fail "a scripted step failed: $(grep '^Input script' "$LOG")"
mapfile -t UI < <(grep '^UI ' "$LOG")
[ "${#UI[@]}" -eq 3 ] || fail "expected 3 UI lines, got ${#UI[@]}"
# The hive's start units by the town hall swarm too: count the new ones only.
NEW=$(( $(field "${UI[1]}" frenzied) - $(field "${UI[0]}" frenzied) ))
[ "$NEW" -ge 6 ] || fail "the swarm is not in a frenzy ($NEW new frenzied): ${UI[1]}"
[ "$NEW" -le 8 ] || fail "the lone skitterling is in a frenzy ($NEW new frenzied): ${UI[1]}"
[ "$(field "${UI[1]}" units_washed)" -ge 6 ] || fail "the frenzied are not drawn flushed on their bones: ${UI[1]}"
[ "$(field "${UI[1]}" frenzied_blows)" -eq 0 ] || fail "frenzied blows before the fight: ${UI[1]}"
[ "$(field "${UI[2]}" frenzied_blows)" -ge 1 ] || fail "no frenzied blow landed in the fight: ${UI[2]}"
[ "$(grep -c '^Saved screenshot' "$LOG")" -eq 2 ] || fail "missing screenshots"
echo "UI swarm screenshot test OK: $OUT"
