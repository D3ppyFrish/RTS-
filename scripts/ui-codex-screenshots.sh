#!/usr/bin/env bash
# Scripted-input screenshot test for the Encyclopedia (issue #412). On the start screen, with the Deepfolk picked, the
# Encyclopedia button opens it on the Deepfolk's units (their own skitterlings in place of spearmen). Typing "cavalry"
# in the search narrows the list; a link on the skitterling's page (its brood chamber) opens that building in the
# Buildings tab, and Back returns. Close shuts it. Then a match starts, and in it F1 opens it on your own faction: the
# Techs tab shows a tech's page with what it unlocks. Esc shuts it.
# Saves PNGs to OUT_DIR and fails if the UI state is not as expected.
# Usage: scripts/ui-codex-screenshots.sh [OUT_DIR]
set -euo pipefail
OUT="$(realpath -m "${1:-screenshots/ui}")"
mkdir -p "$OUT"
cd "$(dirname "$0")/.."
dotnet build game/Game.csproj -v q -nologo >/dev/null
[ -d game/.godot ] || godot --headless --path game --import >/dev/null 2>&1 || true

fail() { echo "UI codex test failed: $1" >&2; exit 1; }
field() { [[ "$1" =~ (^| )$2=([^ ]+) ]] && echo "${BASH_REMATCH[2]}"; }

STEPS="
wait 10
clickui start_deepfolk
wait 3
clickui start_codex
wait 3
print
showui codex_entry_skitterling
wait 2
clickui codex_entry_skitterling
wait 3
print
shot $OUT/ui-codex-units.png
clickui codex_link_brood_chamber
wait 3
print
shot $OUT/ui-codex-building.png
clickui codex_back
wait 3
print
clickui codex_search
type cavalry
wait 3
print
shot $OUT/ui-codex-search.png
clickui codex_close
wait 3
print
clickui start_button
waitmatch
wait 10
key f1
wait 3
clickui codex_tab_techs
wait 3
showui codex_entry_masonry
wait 2
clickui codex_entry_masonry
wait 3
print
shot $OUT/ui-codex-match.png
key escape
wait 3
print
"
LOG="$OUT/ui-codex.log"
xvfb-run -a -s "-screen 0 1600x900x24" \
  godot --path game --rendering-driver opengl3 -- --menu --seed=1234 --input="$STEPS" 2>&1 \
  | grep -E "^(UI|Saved|Screenshot|Input script)" | tee "$LOG"

! grep -q '^Input script' "$LOG" || fail "a scripted step failed: $(grep '^Input script' "$LOG")"
mapfile -t UI < <(grep '^UI ' "$LOG")
[ "${#UI[@]}" -eq 8 ] || fail "expected 8 UI lines, got ${#UI[@]}"
[ "$(field "${UI[0]}" codex)" = 1 ] && [ "$(field "${UI[0]}" codex_faction)" = deepfolk ] && [ "$(field "${UI[0]}" codex_tab)" = units ] \
  || fail "the Encyclopedia button did not open it on the Deepfolk's units: ${UI[0]}"
ALL="$(field "${UI[0]}" codex_entries)"
[ "$ALL" -ge 5 ] || fail "too few Deepfolk units listed: ${UI[0]}"
[ "$(field "${UI[1]}" codex_page)" = skitterling ] || fail "clicking the skitterling did not open its page: ${UI[1]}"
[ "$(field "${UI[2]}" codex_tab)" = buildings ] && [ "$(field "${UI[2]}" codex_page)" = brood_chamber ] \
  || fail "the brood chamber link did not open its page: ${UI[2]}"
[ "$(field "${UI[3]}" codex_tab)" = units ] && [ "$(field "${UI[3]}" codex_page)" = skitterling ] \
  || fail "Back did not return to the skitterling: ${UI[3]}"
SOME="$(field "${UI[4]}" codex_entries)"
[ "$SOME" -ge 1 ] && [ "$SOME" -lt "$ALL" ] || fail "searching for cavalry did not narrow the list ($ALL): ${UI[4]}"
[ "$(field "${UI[5]}" codex)" = 0 ] || fail "Close did not shut it: ${UI[5]}"
[ "$(field "${UI[6]}" screen)" = match ] && [ "$(field "${UI[6]}" codex)" = 1 ] && [ "$(field "${UI[6]}" codex_faction)" = deepfolk ] \
  && [ "$(field "${UI[6]}" codex_tab)" = techs ] && [ "$(field "${UI[6]}" codex_page)" = masonry ] \
  || fail "F1 in the match did not open it on your faction's techs: ${UI[6]}"
[ "$(field "${UI[7]}" codex)" = 0 ] || fail "Esc did not shut it: ${UI[7]}"
[ "$(grep -c '^Saved screenshot' "$LOG")" -eq 4 ] || fail "missing screenshots"
echo "UI codex test passed: $ALL Deepfolk units, $SOME for cavalry"
