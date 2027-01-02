#!/usr/bin/env bash
# Scripted-input screenshot test for grand spells (src/Sim/Units/GrandSpellSystem.cs). In test mode as the Settlers (or
# FACTION, with its caster CASTER): a mage stands on open grass with enemy spearmen in front of it. Test mode readies the
# grand spell and gives the mana, the grand spell button on the top bar is pressed and the enemy clicked: the mage
# channels Meteor Storm while everyone sees its ring, then the stones fall burning out of the sky on the enemy.
# Saves PNGs to OUT_DIR and fails if the UI state is not as expected.
# Usage: [FACTION=kage CASTER=shadow_caster] scripts/ui-grandspell-screenshots.sh [OUT_DIR]
set -euo pipefail
OUT="$(realpath -m "${1:-screenshots/grandspell}")"
FACTION="${FACTION:-settlers}"
CASTER="${CASTER:-mage}"
mkdir -p "$OUT"
cd "$(dirname "$0")/.."
dotnet build game/Game.csproj -v q -nologo >/dev/null
[ -d game/.godot ] || godot --headless --path game --import >/dev/null 2>&1 || true

fail() { echo "UI grand spell test failed: $1" >&2; exit 1; }
field() { [[ "$1" =~ (^| )$2=([^ ]+) ]] && echo "${BASH_REMATCH[2]}"; }

# Open grass south-east of the west town hall (152..176 x 393..412).
STEPS="
wait 20
clickui test_tab_cheats
spawn $CASTER 150,401 1
spawn spearman 172,399 12 1
ticks 4
camera 162,401 330 44 26
wait 3
print
clickui test_grand_0
ticks 2
print
key f1
clickui grand_spell_button
wait 1
clickworld 172,g,400
ticks 40
print
shot $OUT/ui-grand-channel.png
ticks 48
print
shot $OUT/ui-grand-landing.png
ticks 30
shot $OUT/ui-grand-working.png
ticks 40
print
shot $OUT/ui-grand-after.png
"
LOG="$OUT/ui-grandspell.log"
xvfb-run -a -s "-screen 0 1600x900x24" \
  godot --path game --rendering-driver opengl3 -- --test-mode --factions=$FACTION,settlers --input="$STEPS" 2>&1 \
  | grep -E "^(UI|Saved|Screenshot|Input script)" | tee "$LOG"

! grep -q '^Input script' "$LOG" || fail "a scripted step failed: $(grep '^Input script' "$LOG")"
mapfile -t UI < <(grep '^UI ' "$LOG")
[ "${#UI[@]}" -eq 5 ] || fail "expected 5 UI lines, got ${#UI[@]}"
[ "$(field "${UI[1]}" grand_ready)" -eq 1 ] || fail "test mode did not ready the grand spell: ${UI[1]}"
[ "$(field "${UI[2]}" grand_begun)" -eq 1 ] || fail "the grand spell button and click began nothing: ${UI[2]}"
[ "$(field "${UI[2]}" grand_landed)" -eq 0 ] || fail "the grand spell landed with no channelling: ${UI[2]}"
[ "$(field "${UI[2]}" grand_drawn)" -ge 1 ] || fail "the ritual was not drawn: ${UI[2]}"
[ "$(field "${UI[3]}" grand_landed)" -eq 1 ] || fail "the grand spell never landed: ${UI[3]}"
[ "$(field "${UI[4]}" grand_wait)" -ge 1 ] || fail "the grand spell is not waiting after it landed: ${UI[4]}"
[ "$(grep -c '^Saved screenshot' "$LOG")" -eq 4 ] || fail "missing screenshots"
echo "UI grand spell screenshot test OK: $OUT"
