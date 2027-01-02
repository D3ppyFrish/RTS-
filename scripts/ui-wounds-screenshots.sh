#!/usr/bin/env bash
# Scripted-input screenshot test for wounds (UnitRenderer.Gore.cs, Detail/DetailedUnits.Gore.cs, BloodRenderer.Drops.cs).
# Five lanes of duels fought by the rules (--duels): the hurt are drawn with blood where they are hurt, whoever hurt them
# with blood on the blade, bad wounds spurt, and drops leave the wounds and lie on the grass. Then the lab's row of the
# wounded (--lab=hurt: one hurt in the leg, the body, an arm, the head, and all over) stands, walks, fights and the last
# has its head struck off: it limps, holds its wounds with a free hand, and the neck spurts. Then the same row with
# --gore=off: nobody is drawn bloody or limping. Saves PNGs to OUT_DIR and fails if the counts are not as expected.
# Usage: scripts/ui-wounds-screenshots.sh [OUT_DIR]
set -euo pipefail
OUT="$(realpath -m "${1:-screenshots/wounds}")"
mkdir -p "$OUT"
cd "$(dirname "$0")/.."
dotnet build game/Game.csproj -v q -nologo >/dev/null
[ -d game/.godot ] || godot --headless --path game --import >/dev/null 2>&1 || true

fail() { echo "UI wounds test failed: $1" >&2; exit 1; }
field() { [[ "$1" =~ (^| )$2=([^ ]+) ]] && echo "${BASH_REMATCH[2]}"; }

run() { # NAME ARGS... : the game played with the steps on stdin
  local log="$OUT/$1.log"; shift
  xvfb-run -a -s "-screen 0 1600x900x24" \
    godot --path game --rendering-driver opengl3 -- --hud=off "$@" --input="$(cat)" 2>&1 \
    | grep -E "^(UI|Saved|Screenshot|Input script)" | tee "$log" | cut -c1-200
  ! grep -q '^Input script' "$log" || fail "a scripted step failed: $(grep '^Input script' "$log")"
}

run duels --focus=140,404 --duels=sash_blade:healer:4,knight:militia:4,militia:archer:4,sash_blade:mage:4,knight:archer:4 <<< "
untilwound spurts 3 900
lookwounded 60 14 2.2
shot $OUT/ui-wounds-bleeding.png
ticks 60
lookwounded 340 14 2.2
shot $OUT/ui-wounds-duels.png
print
"
LAB="--world=512x64x512 --units=0 --focus=100,276 --lab=hurt:sash_blade,healer,mage,militia,archer --lab-gap=3"
run lab $LAB <<< "
untilwound limping 1 900
lab 60 12 4 2 0.5
shot $OUT/ui-wounds-limp.png
untilwound clutching 1 900
untilwound necks 1 900
ticks 6
lab 330 10 2 4 0.5
shot $OUT/ui-wounds-neck.png
print
"
run clean $LAB --gore=off <<< "
ticks 215
print
"

UI="$(grep '^UI ' "$OUT/duels.log")"
[ "$(field "$UI" bloodied)" -ge 4 ] || fail "the wounded are not bloody: bloodied=$(field "$UI" bloodied)"
[ "$(field "$UI" red_blades)" -ge 3 ] || fail "no blood on the blades that struck them: red_blades=$(field "$UI" red_blades)"
[ "$(field "$UI" most_blood_drops)" -ge 10 ] || fail "no blood drips from the wounds: most_blood_drops=$(field "$UI" most_blood_drops)"
[ "$(field "$UI" blood_spots)" -ge 20 ] || fail "what drips leaves no spots on the grass: blood_spots=$(field "$UI" blood_spots)"
UI="$(grep '^UI ' "$OUT/lab.log")"
[ "$(field "$UI" bloodied)" -eq 5 ] || fail "not all five of the lab's wounded are bloody: bloodied=$(field "$UI" bloodied)"
[ "$(field "$UI" limping)" -ge 2 ] || fail "those hurt in the leg do not limp: limping=$(field "$UI" limping)"
[ "$(field "$UI" clutching)" -ge 1 ] || fail "nobody holds a wound: clutching=$(field "$UI" clutching)"
UI="$(grep '^UI ' "$OUT/clean.log")"
for c in bloodied red_blades limping clutching necks_spurting; do
  [ "$(field "$UI" $c)" -eq 0 ] || fail "with --gore=off wounds still show: $c=$(field "$UI" $c)"
done
[ "$(cat "$OUT"/*.log | grep -c '^Saved screenshot')" -eq 4 ] || fail "missing screenshots"
echo "UI wounds screenshot test OK: $OUT"
