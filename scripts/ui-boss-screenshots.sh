#!/usr/bin/env bash
# Scripted-input screenshot test for boss fights (CombatSystem.Bosses.cs). Seed 1234 in test mode: a wild stone giant is
# put down on the open grass by knights of the west start (sturdy enough to last until its first wind-up
# whatever the random draws), who hold their ground (the hold stance, so the slam
# lands on them) and attack it. Shot as it winds up its ground slam (the warning ring on the ground, boss_windups >= 1), as the slam
# lands (dust thrown out, the ground scuffed, and the giant glowing gold from its cracks while it stands
# cracked open: boss_moves >= 1) and once more as it recovers (the cracked-open window is only a second).
# Saves PNGs to OUT_DIR and fails if the UI state is not as expected.
# Usage: scripts/ui-boss-screenshots.sh [OUT_DIR]
set -euo pipefail
OUT="$(realpath -m "${1:-screenshots/ui}")"
mkdir -p "$OUT"
cd "$(dirname "$0")/.."
dotnet build game/Game.csproj -v q -nologo >/dev/null
[ -d game/.godot ] || godot --headless --path game --import >/dev/null 2>&1 || true

fail() { echo "UI boss test failed: $1" >&2; exit 1; }
field() { [[ "$1" =~ (^| )$2=([^ ]+) ]] && echo "${BASH_REMATCH[2]}"; }

STEPS="
wait 20
camera 166,404 30 50 30
wait 5
spawn knight 164,402 8 0
spawn stone_giant 166,409 1 7
ticks 2
key escape
dragworld 160,g,398 168,g,405
key v
clickworld 166,g,409 right
camera 166,406 210 38 18
untilboss windup 1200
ticks 14
print
shot $OUT/ui-boss-windup.png
untilboss landed 200
ticks 1
print
shot $OUT/ui-boss-slam.png
untilboss open 5
print
shot $OUT/ui-boss-open.png
"
LOG="$OUT/ui-boss.log"
xvfb-run -a -s "-screen 0 1600x900x24" \
  godot --path game --rendering-driver opengl3 -- --test-mode ${RTS_ARGS:-} --input="$STEPS" 2>&1 \
  | grep -E "^(UI|Saved|Screenshot|Input script)" | tee "$LOG"
! grep -q '^Input script' "$LOG" || fail "a scripted step found nothing to click or waited in vain"
mapfile -t UI < <(grep '^UI ' "$LOG")
[ "${#UI[@]}" -eq 3 ] || fail "expected 3 UI lines, got ${#UI[@]}"
[ "$(field "${UI[0]}" boss_windups)" -ge 1 ] || fail "the giant is not winding up: ${UI[0]}"
[ "$(field "${UI[1]}" boss_moves)" -ge 1 ] || fail "the slam did not land"
for f in windup slam open; do [ -f "$OUT/ui-boss-$f.png" ] || fail "missing ui-boss-$f.png"; done
echo "UI boss screenshot test OK: $OUT"
