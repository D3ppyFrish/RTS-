#!/usr/bin/env bash
# Scripted-input screenshot test for the bosses' telegraphed moves shown in their bodies (UnitRenderer.Moves.cs;
# Detail/DetailedUnits.Moves.cs for those on two legs and the dragon, DetailedUnits.BeastMoves.cs for the hydra, the war
# mammoth, the swamp leviathan and the brood mother) with what they throw (CombatRenderer.Throws.cs), spit and plough up
# (CombatRenderer.Spouts.cs) and call up out of the ground (CombatRenderer.Upheavals.cs): each move of data/units.json is a wind-up as long as the rules make it, a blow that lands on the tick the rules land
# it, and a slump for as long as the boss is cracked open.
# First every such boss goes through its own moves in turn (--lab=moves), and each look must be drawn wound up and
# landed (moves_wound, moves_landed), boulders thrown, fire poured out and fire rained (boss_boulders, boss_fires,
# boss_firerains), and dead hands, roots, a shadow claw, briars and moonfire called up and the ground broken (boss_hands,
# boss_roots, boss_claws, boss_briars, boss_moonfires, boss_breaks); in a second row the four beasts the same, with venom
# and acid, a wave of mud and a volley (boss_spews, boss_mudwaves, boss_volleys). Then a real fight in test mode (seed 1234): a wild stone giant set down by knights slams the ground,
# and, wounded, throws a boulder, each drawn as the match says it does. Last, with --moves=off, none is drawn and the
# bosses stand on guard behind their rings as before. Saves PNGs to OUT_DIR and fails if the UI state is not as expected.
# Usage: scripts/ui-boss-moves-screenshots.sh [OUT_DIR]
set -euo pipefail
OUT="$(realpath -m "${1:-screenshots/boss-moves}")"
mkdir -p "$OUT"
cd "$(dirname "$0")/.."
dotnet build game/Game.csproj -v q -nologo >/dev/null
[ -d game/.godot ] || godot --headless --path game --import >/dev/null 2>&1 || true

fail() { echo "UI boss moves test failed: $1" >&2; exit 1; }
field() { [[ "$1" =~ (^| )$2=([^ ]+) ]] && echo "${BASH_REMATCH[2]}"; }
# count FIELD_VALUE LOOK: how many of a look a "look:count,look:count" list has.
count() { [[ ",$1" =~ ,$2:([0-9]+) ]] && echo "${BASH_REMATCH[1]}" || echo 0; }

run() { # run LOG MODELS STEPS [EXTRA ARGS...]
  local log=$1 models=$2 steps=$3
  shift 3
  xvfb-run -a -s "-screen 0 1600x900x24" \
    godot --path game --rendering-driver opengl3 -- --hud=off --plants=off --world=512x64x512 --units=0 --focus=100,276 \
      --lab=moves:$models --lab-gap=6 --input="$steps" "$@" 2>&1 \
    | grep -E "^(UI|Saved|Screenshot|Input script|Lab)" | tee "$log"
  ! grep -q '^Input script' "$log" || fail "a scripted step failed: $(grep '^Input script' "$log")"
}

looks() { # looks UI_LINE LOOK...: each must be drawn wound up and landed.
  local wound landed look line=$1
  wound="$(field "$line" moves_wound)" landed="$(field "$line" moves_landed)"
  shift
  for look in "$@"; do
    [ "$(count "$wound" "$look")" -ge 1 ] || fail "no boss was drawn winding up a $look: $wound"
    [ "$(count "$landed" "$look")" -ge 1 ] || fail "no boss was drawn landing a $look: $landed"
  done
}
drawn() { # drawn UI_LINE FIELD LEAST WHAT
  [ "$(field "$1" "$2")" -ge "$3" ] || fail "$4: $1"
}

# The longest round, the iron colossus's three moves, is under 15 seconds.
LOG="$OUT/ui-boss-moves.log"
run "$LOG" stone_giant,iron_colossus,dragon,bone_colossus,elder_treant,rune_golem,shadow_oni,erlking "
wait 20
lab 24 14 12 -2.5 1.6
ticks 20
shot $OUT/ui-boss-moves-1.png
ticks 280
print
shot $OUT/ui-boss-moves-2.png
"
mapfile -t UI < <(grep '^UI ' "$LOG")
[ "${#UI[@]}" -eq 1 ] || fail "expected 1 UI line from the lab, got ${#UI[@]}"
looks "${UI[0]}" sweep boughs slam hammer quake stamp hurl thrust drag roots grip thorns calldown blast breath tail firerain
drawn "${UI[0]}" boss_boulders 2 "the stone giant and the rune golem threw no boulders"
drawn "${UI[0]}" boss_fires 2 "no fire out of the furnace and the dragon's mouth"
drawn "${UI[0]}" boss_firerains 1 "the dragon rained no fire"
drawn "${UI[0]}" boss_hands 1 "no dead hands came up for the bone colossus"
drawn "${UI[0]}" boss_roots 1 "no roots came up for the elder treant"
drawn "${UI[0]}" boss_claws 1 "no claw closed for the shadow oni"
drawn "${UI[0]}" boss_briars 1 "no thorns shot up round the Erlking"
drawn "${UI[0]}" boss_moonfires 1 "no moonfire came down for the Erlking"
drawn "${UI[0]}" boss_breaks 5 "the heavy blows did not break the ground"
[ "$(grep -c '^Saved screenshot' "$LOG")" -eq 2 ] || fail "missing screenshots"

