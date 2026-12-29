#!/usr/bin/env bash
# Scripted-input screenshot test for mercenary companies, in test mode (for the gold). The Grey Cowls camp east of the
# west start (tents in their colour, the fire, the banner, the captain and his longbows and spears round it, the
# price over it), then the starting units are drag-selected and a right click on the camp hires the company: it
# stands up as an army of yours and marches off to guard your town, with an alert; one of them clicked shows the
# button to pay them on. Saves PNGs to OUT_DIR and fails if
# the UI state is not as expected.
# Usage: scripts/ui-companies-screenshots.sh [OUT_DIR]
set -euo pipefail
OUT="$(realpath -m "${1:-screenshots/companies}")"
mkdir -p "$OUT"
cd "$(dirname "$0")/.."
dotnet build game/Game.csproj -v q -nologo >/dev/null
[ -d game/.godot ] || godot --headless --path game --import >/dev/null 2>&1 || true

# Seed 1234: town hall of the west start at 128..134 x 381..387; the Grey Cowls camp at 264,393.
STEPS="
wait 20
clickui test_tab_world
clickui test_goods_0
key f1
print
camera 264,393 30 40 16
wait 10
shot $OUT/ui-company-camp.png
camera 131,389 45 55 22
wait 5
down 520,260
mouse 800,450
mouse 1080,640
up 1080,640
wait 2
camera 264,393 30 35 14
wait 5
clickworld 264,g,393 right
ticks 2
wait 5
print
shot $OUT/ui-company-hired.png
ticks 1800
camera 140,386 30 45 18
wait 5
clickunit 1
wait 3
print
shot $OUT/ui-company-guarding.png
"
LOG="$OUT/ui-companies.log"
xvfb-run -a -s "-screen 0 1600x900x24" \
  godot --path game --rendering-driver opengl3 -- --test-mode --input="$STEPS" 2>&1 | grep -E "^(UI|Saved|Screenshot)" | tee "$LOG"

fail() { echo "UI companies test failed: $1" >&2; exit 1; }
field() { [[ "$1" =~ (^| )$2=([^ ]+) ]] && echo "${BASH_REMATCH[2]}"; }
mapfile -t UI < <(grep '^UI ' "$LOG")
[ "${#UI[@]}" -eq 3 ] || fail "expected 3 UI lines, got ${#UI[@]}"
[ "$(field "${UI[0]}" companies)" -ge 2 ] || fail "the map should have mercenary camps: ${UI[0]}"
[[ "$(field "${UI[0]}" company_at)" == *grey_cowls@264,393* ]] || fail "the Grey Cowls should camp east of the west start: ${UI[0]}"
[ "$(field "${UI[0]}" camp_fires)" -ge 1 ] || fail "no flames on the camp fire: ${UI[0]}"
[ "$(field "${UI[1]}" companies_hired)" -eq 1 ] || fail "the right click on the camp should hire the company: ${UI[1]}"
[ "$(field "${UI[1]}" company_soldiers)" -ge 9 ] || fail "the company should stand up, captain and all: ${UI[1]}"
[[ "$(field "${UI[1]}" alert_kinds)" == *CompanyHired* ]] || fail "the hire should come up as an alert: ${UI[1]}"
[ "$(field "${UI[2]}" armies)" -ge 1 ] && [ "$(field "${UI[2]}" companies_hired)" -eq 1 ] || fail "the company should serve as an army: ${UI[2]}"
[ "$(field "${UI[2]}" company_near)" -ge 0 ] || fail "a soldier of the company selected should offer to pay them on: ${UI[2]}"
[ "$(grep -c '^Saved screenshot' "$LOG")" -eq 3 ] || fail "missing screenshots"
echo "UI companies screenshot test OK: $OUT"
