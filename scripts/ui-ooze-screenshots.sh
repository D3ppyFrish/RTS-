#!/usr/bin/env bash
# Scripted-input screenshot test for the oozes (CombatSystem.Oozes.cs, OozeRenderer.cs). Seed 1234 in test mode: on the
# open grass east of the west start a wild great ooze is put down by two of the west's workers. It swallows one whole
# (swallowed >= 1: the worker curled up inside the swollen jelly); then spearmen come and cut it down, and it splits into
# oozes (ooze_splits >= 1: the pieces thrown apart with a spray of slime), the worker let out alive; then mages burn some
# away (ooze_burnt >= 1: boiled off in steam and embers), three more put down with them, for the spearmen can be done with
# the first one's before the mages get a shot in. What is drawn of it is counted too: the jelly's skin worked out
# (jelly_skins), the worker struggling inside (jelly_struggling), its two halves drawn apart (ooze_partings), one crusting
# over in steam (ooze_boils, ooze_steamed), slime on the ground (slime).
# Saves PNGs to OUT_DIR and fails if the UI state is not as expected.
# Usage: scripts/ui-ooze-screenshots.sh [OUT_DIR]
set -euo pipefail
OUT="$(realpath -m "${1:-screenshots/ui}")"
mkdir -p "$OUT"
cd "$(dirname "$0")/.."
dotnet build game/Game.csproj -v q -nologo >/dev/null
[ -d game/.godot ] || godot --headless --path game --import >/dev/null 2>&1 || true

fail() { echo "UI ooze test failed: $1" >&2; exit 1; }
field() { [[ "$1" =~ (^| )$2=([^ ]+) ]] && echo "${BASH_REMATCH[2]}"; }

STEPS="
wait 20
camera 166,404 30 45 16
wait 5
spawn worker 164,404 2 0
spawn great_ooze 168,404 1 7
ticks 2
key escape
key f1
untilooze swallow 1 1800
ticks 20
print
camera 166,404 20 38 9
wait 4
shot $OUT/ui-ooze-swallowed.png
spawn spearman 163,402 5 0
untilooze split 1 2400
ticks 3
print
shot $OUT/ui-ooze-split.png
spawn ooze 171,399 3 7
spawn mage 166,399 3 0
untilooze burn 1 2400
ticks 6
print
shot $OUT/ui-ooze-burnt.png
"
LOG="$OUT/ui-ooze.log"
xvfb-run -a -s "-screen 0 1600x900x24" \
  godot --path game --rendering-driver opengl3 -- --test-mode ${RTS_ARGS:-} --input="$STEPS" 2>&1 \
  | grep -E "^(UI|Saved|Screenshot|Input script)" > "$LOG"
grep -oE "^(Saved.*|Input script.*)|(oozes_drawn|oozes|ooze_splits|ooze_burnt|swallowed|swallowed_total|swallowed_freed|splits_drawn|burns_drawn|slime|jelly_skins|jelly_struggling|ooze_swallows|ooze_partings|ooze_boils|ooze_steamed)=[^ ]+" "$LOG" | tr "\n" " "; echo
! grep -q '^Input script' "$LOG" || fail "a scripted step found nothing to click or waited in vain"
mapfile -t UI < <(grep '^UI ' "$LOG")
[ "${#UI[@]}" -eq 3 ] || fail "expected 3 UI lines, got ${#UI[@]}"
[ "$(field "${UI[0]}" swallowed_total)" -ge 1 ] && [ "$(field "${UI[0]}" oozes_drawn)" -ge 1 ] || fail "the ooze swallowed no one, or is not drawn: ${UI[0]}"
[ "$(field "${UI[0]}" jelly_skins)" -ge 1 ] && [ "$(field "${UI[0]}" ooze_swallows)" -ge 1 ] && [ "$(field "${UI[0]}" jelly_struggling)" -ge 1 ] && [ "$(field "${UI[0]}" slime)" -ge 1 ] || fail "no jelly closed over the worker struggling in it: ${UI[0]}"
[ "$(field "${UI[1]}" ooze_splits)" -ge 1 ] && [ "$(field "${UI[1]}" splits_drawn)" -ge 1 ] || fail "the ooze did not split: ${UI[1]}"
[ "$(field "${UI[1]}" ooze_partings)" -ge 1 ] || fail "its halves were not drawn apart: ${UI[1]}"
[ "$(field "${UI[2]}" ooze_burnt)" -ge 1 ] && [ "$(field "${UI[2]}" burns_drawn)" -ge 1 ] || fail "no ooze was burnt away: ${UI[2]}"
[ "$(field "${UI[2]}" ooze_boils)" -ge 1 ] && [ "$(field "${UI[2]}" ooze_steamed)" -ge 1 ] || fail "no ooze crusted over in steam: ${UI[2]}"
for f in swallowed split burnt; do [ -f "$OUT/ui-ooze-$f.png" ] || fail "missing ui-ooze-$f.png"; done
echo "UI ooze screenshot test OK: $OUT"
