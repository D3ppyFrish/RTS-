#!/usr/bin/env bash
# Scripted-input screenshot test for the hydra's three heads on necks of their own: scripts/rig-beast.py's heads hint
# finds the three necks standing on its back, gives each two bones and a head, and the game moves each by itself.
# A hydra is put through everything in turn (--lab=reel): standing, walking, blows, a flinch, rearing over its kill
# and its death. It must be on a beast's bones with three heads on necks, and the frames a head was drawn thrown into
# its bite are counted, with those some of its heads were in their bite and others not (they bite one after the
# other, a different one leading each blow), and those a head was drawn going slack as it dies. Then one stands idle
# for twenty seconds, long enough for two of its heads to fall out with each other, which is counted too. Then, with
# --beasts=off, it is drawn in one piece as before. Saves PNGs to OUT_DIR and fails if the UI state is not as expected.
# Usage: scripts/ui-hydra-heads-screenshots.sh [OUT_DIR]
set -euo pipefail
OUT="$(realpath -m "${1:-screenshots/hydra-heads}")"
mkdir -p "$OUT"
cd "$(dirname "$0")/.."
dotnet build game/Game.csproj -v q -nologo >/dev/null
[ -d game/.godot ] || godot --headless --path game --import >/dev/null 2>&1 || true

fail() { echo "UI hydra heads test failed: $1" >&2; exit 1; }
field() { [[ "$1" =~ (^| )$2=([^ ]+) ]] && echo "${BASH_REMATCH[2]}"; }

run() { # run LOG MODE STEPS [EXTRA ARGS...]
  local log=$1 mode=$2 steps=$3
  shift 3
  xvfb-run -a -s "-screen 0 1600x900x24" \
    godot --path game --rendering-driver opengl3 -- --hud=off --plants=off --world=512x64x512 --units=0 --focus=100,276 \
      --lab=$mode:hydra --input="$steps" "$@" 2>&1 \
    | grep -E "^(UI|Saved|Screenshot|Input script|Lab)" | tee "$log"
  ! grep -q '^Input script' "$log" || fail "a scripted step failed: $(grep '^Input script' "$log")"
}

# A round of the reel is 12 seconds: standing, walking, four blows (the last a finishing one, which its heads strike
# all but together), two flinches, rearing over its kill, and its death.
LOG="$OUT/ui-hydra-heads.log"
run "$LOG" reel "
wait 20
lab 30 12 6 0 1
ticks 60
print
shot $OUT/ui-hydra-heads-reel-1.png
ticks 200
print
shot $OUT/ui-hydra-heads-reel-2.png
"
mapfile -t UI < <(grep '^UI ' "$LOG")
[ "${#UI[@]}" -eq 2 ] || fail "expected 2 UI lines from the reel, got ${#UI[@]}"
[ "$(field "${UI[0]}" beasts)" = "1" ] || fail "the hydra was not drawn on a beast's bones: ${UI[0]}"
[ "$(field "${UI[0]}" beast_heads)" = "3" ] || fail "expected three heads on necks of their own: ${UI[0]}"
walked=0
for gait in walks trots canters gallops; do walked=$((walked + $(field "${UI[1]}" beast_$gait))); done
[ "$walked" -gt 0 ] || fail "the hydra was not drawn walking on its legs: ${UI[1]}"
[ "$(field "${UI[1]}" head_bites)" -gt 0 ] || fail "no head was drawn thrown into its bite: ${UI[1]}"
[ "$(field "${UI[1]}" head_turns)" -gt 0 ] || fail "its heads were not drawn biting one after the other: ${UI[1]}"
[ "$(field "${UI[1]}" beast_blows)" -gt 0 ] || fail "the hydra was not drawn striking: ${UI[1]}"
[ "$(field "${UI[1]}" beast_falls)" -gt 0 ] || fail "the hydra was not drawn falling dead: ${UI[1]}"
[ "$(field "${UI[1]}" head_falls)" -gt 0 ] || fail "no head was drawn going slack as it died: ${UI[1]}"
[ "$(grep -c '^Saved screenshot' "$LOG")" -eq 2 ] || fail "missing screenshots"

# Standing idle: within twenty seconds one of the heads at its sides falls out with the one in the middle.
LOG2="$OUT/ui-hydra-heads-idle.log"
run "$LOG2" idle "
wait 20
lab 30 12 6 0 1
ticks 400
print
shot $OUT/ui-hydra-heads-idle.png
"
mapfile -t UI < <(grep '^UI ' "$LOG2")
[ "${#UI[@]}" -eq 1 ] || fail "expected 1 UI line from the idle hydra, got ${#UI[@]}"
[ "$(field "${UI[0]}" beast_heads)" = "3" ] || fail "expected three heads on necks of their own: ${UI[0]}"
[ "$(field "${UI[0]}" head_quarrels)" -gt 0 ] || fail "no two heads were drawn falling out in twenty seconds: ${UI[0]}"
[ "$(field "${UI[0]}" head_bites)" = "0" ] || fail "a head was drawn biting with nothing to bite: ${UI[0]}"
[ "$(grep -c '^Saved screenshot' "$LOG2")" -eq 1 ] || fail "missing screenshots"

# With --beasts=off it is given no bones: it is drawn in one piece, as before.
LOG3="$OUT/ui-hydra-heads-off.log"
run "$LOG3" reel "
wait 20
lab 30 12 6 0 1
ticks 20
print
shot $OUT/ui-hydra-heads-off.png
" --beasts=off
mapfile -t UI < <(grep '^UI ' "$LOG3")
[ "${#UI[@]}" -eq 1 ] || fail "expected 1 UI line with the bones off, got ${#UI[@]}"
[ "$(field "${UI[0]}" beasts)" = "0" ] || fail "the hydra was drawn on its bones with --beasts=off: ${UI[0]}"
[ "$(field "${UI[0]}" beast_heads)" = "0" ] || fail "heads on necks were counted with --beasts=off: ${UI[0]}"
[ "$(grep -c '^Saved screenshot' "$LOG3")" -eq 1 ] || fail "missing screenshots"
echo "UI hydra heads screenshot test OK: $OUT"