LOG4="$OUT/ui-boss-moves-beasts.log"
run "$LOG4" hydra,war_mammoth,swamp_leviathan,brood_mother "
wait 20
lab 24 16 12 -0.5 1.6
ticks 20
shot $OUT/ui-boss-moves-beasts-1.png
ticks 270
print
shot $OUT/ui-boss-moves-beasts-2.png
"
mapfile -t UI < <(grep '^UI ' "$LOG4")
[ "${#UI[@]}" -eq 1 ] || fail "expected 1 UI line from the beasts, got ${#UI[@]}"
looks "${UI[0]}" bites spit trample toss volley lash wrench churn thrash shear spray
drawn "${UI[0]}" boss_spews 2 "the hydra and the brood mother spat nothing"
drawn "${UI[0]}" boss_mudwaves 1 "the swamp leviathan threw up no mud"
drawn "${UI[0]}" boss_volleys 1 "no arrows came off the war mammoth's back"
drawn "${UI[0]}" boss_breaks 1 "the war mammoth did not break the ground"
[ "$(grep -c '^Saved screenshot' "$LOG4")" -eq 2 ] || fail "missing screenshots"

# A real fight: knights on the open grass south-east of the west start and a wild stone giant seven columns south of them.
STEPS="
wait 20
camera 166,404 30 50 30
wait 5
spawn knight 164,402 8 0
spawn stone_giant 166,409 1 7
ticks 2
key escape
key f1
dragworld 160,g,398 168,g,405
key v
clickworld 166,g,409 right
untilboss windup:slam 1200
lookboss 200 26 14
ticks 8
print
shot $OUT/ui-boss-moves-slam.png
untilboss landed:slam 200
ticks 2
print
hurtboss
untilboss windup:boulder 900
lookboss 235 24 15
ticks 10
print
shot $OUT/ui-boss-moves-boulder.png
untilboss landed:boulder 200
ticks 2
print
"
LOG2="$OUT/ui-boss-moves-fight.log"
xvfb-run -a -s "-screen 0 1600x900x24" \
  godot --path game --rendering-driver opengl3 -- --test-mode ${RTS_ARGS:-} --input="$STEPS" 2>&1 \
  | grep -E "^(UI|Saved|Screenshot|Input script)" | tee "$LOG2"
! grep -q '^Input script' "$LOG2" || fail "a scripted step found nothing to click or waited in vain: $(grep '^Input script' "$LOG2")"
mapfile -t UI < <(grep '^UI ' "$LOG2")
[ "${#UI[@]}" -eq 4 ] || fail "expected 4 UI lines from the fight, got ${#UI[@]}"
[ "$(count "$(field "${UI[0]}" moves_wound)" slam)" -ge 1 ] || fail "the giant was not drawn winding up the slam the match says it is: ${UI[0]}"
[ "$(count "$(field "${UI[1]}" moves_landed)" slam)" -ge 1 ] || fail "the giant was not drawn landing its slam: ${UI[1]}"
drawn "${UI[1]}" boss_breaks 1 "the giant's slam did not break the ground"
[ "$(count "$(field "${UI[2]}" moves_wound)" hurl)" -ge 1 ] || fail "the wounded giant was not drawn tearing up a boulder: ${UI[2]}"
[ "$(count "$(field "${UI[3]}" moves_landed)" hurl)" -ge 1 ] || fail "the giant was not drawn throwing its boulder: ${UI[3]}"
[ "$(field "${UI[3]}" boss_boulders)" -ge 1 ] || fail "no boulder flew: ${UI[3]}"
[ "$(grep -c '^Saved screenshot' "$LOG2")" -eq 2 ] || fail "missing screenshots"

# With --moves=off they stand on guard, whatever their rings say.
LOG3="$OUT/ui-boss-moves-off.log"
run "$LOG3" stone_giant,war_mammoth "
wait 20
lab 24 14 8 0 1.6
ticks 60
print
shot $OUT/ui-boss-moves-off.png
" --moves=off
mapfile -t UI < <(grep '^UI ' "$LOG3")
[ "${#UI[@]}" -eq 1 ] || fail "expected 1 UI line with the moves off, got ${#UI[@]}"
[ "$(field "${UI[0]}" moves_wound)" = "none" ] || fail "a move was drawn with --moves=off: ${UI[0]}"
[ "$(field "${UI[0]}" boss_boulders)" = "0" ] || fail "a boulder was thrown with --moves=off: ${UI[0]}"
[ "$(field "${UI[0]}" boss_breaks)" = "0" ] || fail "the ground broke with --moves=off: ${UI[0]}"
[ "$(grep -c '^Saved screenshot' "$LOG3")" -eq 1 ] || fail "missing screenshots"
echo "UI boss moves screenshot test OK: $OUT"
