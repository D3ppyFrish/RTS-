#!/usr/bin/env bash
# Scripted-input screenshot test for the kraken (MonsterSystem.Kraken.cs, KrakenRenderer.cs), in test mode: a fishing
# boat and two schooners of yours are put down off the north coast, and a kraken further out in the sea, which hunts
# five seconds later. It glides under the water
# to the boats, its arms rise round them in a warning ring, close on one and grip it, the schooners shoot it, and it
# drags a boat under. Then it is hurt badly and flees in a cloud of ink from the next one it has, and is killed: its arms
# fall slack. Saves PNGs to OUT_DIR and fails if the UI state is not as expected or the arms did not do all that.
# Usage: scripts/ui-kraken-screenshots.sh [OUT_DIR]
set -euo pipefail
OUT="$(realpath -m "${1:-screenshots/kraken}")"
mkdir -p "$OUT"
cd "$(dirname "$0")/.."
dotnet build game/Game.csproj -v q -nologo >/dev/null
[ -d game/.godot ] || godot --headless --path game --import >/dev/null 2>&1 || true

fail() { echo "UI kraken test failed: $1" >&2; exit 1; }
field() { [[ "$1" =~ (^| )$2=([^ ]+) ]] && echo "${BASH_REMATCH[2]}"; }

# Seed 1234: the north sea is open water up to z = 42, the beach running along it from z = 43 at x = 286..330. The
# boats are put down out at sea off the beach at x = 300; the kraken further out at (300, 10).
STEPS="
wait 20
camera 300,30 24 50 30
wait 5
spawn fishing_boat 292,34
spawn schooner 302,30
spawn schooner 313,33
ticks 5
print
clickui test_tab_place
clickui test_cat_lair
select test_item Kraken
clickui test_place
clickworld 300,g,10
key escape
key f1
ticks 10
print
untilkraken hunting
ticks 30
lookkraken 30 50 34
wait 3
shot $OUT/ui-kraken-hunting.png
untilkraken rising
print
ticks 12
key space
lookkraken 30 45 30
wait 6
shot $OUT/ui-kraken-rising.png
key space
untilkraken gripping
ticks 40
key space
lookkraken 80 40 24
wait 6
shot $OUT/ui-kraken-gripping.png
print
key space
untilkraken sunk 2400
ticks 15
lookkraken 80 40 24
wait 3
shot $OUT/ui-kraken-dragged.png
print
untilkraken gripping 2400
ticks 30
lookkraken 80 34 20
hurtkraken
ticks 16
shot $OUT/ui-kraken-ink.png
print
killkraken
ticks 80
shot $OUT/ui-kraken-dead.png
print
"
LOG="$OUT/ui-kraken.log"
xvfb-run -a -s "-screen 0 1600x900x24" \
  godot --path game --rendering-driver opengl3 -- --test-mode --input="$STEPS" 2>&1 \
  | grep -E "^(UI|Saved|Screenshot|Input script)" | tee "$LOG"

! grep -q '^Input script' "$LOG" || fail "a scripted step failed: $(grep '^Input script' "$LOG")"
mapfile -t UI < <(grep '^UI ' "$LOG")
[ "${#UI[@]}" -eq 7 ] || fail "expected 7 UI lines, got ${#UI[@]}"
[ "$(field "${UI[0]}" ships)" -eq 3 ] || fail "three boats were put down: ${UI[0]}"
[ "$(field "${UI[1]}" kraken_state)" != none ] || fail "a kraken was put down: ${UI[1]}"
[ "$(field "${UI[2]}" kraken_state)" = rising ] || fail "the kraken rose round a boat: ${UI[2]}"
[ "$(field "${UI[3]}" kraken_gripping)" -eq 1 ] || fail "the kraken gripped a boat: ${UI[3]}"
[ "$(field "${UI[4]}" kraken_sunk)" -ge 1 ] || fail "the kraken dragged a boat under: ${UI[4]}"
# What its arms were drawn doing.
at_least() { [ "$(field "${UI[$1]}" "$2")" -ge "$3" ] || fail "$2 at least $3, $4: ${UI[$1]}"; }
at_least 3 krakens_drawn 1 "it is drawn"
at_least 3 kraken_arms 8 "its arms broke the surface"
at_least 3 kraken_wraps 2 "arms went round the hull"
at_least 4 kraken_pulls 3 "it pulled at the boat it held"
at_least 4 kraken_lashed 1 "a free arm came down"
at_least 4 kraken_drags 1 "it took the boat under"
[ "$(field "${UI[4]}" kraken_deaths)" -eq 0 ] || fail "it was not dead yet: ${UI[4]}"
at_least 5 kraken_ink 1 "it fled in ink"
at_least 6 kraken_deaths 1 "it was killed"
[ "$(field "${UI[6]}" kraken_slack)" -eq 8 ] || fail "all its arms fell slack: ${UI[6]}"
for f in hunting rising gripping dragged ink dead; do
  [ -s "$OUT/ui-kraken-$f.png" ] || fail "missing screenshot ui-kraken-$f.png"
done
echo "UI kraken test passed"
