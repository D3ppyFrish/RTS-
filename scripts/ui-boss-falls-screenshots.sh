#!/usr/bin/env bash
# Scripted-input screenshot test for bosses brought down (UnitRenderer.BossFalls.cs, CombatRenderer.BossFalls.cs; looks
# only). Test mode, seed 1234, on the open grass by the west start: a wild stone giant ringed by twelve knights, struck
# dead once they are at it (killboss). Shot reeling from the blow (boss_felled >= 1, not yet landed: boss_dust=0), going
# over, as it lands (the dust and shock drawn: boss_dust >= 1, the camera jolted: boss_jolts >= 1, the knights round it
# rocked: boss_rocked >= 1) and lying in its rubble with the knights cheering (boss_cheered >= 1); then a hydra the same
# (lying in its slick), and the dragon shot out of the air.
# Saves PNGs to OUT_DIR and fails if the UI state is not as expected.
# Usage: scripts/ui-boss-falls-screenshots.sh [OUT_DIR]
set -euo pipefail
OUT="$(realpath -m "${1:-screenshots/boss-falls}")"
mkdir -p "$OUT"
cd "$(dirname "$0")/.."
dotnet build game/Game.csproj -v q -nologo >/dev/null
[ -d game/.godot ] || godot --headless --path game --import >/dev/null 2>&1 || true

fail() { echo "UI boss falls test failed: $1" >&2; exit 1; }
field() { [[ "$1" =~ (^| )$2=([^ ]+) ]] && echo "${BASH_REMATCH[2]}"; }

STEPS="
wait 10
spawn stone_giant 166,409 1 7
spawn knight 163,409 4 0
spawn knight 169,409 4 0
spawn knight 166,406 4 0
key escape
camera 166,409 35 40 22
ticks 50
killboss
ticks 4
print
shot $OUT/ui-boss-falls-reel.png
ticks 20
shot $OUT/ui-boss-falls-going.png
ticks 26
print
shot $OUT/ui-boss-falls-landed.png
ticks 40
print
shot $OUT/ui-boss-falls-lying.png
spawn hydra 186,409 1 7
spawn knight 183,409 4 0
spawn knight 189,409 4 0
key escape
camera 186,409 35 40 24
ticks 40
killboss
ticks 70
print
shot $OUT/ui-boss-falls-hydra.png
spawn dragon 206,409 1 7
key escape
camera 206,409 35 35 30
ticks 30
killboss
ticks 50
print
shot $OUT/ui-boss-falls-dragon.png
"
LOG="$OUT/ui-boss-falls.log"
xvfb-run -a -s "-screen 0 1600x900x24" \
  godot --path game --rendering-driver opengl3 -- --test-mode --hud=off ${RTS_ARGS:-} --input="$STEPS" 2>&1 \
  | grep -E "^(UI|Saved|Screenshot|Input script)" | tee "$LOG"
! grep -q '^Input script' "$LOG" || fail "a scripted step waited in vain: $(grep '^Input script' "$LOG")"
mapfile -t UI < <(grep '^UI ' "$LOG")
[ "${#UI[@]}" -eq 5 ] || fail "expected 5 UI lines, got ${#UI[@]}"
[ "$(field "${UI[0]}" boss_felled)" -ge 1 ] || fail "the giant struck dead was not taken up as a boss falling: ${UI[0]}"
[ "$(field "${UI[0]}" boss_dust)" = 0 ] || fail "the giant landed while still reeling from the blow: ${UI[0]}"
[ "$(field "${UI[1]}" boss_dust)" -ge 1 ] || fail "no dust or shock as the giant landed: ${UI[1]}"
[ "$(field "${UI[1]}" boss_jolts)" -ge 1 ] || fail "the camera was not jolted as the giant landed: ${UI[1]}"
[ "$(field "${UI[1]}" boss_rocked)" -ge 1 ] || fail "nobody round the giant was rocked as it landed: ${UI[1]}"
[ "$(field "${UI[2]}" boss_cheered)" -ge 1 ] || fail "the knights did not cheer the giant's fall: ${UI[2]}"
[ "$(field "${UI[3]}" boss_felled)" -ge 2 ] || fail "the hydra was not brought down: ${UI[3]}"
[ "$(field "${UI[4]}" boss_felled)" -ge 3 ] || fail "the dragon was not brought down: ${UI[4]}"
[ "$(grep -c '^Saved screenshot' "$LOG")" -eq 6 ] || fail "missing screenshots"
echo "UI boss falls screenshot test OK: $OUT"
