#!/usr/bin/env bash
# Scripted-input test for rebindable hotkeys (the Options panel's Hotkeys page).
#  1. A match: the defaults share no key. F11, Hotkeys...: the page opens (screenshot). Pause is put on P, which
#     Repeat training has too: both are warned of (screenshot). Pause is put on T instead: no warnings.
#  2. Esc backs out of the page, then shuts the panel. Space no longer pauses, and T does.
#  3. Defaults puts every key back, and Space pauses again.
# Usage: scripts/ui-hotkeys-screenshots.sh [OUT_DIR]
set -euo pipefail
OUT="$(realpath -m "${1:-screenshots/ui}")"
mkdir -p "$OUT"
cd "$(dirname "$0")/.."
dotnet build game/Game.csproj -v q -nologo >/dev/null
[ -d game/.godot ] || godot --headless --path game --import >/dev/null 2>&1 || true

fail() { echo "UI hotkeys test failed: $1" >&2; exit 1; }
field() { [[ "$1" =~ (^| )$2=([^ ]+) ]] && echo "${BASH_REMATCH[2]}"; }
run() { # LOG ARGS... : runs the game, keeping the UI lines
  local log="$1"; shift
  xvfb-run -a -s "-screen 0 1600x900x24" \
    godot --path game --rendering-driver opengl3 -- "$@" 2>&1 | grep -E "^(UI|Screenshot)|Input script" | tee "$log"
}

STEPS="
wait 20
camera 131,389 45 55 40
wait 5
print
key f11
wait 3
clickui options_hotkeys
mouse 1300,850
wait 5
print
shot $OUT/ui-hotkeys-page.png
clickui hotkey_pause
key p
wait 3
print
shot $OUT/ui-hotkeys-conflict.png
clickui hotkey_pause
key t
wait 3
print
key esc
wait 3
key esc
wait 3
print
key space
wait 5
print
key t
wait 5
print
key t
wait 3
key f11
wait 3
clickui options_hotkeys
clickui hotkeys_reset
wait 3
key esc
key esc
wait 3
key space
wait 5
print
"
LOG="$OUT/ui-hotkeys.log"
run "$LOG" --seed=1234 --input="$STEPS"
mapfile -t UI < <(grep '^UI ' "$LOG")
[ "${#UI[@]}" -eq 8 ] || fail "expected 8 UI lines, got ${#UI[@]}"
[ "$(field "${UI[0]}" hotkeys_changed)" = 0 ] && [ "$(field "${UI[0]}" hotkey_conflicts)" = 0 ] \
  || fail "the default keys are changed or share a key: ${UI[0]}"
[ "$(field "${UI[1]}" hotkeys_page)" = 1 ] || fail "Hotkeys... did not open the page: ${UI[1]}"
[ "$(field "${UI[2]}" hotkey_pause)" = P ] || fail "pause was not put on P: ${UI[2]}"
[ "$(field "${UI[2]}" hotkey_conflicts)" = 2 ] || fail "pause and repeat on P were not both warned of: ${UI[2]}"
[ "$(field "${UI[3]}" hotkey_pause)" = T ] && [ "$(field "${UI[3]}" hotkey_conflicts)" = 0 ] \
  || fail "pause was not moved to T, clear of every other key: ${UI[3]}"
[ "$(field "${UI[3]}" hotkeys_changed)" = 1 ] || fail "expected one key changed: ${UI[3]}"
[ "$(field "${UI[4]}" options)" = 0 ] || fail "Esc twice did not shut the panel: ${UI[4]}"
[ "$(field "${UI[5]}" paused)" = 0 ] || fail "Space still paused after pause was moved off it: ${UI[5]}"
[ "$(field "${UI[6]}" paused)" = 1 ] || fail "T did not pause: ${UI[6]}"
[ "$(field "${UI[7]}" hotkeys_changed)" = 0 ] || fail "Defaults did not put the keys back: ${UI[7]}"
[ "$(field "${UI[7]}" paused)" = 1 ] || fail "Space did not pause after Defaults: ${UI[7]}"
echo "UI hotkeys test OK: $OUT"
