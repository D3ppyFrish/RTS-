#!/usr/bin/env bash
# Scripted-input screenshot test for see-through tree canopies (issue #311). In test mode a small wood is planted
# on open grass and spearmen are set down under it; the same view is shot with the canopies drawn as they were
# (--canopy=off) and as they are now, where the leaves hiding a unit from the camera turn see-through, and the
# spearmen are clicked on through the leaves. Saves PNGs to OUT_DIR and fails if a unit could not be selected.
# Usage: scripts/ui-canopy-screenshots.sh [OUT_DIR]
set -euo pipefail
OUT="$(realpath -m "${1:-screenshots/canopy}")"
mkdir -p "$OUT"
cd "$(dirname "$0")/.."
dotnet build game/Game.csproj -v q -nologo >/dev/null
[ -d game/.godot ] || godot --headless --path game --import >/dev/null 2>&1 || true

fail() { echo "UI canopy test failed: $1" >&2; exit 1; }
field() { [[ "$1" =~ (^| )$2=([^ ]+) ]] && echo "${BASH_REMATCH[2]}"; }

# Open grass south-east of the west town hall (152..176 x 393..412): a wood of broadleaf trees, spearmen under it.
TREES=""
for x in 156 161 166 171; do
  for z in 394 399 404 409; do TREES+="tree $x,$z"$'\n'; done
done
steps() {
  echo "wait 20"
  echo "$TREES"
  echo "ticks 4"
  echo "spawn spearman 163,401 3"
  echo "spawn spearman 168,397 3"
  echo "ticks 30"
  echo "key f1"
  echo "key f5"
  echo "camera 165,401 330 45 18"
  echo "wait 4"
  echo "shot $1"
  echo "clickunit 1"
  echo "wait 2"
  echo "print"
}
run() {
  xvfb-run -a -s "-screen 0 1600x900x24" \
    godot --path game --rendering-driver opengl3 -- --test-mode --time-of-day=11 $2 --input="$(steps "$1")" 2>&1 \
    | grep -E "^(UI|Saved|Screenshot|Input script)"
}
LOG="$OUT/ui-canopy.log"
{ run "$OUT/ui-canopy-before.png" --canopy=off; run "$OUT/ui-canopy-after.png" ""; } | tee "$LOG"

! grep -q '^Input script' "$LOG" || fail "a scripted step failed: $(grep '^Input script' "$LOG")"
mapfile -t UI < <(grep '^UI ' "$LOG")
[ "${#UI[@]}" -eq 2 ] || fail "expected 2 UI lines, got ${#UI[@]}"
[ "$(field "${UI[1]}" selected)" -ge 1 ] || fail "no spearman selected through the leaves: ${UI[1]}"
[ "$(grep -c '^Saved screenshot' "$LOG")" -eq 2 ] || fail "missing screenshots"
echo "UI canopy screenshot test OK: $OUT"
