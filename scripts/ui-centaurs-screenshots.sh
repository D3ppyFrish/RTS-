#!/usr/bin/env bash
# Scripted-input screenshot test for centaurs with an upper body of their own (Detail/DetailedUnits.Centaurs.cs).
# In test mode three centaur lancers are sent at three knights from far enough off to charge them, and three centaur
# archers shoot at spearmen coming for them, all of it seen from close by. Counted: every centaur drawn with an upper
# body on a person's bones, strings drawn back, lances driven in, and lances stopped on a shield or a sword.
# The same fight with --rider-arms=off draws every centaur in one piece, as before. The rules fight the same fight
# either way. Saves PNGs to OUT_DIR and fails if the UI state is not as expected.
# Usage: scripts/ui-centaurs-screenshots.sh [OUT_DIR]
set -euo pipefail
OUT="$(realpath -m "${1:-screenshots/centaurs}")"
mkdir -p "$OUT"
cd "$(dirname "$0")/.."
dotnet build game/Game.csproj -v q -nologo >/dev/null
[ -d game/.godot ] || godot --headless --path game --import >/dev/null 2>&1 || true

fail() { echo "UI centaurs test failed: $1" >&2; exit 1; }
field() { [[ "$1" =~ (^| )$2=([^ ]+) ]] && echo "${BASH_REMATCH[2]}"; }

# Seed 1234, the open grass east of the west start. The archers are shooting within a second; the lancers have 16
# columns to run, and are into the knights within three.
STEPS="
wait 20
camera 168,400 20 46 12
key f1
key f5
wait 2
spawn centaur_lancer 154,394 3 0
spawn knight 170,394 4 1
spawn centaur_archer 160,401 3 0
spawn spearman 171,401 3 1
wait 2
charge 0 154,394 170,394
camera 165,395 15 26 8
ticks 2
print
ticks 30
shot $OUT/ui-centaurs-draw.png
ticks 30
shot $OUT/ui-centaurs-fight.png
ticks 130
print
"
run() {
  xvfb-run -a -s "-screen 0 1600x900x24" \
    godot --path game --rendering-driver opengl3 -- --test-mode --hud=off --plants=off "$@" --input="$STEPS" 2>&1 \
    | grep -E "^(UI|Saved|Screenshot|Input script)"
}
LOG="$OUT/ui-centaurs.log"
run | tee "$LOG"
! grep -q '^Input script' "$LOG" || fail "a scripted step failed: $(grep '^Input script' "$LOG")"
mapfile -t UI < <(grep '^UI ' "$LOG")
[ "${#UI[@]}" -eq 2 ] || fail "expected 2 UI lines, got ${#UI[@]}"
[ "$(field "${UI[0]}" centaurs)" -eq 6 ] || fail "expected 6 centaurs on bones: ${UI[0]}"
[ "$(field "${UI[0]}" centaur_men)" -eq 6 ] || fail "expected 6 centaurs with an upper body of their own: ${UI[0]}"
[ "$(field "${UI[1]}" centaur_draws)" -ge 10 ] || fail "no archer was drawn with its string back: ${UI[1]}"
[ "$(field "${UI[1]}" centaur_thrusts)" -ge 10 ] || fail "no lancer was drawn driving its lance in: ${UI[1]}"
[ "$(field "${UI[1]}" centaur_stops)" -ge 1 ] || fail "no centaur's blow was stopped: ${UI[1]}"
[ "$(field "${UI[1]}" held_arrows)" -ge 1 ] || fail "no arrow was drawn in a hand: ${UI[1]}"
[ "$(grep -c '^Saved screenshot' "$LOG")" -eq 2 ] || fail "missing screenshots"

# In one piece each, the same blows struck.
OFF="$OUT/ui-centaurs-off.log"
STEPS="$(grep -v '^shot' <<<"$STEPS")"
run --rider-arms=off | tee "$OFF"
! grep -q '^Input script' "$OFF" || fail "a scripted step failed with --rider-arms=off: $(grep '^Input script' "$OFF")"
mapfile -t UI < <(grep '^UI ' "$OFF")
[ "${#UI[@]}" -eq 2 ] || fail "expected 2 UI lines with --rider-arms=off, got ${#UI[@]}"
[ "$(field "${UI[1]}" centaur_blows)" -ge 20 ] || fail "too few blows with --rider-arms=off: ${UI[1]}"
for f in centaur_men centaur_draws centaur_thrusts centaur_wards centaur_stops; do
  [ "$(field "${UI[1]}" $f)" -eq 0 ] || fail "$f counted with --rider-arms=off: ${UI[1]}"
done
echo "UI centaurs screenshot test OK: $OUT"
