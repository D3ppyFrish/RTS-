#!/usr/bin/env bash
# Scripted-input screenshot test for tails (Detail/DetailedUnits.Tails.cs). In test mode the Reptilians with every tech
# set scale guards and a raptor rider on Clan Kage's kunoichi, all of them with tails of their own: every tail is drawn
# on its bones and thrown round with its owner's blows. A killing blow on one of the brood takes only its tail (the
# rules' Shed tail): it falls to the ground and thrashes there, heard, and its owner fights on with a stump. Then the
# same fight with --tails=off: tails are shed as before (the rules know nothing of the look) and nothing of it is
# drawn. Saves PNGs to OUT_DIR and fails if the counts are not as expected.
# Usage: scripts/ui-tails-screenshots.sh [OUT_DIR]
set -euo pipefail
OUT="$(realpath -m "${1:-screenshots/tails}")"
mkdir -p "$OUT"
cd "$(dirname "$0")/.."
dotnet build game/Game.csproj -v q -nologo >/dev/null
[ -d game/.godot ] || godot --headless --path game --import >/dev/null 2>&1 || true

fail() { echo "UI tails test failed: $1" >&2; exit 1; }
field() { [[ "$1" =~ (^| )$2=([^ ]+) ]] && echo "${BASH_REMATCH[2]}"; }

run() { # NAME EXTRA_ARGS... : the fight, played with the steps on stdin
  local log="$OUT/$1.log"; shift
  xvfb-run -a -s "-screen 0 1600x900x24" \
    godot --path game --rendering-driver opengl3 -- --test-mode --factions=reptilians,kage --sound=on "$@" --input="$(cat)" 2>&1 \
    | grep -E "^(UI|Saved|Screenshot|Input script)" | tee "$log" | cut -c1-200
  ! grep -q '^Input script' "$log" || fail "a scripted step failed: $(grep '^Input script' "$log")"
}

FIGHT="
wait 20
clickui test_tab_world
clickui test_techs_0
ticks 4
key f1
spawn scale_guard 157,402 4
spawn raptor_rider 160,404 1
spawn kunoichi 159,398 12 1
camera 158,400 30 30 8
ticks 30
"
run tails <<< "$FIGHT
shot $OUT/ui-tails-fight.png
untiltail 3 1200
ticks 12
print
looktail 60 28 5
shot $OUT/ui-tails-shed.png
"
run still --tails=off <<< "$FIGHT
untiltail 3 1200
ticks 12
print
"

UI="$(grep '^UI ' "$OUT/tails.log")"
[ "$(field "$UI" tailed)" -ge 8 ] || fail "not everyone's tail is on its bones: tailed=$(field "$UI" tailed)"
[ "$(field "$UI" tail_lashes)" -ge 5 ] || fail "tails are not thrown round with their owners' blows: tail_lashes=$(field "$UI" tail_lashes)"
[ "$(field "$UI" tails_shed)" -ge 3 ] || fail "no tails were shed: tails_shed=$(field "$UI" tails_shed)"
# Fewer than were shed: one struck again and killed before the next frame is never seen without it.
[ "$(field "$UI" tails_dropped)" -ge 1 ] || fail "the tails shed were not left behind: tails_dropped=$(field "$UI" tails_dropped)"
[ "$(field "$UI" loose_tails)" -ge 1 ] || fail "the tails shed do not lie on the ground: loose_tails=$(field "$UI" loose_tails)"
[ "$(field "$UI" tail_stumps)" -ge 1 ] || fail "nobody was drawn with a stump: tail_stumps=$(field "$UI" tail_stumps)"
[[ "$(field "$UI" sound_kinds)" == *TailTear:* ]] || fail "a tail torn off was not heard: $(field "$UI" sound_kinds)"
UI="$(grep '^UI ' "$OUT/still.log")"
[ "$(field "$UI" tails_shed)" -ge 3 ] || fail "with --tails=off no tails were shed by the rules: tails_shed=$(field "$UI" tails_shed)"
for c in tailed tail_lashes tails_dropped loose_tails; do
  [ "$(field "$UI" $c)" -eq 0 ] || fail "with --tails=off tails still move: $c=$(field "$UI" $c)"
done
[ "$(grep -c '^Saved screenshot' "$OUT/tails.log")" -eq 2 ] || fail "missing screenshots"
echo "UI tails screenshot test OK: $OUT"
