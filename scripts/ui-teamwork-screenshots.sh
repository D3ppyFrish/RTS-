#!/usr/bin/env bash
# Scripted-input screenshot test for combo moves (CombatSystem.Combos.cs), in test mode, on the open grass south-east
# of your town hall. First fight: a spearman steps in front of your archer and catches an enemy archer's shot on its
# shield; then enemy riders charge your spearmen, one is checked on a spear and thrown back, your riders
# counter-charge it and a second soldier finishes it while it reels. Second fight: your knight and rider take an enemy
# militiaman from both sides (the pincer) and finish it. Each shot is taken paused, right as the combo goes off, and
# the state printed. Saves PNGs to OUT_DIR and fails if the UI state is not as expected.
# Usage: scripts/ui-teamwork-screenshots.sh [OUT_DIR]
set -euo pipefail
OUT="$(realpath -m "${1:-screenshots/teamwork}")"
mkdir -p "$OUT"
cd "$(dirname "$0")/.."
dotnet build game/Game.csproj -v q -nologo >/dev/null
[ -d game/.godot ] || godot --headless --path game --import >/dev/null 2>&1 || true

fail() { echo "UI teamwork test failed: $1" >&2; exit 1; }
field() { [[ "$1" =~ (^| )$2=([^ ]+) ]] && echo "${BASH_REMATCH[2]}"; }
# A paused shot: the frame as it stands, and the state with it.
shot() { printf 'key space\nwait 3\nshot %s\nprint\nkey space\n' "$OUT/ui-teamwork-$1.png"; }
play() {
  xvfb-run -a -s "-screen 0 1600x900x24" \
    godot --path game --rendering-driver opengl3 -- --test-mode --input="$1" 2>&1 \
    | grep -E "^(UI|Saved|Screenshot|Input script)" >> "$LOG"
}
LOG="$OUT/ui-teamwork.log"
: > "$LOG"

# The first riders checked are often counter-charged and finished in the very tick they are checked (with charges the
# first two land together), so the shot waits for the third check, whose rider is still reeling, and then for its finisher.
# Seed 1234, west start: the open grass round 162,400. The archer stands nearer the enemy archer than the spearman,
# so it is the one shot at and the spearman the one free to stand cover.
play "
wait 20
camera 162,398 18 48 11
key f1
key f5
wait 5
spawn archer 158,399 1
spawn spearman 155,400 1
spawn archer 167,399 1 1
untilteam cover 1
ticks 5
$(shot cover)
spawn spearman 161,403 3
spawn rider 154,405 2
spawn rider 172,403 3 1
untilteam check 3
$(shot check)
untilteam charge 1
ticks 3
$(shot charge)
untilteam finisher 2
ticks 3
$(shot finisher)
"
# The pincer, and the finisher that follows it.
play "
wait 20
camera 165,398 18 48 10
key f1
key f5
wait 5
spawn knight 162,400 1
spawn rider 170,401 1
spawn militia 165,400 1 1
untilteam pincer 1
ticks 2
$(shot pincer)
untilteam finisher 1
ticks 3
$(shot finish)
"
grep -E "^(Saved|Screenshot|Input script)" "$LOG" || true

! grep -q '^Input script' "$LOG" || fail "a scripted step failed: $(grep '^Input script' "$LOG")"
mapfile -t UI < <(grep '^UI ' "$LOG")
[ "${#UI[@]}" -eq 6 ] || fail "expected 6 UI lines, got ${#UI[@]}"
[ "$(field "${UI[0]}" shield_covers)" -ge 1 ] || fail "no shot was caught on a cover's shield: ${UI[0]}"
[ "$(field "${UI[0]}" standing_cover)" -ge 1 ] || fail "no soldier of yours standing cover: ${UI[0]}"
[ "$(field "${UI[1]}" spear_checks)" -ge 1 ] || fail "no spear checked a charge: ${UI[1]}"
[ "$(field "${UI[1]}" reeling)" -ge 1 ] || fail "the checked rider is not reeling: ${UI[1]}"
[ "$(field "${UI[2]}" counter_charges)" -ge 1 ] || fail "nobody counter-charged the checked rider: ${UI[2]}"
[ "$(field "${UI[2]}" team_knocks)" -ge 1 ] || fail "the checked rider was not drawn thrown back: ${UI[2]}"
[ "$(field "${UI[3]}" combo_finishers)" -ge 1 ] || fail "no finisher: ${UI[3]}"
[ "$(field "${UI[3]}" finisher_run)" -ge 1 ] || fail "the finisher was not counted for its word: ${UI[3]}"
[ "$(field "${UI[3]}" team_drawn)" -ge 4 ] || fail "combo moves not drawn: ${UI[3]}"
[ "$(field "${UI[4]}" pincers)" -ge 1 ] || fail "no pincer: ${UI[4]}"
[ "$(field "${UI[5]}" combo_finishers)" -ge 1 ] || fail "no finisher after the pincer: ${UI[5]}"
[ "$(grep -c '^Saved screenshot' "$LOG")" -eq 6 ] || fail "missing screenshots"
echo "UI teamwork screenshot test OK: $OUT"
