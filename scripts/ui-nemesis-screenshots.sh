#!/usr/bin/env bash
# Scripted-input screenshot test for nemeses (Units/NemesisSystem.cs, NemesisRenderer.cs, BountyBoard.cs, Alerts.cs).
# Seed 1234 in test mode: a stone giant's den on the open grass east of the west start, and a dozen of the west's archers
# shooting at it. Once it has lost a third of its hit points the archers are taken off the field: the giant lived through
# the fight, and after it is over (15 seconds) it rises as a named nemesis scarred by arrows (nemeses >= 1: the red
# NEMESIS burst and its name over it, the claw-mark scars on its body, its bounty posted at once). A second shot later,
# close up, shows the scars and the ring of menace round it.
# Saves PNGs to OUT_DIR and fails if the UI state is not as expected.
# Usage: scripts/ui-nemesis-screenshots.sh [OUT_DIR]
set -euo pipefail
OUT="$(realpath -m "${1:-screenshots/ui}")"
mkdir -p "$OUT"
cd "$(dirname "$0")/.."
dotnet build game/Game.csproj -v q -nologo >/dev/null
[ -d game/.godot ] || godot --headless --path game --import >/dev/null 2>&1 || true

fail() { echo "UI nemesis test failed: $1" >&2; exit 1; }
field() { [[ "$1" =~ (^| )$2=([^ ]+) ]] && echo "${BASH_REMATCH[2]}"; }

STEPS="
wait 20
camera 172,404 30 45 18
wait 5
lair stone_giant 178,404
ticks 2
spawn archer 169,401 16 0
ticks 2
key escape
key f1
key f5
untilscarred 30 3600
removeowner 0 archer
untilnemesis 1 1800
ticks 10
looknemesis 25 26 26
wait 1
print
shot $OUT/ui-nemesis-rises.png
wait 4
looknemesis 35 16 13
wait 2
print
shot $OUT/ui-nemesis-scars.png
"
LOG="$OUT/ui-nemesis.log"
xvfb-run -a -s "-screen 0 1600x900x24" \
  godot --path game --rendering-driver opengl3 -- --test-mode ${RTS_ARGS:-} --input="$STEPS" 2>&1 \
  | grep -E "^(UI|Saved|Screenshot|Input script)" > "$LOG"
grep -oE "^(Saved.*|Input script.*)|(nemeses|nemeses_risen|nemesis_rank|nemesis_scar|nemesis_bounty|nemeses_drawn|bounties)=[^ ]+" "$LOG" | tr "\n" " "; echo
! grep -q '^Input script' "$LOG" || fail "a scripted step found nothing to click or waited in vain"
mapfile -t UI < <(grep '^UI ' "$LOG")
[ "${#UI[@]}" -eq 2 ] || fail "expected 2 UI lines, got ${#UI[@]}"
[ "$(field "${UI[0]}" nemeses)" -ge 1 ] && [ "$(field "${UI[0]}" nemesis_scar)" = ranged ] || fail "no nemesis scarred by arrows rose: ${UI[0]}"
[ "$(field "${UI[0]}" nemesis_bounty)" -ge 1 ] || fail "the nemesis has no bounty: ${UI[0]}"
[ "$(field "${UI[1]}" nemeses_drawn)" -ge 1 ] || fail "the nemesis is not drawn: ${UI[1]}"
for f in rises scars; do [ -f "$OUT/ui-nemesis-$f.png" ] || fail "missing ui-nemesis-$f.png"; done
echo "UI nemesis screenshot test OK: $OUT"
