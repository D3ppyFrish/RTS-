#!/usr/bin/env bash
# Scripted-input screenshot test for the research queue (issue #431): the tech tree is opened at the start and Farming
# is clicked, which starts it. Smelting, which cannot start yet, is clicked too: it is queued after the techs it needs
# (Better tools, Masonry), numbered in the tree. Archery is Shift+clicked onto the end of the queue. Masonry is then
# right-clicked out of the queue, taking Smelting with it. (Working through the queue is covered by ResearchQueueTests.) Saves PNGs to OUT_DIR and fails if the UI state is not as
# expected.
# Usage: scripts/ui-research-queue-screenshots.sh [OUT_DIR]
set -euo pipefail
OUT="$(realpath -m "${1:-screenshots/research-queue}")"
mkdir -p "$OUT"
cd "$(dirname "$0")/.."
dotnet build game/Game.csproj -v q -nologo >/dev/null
[ -d game/.godot ] || godot --headless --path game --import >/dev/null 2>&1 || true

STEPS="
wait 20
key k
wait 3
clickui tech_farming
ticks 2
print
clickui tech_smelting
ticks 2
clickui tech_archery shift
ticks 2
mouse 1500,880
wait 3
print
shot $OUT/ui-research-queue.png
clickui tech_masonry right
ticks 2
mouse 1500,880
wait 3
print
shot $OUT/ui-research-queue-removed.png
"
LOG="$OUT/ui-research-queue.log"
xvfb-run -a -s "-screen 0 1600x900x24" \
  godot --path game --rendering-driver opengl3 -- --seed=1234 --input="$STEPS" 2>&1 | grep -E "^(UI|Saved|Screenshot)" | tee "$LOG"

fail() { echo "UI research queue test failed: $1" >&2; exit 1; }
field() { [[ "$1" =~ (^| )$2=([^ ]+) ]] && echo "${BASH_REMATCH[2]}"; }
mapfile -t UI < <(grep '^UI ' "$LOG")
[ "${#UI[@]}" -eq 3 ] || fail "expected 3 UI lines, got ${#UI[@]}"
[ "$(field "${UI[0]}" techtree)" -eq 1 ] && [ "$(field "${UI[0]}" research)" = farming ] \
  || fail "the tech tree should be open and Farming being researched: ${UI[0]}"
[ "$(field "${UI[0]}" research_queue)" = none ] || fail "nothing should be queued yet: ${UI[0]}"
[ "$(field "${UI[1]}" research_queue)" = tools,masonry,smelting,archery ] \
  || fail "Smelting should be queued after what it needs, then Archery: ${UI[1]}"
[ "$(field "${UI[2]}" research_queue)" = tools,archery ] \
  || fail "taking Masonry out should take Smelting with it: ${UI[2]}"
[ "$(grep -c '^Saved screenshot' "$LOG")" -eq 2 ] || fail "missing screenshots"
echo "UI research queue screenshot test OK: $OUT"
