#!/usr/bin/env bash
# Scripted-input screenshot test for the living wilds (MonsterSystem.Wilds.cs). Seed 1234 in test mode, on the open
# grass east of the west start: a wolf pack and a boar herd are put down 16 columns apart, and their grounds meet, so
# they fight it out with nobody else near (a feud). Later, the winners have fed on their kills or taken the losers'
# den. Saves PNGs to OUT_DIR and fails if the UI state is not as expected.
# Usage: scripts/ui-living-wilds-screenshots.sh [OUT_DIR]
set -euo pipefail
OUT="$(realpath -m "${1:-screenshots/ui}")"
mkdir -p "$OUT"
cd "$(dirname "$0")/.."
dotnet build game/Game.csproj -v q -nologo >/dev/null
[ -d game/.godot ] || godot --headless --path game --import >/dev/null 2>&1 || true

fail() { echo "UI living wilds test failed: $1" >&2; exit 1; }
field() { [[ "$1" =~ (^| )$2=([^ ]+) ]] && echo "${BASH_REMATCH[2]}"; }

# Seed 1234, west start: town hall at 128..134 x 381..387; open grass east of it.
STEPS="
wait 20
print
lair wolf 172,404
lair boar 188,404
ticks 2
key f1
key f5
camera 180,404 35 50 26
wait 5
print
ticks 50
camera 180,404 35 45 16
wait 5
print
shot $OUT/ui-wilds-feud.png
ticks 900
camera 182,404 35 50 26
wait 5
print
shot $OUT/ui-wilds-after.png
"
LOG="$OUT/ui-living-wilds.log"
xvfb-run -a -s "-screen 0 1600x900x24" \
  godot --path game --rendering-driver opengl3 -- --test-mode --input="$STEPS" 2>&1 \
  | grep -E "^(UI|Saved|Screenshot|Input script)" | tee "$LOG"

! grep -q '^Input script' "$LOG" || fail "a scripted step failed: $(grep '^Input script' "$LOG")"
mapfile -t UI < <(grep '^UI ' "$LOG")
[ "${#UI[@]}" -eq 4 ] || fail "expected 4 UI lines, got ${#UI[@]}"
[ "$(field "${UI[1]}" lairs)" -ge $(( $(field "${UI[0]}" lairs) + 2 )) ] || fail "the wolf and boar lairs were not put down: ${UI[1]}"
# The two kinds come to blows on their own.
[ "$(field "${UI[2]}" wild_feuding)" -ge 2 ] || fail "the wolves and boars are not fighting: ${UI[2]}"
# Somebody won: kills of the rivals counted (feeding the winners), or a den taken.
[ "$(field "${UI[3]}" wild_kills)" -ge 1 ] || fail "no beast fell in the feud: ${UI[3]}"
[ "$(grep -c '^Saved screenshot' "$LOG")" -eq 2 ] || fail "missing screenshots"
echo "UI living wilds screenshot test OK: $OUT"
