#!/usr/bin/env bash
# Scripted-input screenshot test for the sealed vaults in the deep caves: a band of knights down in the deep caves by
# the first vault finds it (an alert; clicking it looks there with the height slice cut over it), the sentinels are
# fought with a right click, then the vault is searched with another and its find comes up as an alert. The End key
# cuts the height slice just over the selection's heads. Saves PNGs to OUT_DIR and fails if the UI state is not as expected.
# Usage: scripts/ui-vault-screenshots.sh [OUT_DIR]
set -euo pipefail
OUT="$(realpath -m "${1:-screenshots/vaults}")"
mkdir -p "$OUT"
cd "$(dirname "$0")/.."
dotnet build game/Game.csproj -v q -nologo >/dev/null
[ -d game/.godot ] || godot --headless --path game --import >/dev/null 2>&1 || true

STEPS="
wait 20
spawnvault 0 knight 10
ticks 24
wait 5
print
clickalert sealed vault
wait 10
print
shot $OUT/ui-vault-found.png
clickunit 1
wait 2
clickunit 2 shift
wait 1
clickunit 3 shift
wait 1
clickunit 4 shift
wait 1
clickunit 5 shift
wait 1
clickunit 6 shift
wait 1
clickunit 7 shift
wait 1
clickunit 8 shift
wait 1
clickunit 9 shift
wait 1
clickunit 10 shift
wait 1
key Home
wait 2
key End
wait 5
print
camera vault0 20 50 26
wait 5
shot $OUT/ui-vault-sentinels.png
clickvault 0 right
ticks 900
wait 5
print
shot $OUT/ui-vault-fight.png
clickvault 0 right
untilsearched 3000
wait 5
print
shot $OUT/ui-vault-opened.png
"
LOG="$OUT/ui-vaults.log"
xvfb-run -a -s "-screen 0 1600x900x24" \
  godot --path game --rendering-driver opengl3 -- --input="$STEPS" 2>&1 | grep -E "^(UI|Saved|Screenshot|Input script)" | tee "$LOG"

fail() { echo "UI vaults test failed: $1" >&2; exit 1; }
field() { [[ "$1" =~ (^| )$2=([^ ]+) ]] && echo "${BASH_REMATCH[2]}"; }
mapfile -t UI < <(grep '^UI ' "$LOG")
[ "${#UI[@]}" -eq 5 ] || fail "expected 5 UI lines, got ${#UI[@]}"
[ "$(field "${UI[0]}" vaults)" -ge 2 ] && [ "$(field "${UI[0]}" vaults_known)" -eq 1 ] || fail "the band should have found the vault: ${UI[0]}"
[[ "$(field "${UI[0]}" alert_kinds)" == *VaultFound* ]] || fail "the vault found should come up as an alert: ${UI[0]}"
[ "$(field "${UI[1]}" slice)" -gt 0 ] || fail "clicking the alert should cut the land away over the vault: ${UI[1]}"
[ "$(field "${UI[2]}" own)" -ge 1 ] && [ "$(field "${UI[2]}" slice)" -eq "$(field "${UI[2]}" slice_to)" ] || fail "End should cut the slice over the selected knights: ${UI[2]}"
[ "$(field "${UI[3]}" vaults_guarded)" -lt "$(field "${UI[0]}" vaults_guarded)" ] || fail "the knights should have beaten the sentinels: ${UI[3]}"
[ "$(field "${UI[4]}" vaults_searched)" -eq 1 ] || fail "the vault should have been searched: ${UI[4]}"
[[ "$(field "${UI[4]}" alert_kinds)" == *RuinSearched* ]] || fail "the find should come up as an alert: ${UI[4]}"
[ "$(grep -c '^Saved screenshot' "$LOG")" -eq 4 ] || fail "missing screenshots"
echo "UI vaults screenshot test OK: $OUT"
