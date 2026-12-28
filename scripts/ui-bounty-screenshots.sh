#!/usr/bin/env bash
# Scripted-input screenshot test for bounties on monsters (Units/BountySystem.cs, BountyBoard.cs, BountyRenderer.cs).
# Seed 1234 in test mode: on the open grass east of the west start a wild stone giant falls on three of the west's spearmen.
# Once it has done enough harm a bounty is posted on it (bounties >= 1: the bounty board under the top bar, a gold coin
# and its price over the beast); then, wounded (hurtbounty), spearmen and archers bring it down, and the bounty is claimed (bounties_claimed >= 1: gold
# coins burst from where it fell and the BOUNTY CLAIMED banner flies).
# Saves PNGs to OUT_DIR and fails if the UI state is not as expected.
# Usage: scripts/ui-bounty-screenshots.sh [OUT_DIR]
set -euo pipefail
OUT="$(realpath -m "${1:-screenshots/ui}")"
mkdir -p "$OUT"
cd "$(dirname "$0")/.."
dotnet build game/Game.csproj -v q -nologo >/dev/null
[ -d game/.godot ] || godot --headless --path game --import >/dev/null 2>&1 || true

fail() { echo "UI bounty test failed: $1" >&2; exit 1; }
field() { [[ "$1" =~ (^| )$2=([^ ]+) ]] && echo "${BASH_REMATCH[2]}"; }

STEPS="
wait 20
camera 166,404 30 45 16
wait 5
spawn spearman 164,404 3 0
spawn stone_giant 169,404 1 7
ticks 2
key escape
key f1
key f5
untilbounty posted 1 2400
ticks 30
print
lookbounty 30 38 15
wait 4
shot $OUT/ui-bounty-posted.png
hurtbounty
spawn spearman bounty 16 0
spawn archer bounty 8 0
untilbounty claimed 1 3600
lookbounty 30 40 16
ticks 4
print
shot $OUT/ui-bounty-claimed.png
"
LOG="$OUT/ui-bounty.log"
xvfb-run -a -s "-screen 0 1600x900x24" \
  godot --path game --rendering-driver opengl3 -- --test-mode ${RTS_ARGS:-} --input="$STEPS" 2>&1 \
  | grep -E "^(UI|Saved|Screenshot|Input script)" > "$LOG"
grep -oE "^(Saved.*|Input script.*)|(bounties|bounty_top|bounties_claimed|bounty_banner)=[^ ]+" "$LOG" | tr "\n" " "; echo
! grep -q '^Input script' "$LOG" || fail "a scripted step found nothing to click or waited in vain"
mapfile -t UI < <(grep '^UI ' "$LOG")
[ "${#UI[@]}" -eq 2 ] || fail "expected 2 UI lines, got ${#UI[@]}"
[ "$(field "${UI[0]}" bounties)" -ge 1 ] && [ "$(field "${UI[0]}" bounty_top)" -ge 1 ] || fail "no bounty was posted: ${UI[0]}"
[ "$(field "${UI[1]}" bounties_claimed)" -ge 1 ] && [ "$(field "${UI[1]}" bounty_banner)" -eq 1 ] || fail "the bounty was not claimed, or no banner flew: ${UI[1]}"
for f in posted claimed; do [ -f "$OUT/ui-bounty-$f.png" ] || fail "missing ui-bounty-$f.png"; done
echo "UI bounty screenshot test OK: $OUT"
